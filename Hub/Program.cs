using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var local = builder.Environment.IsEnvironment("Local");
var guest = builder.Environment.IsEnvironment("PublicDemo");
if (guest) GuestDemo.Configure(builder);
var demo = builder.Environment.IsDevelopment() && config.GetValue<bool>("Demo");
var topics = config.GetSection("Topics").Get<Topic[]>() ?? [];
if (guest) topics = topics.Where(t => !t.Slot).ToArray();
if (topics.Length == 0 || topics.DistinctBy(t => t.Id).Count() != topics.Length)
    throw new InvalidOperationException("Configure distinct topics");
foreach (var t in topics)
{
    var uri = new Uri(t.Url);
    if (!(demo && uri.IsLoopback) &&
        ((uri.Scheme != "https" && !((local || guest) && uri.Scheme == "http" && uri.Host == t.Id)) || string.IsNullOrWhiteSpace(t.Key) || t.Key == "demo-key"))
        throw new InvalidOperationException($"Check transport and key for {t.Id}");
}

const string cookie = CookieAuthenticationDefaults.AuthenticationScheme;
var auth = builder.Services.AddAuthentication(cookie).AddCookie(o =>
{
    if (guest) o.Cookie.Name = "Arm.Guest";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = demo || local || guest ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.ExpireTimeSpan = TimeSpan.FromMinutes(45);
    o.SlidingExpiration = false;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
});
if (!demo && !guest)
{
    auth.AddOpenIdConnect("Entra", o =>
    {
        if (local)
        {
            o.Authority = config["LocalSSO:Issuer"]!;
            o.ClientId = config["LocalSSO:ClientId"]!;
            o.ClientSecret = config["LocalSSO:ClientSecret"];
            o.RequireHttpsMetadata = false;
            o.BackchannelHttpHandler = new LocalIdentityHandler(new Uri(o.Authority), new Uri(config["LocalSSO:Internal"]!));
            o.ResponseMode = "query";
            o.SaveTokens = true;
            o.Scope.Add("email");
            o.CorrelationCookie.SecurePolicy = o.NonceCookie.SecurePolicy = CookieSecurePolicy.None;
            o.CorrelationCookie.SameSite = o.NonceCookie.SameSite = SameSiteMode.Lax;
        }
        else
        {
            var tenant = Guid.Parse(config["Entra:TenantId"]!);
            o.Authority = $"https://login.microsoftonline.com/{tenant}/v2.0";
            o.ClientId = config["Entra:ClientId"]!;
            o.ClientSecret = config["Entra:ClientSecret"];
        }
        o.ResponseType = "code";
        o.UsePkce = true;
        o.MapInboundClaims = false;
        o.TokenValidationParameters.NameClaimType = "name";
        o.TokenValidationParameters.RoleClaimType = "roles";
    });
}
builder.Services.AddAuthorization();
builder.Services.AddHttpClient("agent", c => c.Timeout = local || guest ? TimeSpan.FromSeconds(135) : TimeSpan.FromSeconds(40))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<WorkspaceStore>();
builder.Services.AddHostedService<Retention>();
builder.Services.AddSingleton<Orchestrator>();
var app = builder.Build();
if (guest) GuestDemo.Use(app);
app.Use(async (ctx, next) =>
{
    if (demo && (ctx.Connection.RemoteIpAddress is not IPAddress ip || !IPAddress.IsLoopback(ip)))
    { ctx.Response.StatusCode = 403; return; }
    if ((ctx.Request.Method == "POST" || ctx.Request.Method == "DELETE") && ctx.Request.Path != "/signin-oidc" &&
        ctx.Request.Headers.TryGetValue("Origin", out var origin) &&
        origin != $"{ctx.Request.Scheme}://{ctx.Request.Host}")
    { ctx.Response.StatusCode = 403; return; }
    ctx.Response.Headers.CacheControl = "no-store";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (ctx, next) =>
{
    var path = ctx.Request.Path.Value ?? "";
    var action = path switch
    {
        "/api/ask" => "ask",
        _ when path.StartsWith("/api/admin/") && ctx.Request.Method != "GET" => "admin " + ctx.Request.Method,
        _ when path.StartsWith("/api/files/") => "file",
        _ when path.StartsWith("/api/documents/") => "documents",
        _ when path.StartsWith("/api/chats/") => "chat " + ctx.Request.Method,
        _ => ""
    };
    var started = System.Diagnostics.Stopwatch.StartNew();
    try { await next(); }
    catch { ctx.Items["outcome"] = 500; throw; }
    finally
    {
        var status = ctx.RequestAborted.IsCancellationRequested ? 499 : ctx.Items["outcome"] as int? ?? ctx.Response.StatusCode;
        if (action.Length > 0 || status >= 400)
        {
            var actor = ctx.Items["owner"] as string ?? "anonymous";
            var id = ctx.Request.RouteValues["topic"]?.ToString() ?? ctx.Request.RouteValues["id"]?.ToString();
            var scope = ctx.Items["scope"] as string ?? (topics.Any(t => t.Id == id) ? id! : "");
            app.Services.GetRequiredService<WorkspaceStore>().Log(actor, action.Length == 0 ? "request" : action, scope, status, started.ElapsedMilliseconds);
        }
    }
});
app.MapGet("/health", () => Results.Ok());
app.MapGet("/api/auth", () => new { demo, local, guest, authOrigin = guest ? config["Guest:AuthOrigin"] : null, preview = local ? config["GuestPreview"] : null });
if (demo)
{
    app.MapPost("/demo", async (HttpContext ctx, string? profile) =>
    {
        var (subject, name, email) = profile == "ivan"
            ? ("demo-ivan", "Ivan Petrov", "ivan.petrov@example.com")
            : ("demo-anna", "Anna Volkova", "anna.volkova@example.com");
        Claim[] claims = [new("oid", subject), new(ClaimTypes.Name, name), new(ClaimTypes.Email, email)];
        await ctx.SignInAsync(cookie, new ClaimsPrincipal(new ClaimsIdentity(claims, cookie)));
        return Results.Ok();
    });
}
else if (!guest) app.MapGet("/login", () => Results.Challenge(new AuthenticationProperties { RedirectUri = "/" }, ["Entra"]));
app.MapPost("/logout", () => local
    ? Results.SignOut(new AuthenticationProperties { RedirectUri = "/" }, ["Entra", cookie])
    : Results.SignOut(null, [cookie])).RequireAuthorization();

var directory = topics.Single(t => t.Id == "people");
Topic[] Available(HttpContext ctx) => (Topic[])ctx.Items["topics"]!;
var api = app.MapGroup("/api").RequireAuthorization();
api.AddEndpointFilter(async (context, next) =>
{
    var http = context.HttpContext;
    var subject = http.User.FindFirstValue(local ? "sub" : "oid");
    if (string.IsNullOrEmpty(subject) || (!demo && !Guid.TryParse(subject, out _)))
        return Error(403, "An employee identity is required.");
    using var client = CreateClient(directory, http.RequestServices.GetRequiredService<IHttpClientFactory>());
    var accessStarted = System.Diagnostics.Stopwatch.GetTimestamp();
    AccessState access;
    try
    {
        using var result = await client.PostAsJsonAsync("/access", new { subject = guest ? "guest" : subject }, http.RequestAborted);
        result.EnsureSuccessStatusCode();
        access = await result.Content.ReadFromJsonAsync<AccessState>(http.RequestAborted) ?? throw new InvalidDataException();
    }
    catch (Exception) when (!http.RequestAborted.IsCancellationRequested)
    {
        return Error(503, "Cannot verify permissions.");
    }
    var catalog = topics.Where(t => !t.Slot || access.Banks.ContainsKey(t.Id)).Select(t =>
    {
        if (!t.Slot) return t;
        var name = access.Banks[t.Id];
        return t with { Title = name, Example = $"What projects are active at {name}?", Keywords = name };
    }).ToArray();
    http.Items["accessMs"] = (long)System.Diagnostics.Stopwatch.GetElapsedTime(accessStarted).TotalMilliseconds;
    http.Items["topics"] = catalog.Where(t => access.Grants.Contains(t.Id)).ToArray();
    http.Items["catalog"] = catalog;
    http.Items["admin"] = !guest && access.Admin;
    http.Items["owner"] = subject;
    return await next(context);
});
api.MapGet("/me", (ClaimsPrincipal user, HttpContext ctx) => new
{
    admin = ctx.Items["admin"],
    name = user.Identity?.Name,
    email = user.FindFirstValue("email") ?? user.FindFirstValue("preferred_username") ?? user.FindFirstValue(ClaimTypes.Email)
});
api.MapGet("/topics", (HttpContext ctx) => Available(ctx).Select(t => new { t.Id, t.Title, t.Example }));
api.MapGet("/documents/{id}", (string id, HttpContext ctx, IHttpClientFactory factory, CancellationToken ct) =>
    Forward(Available(ctx).SingleOrDefault(t => t.Id == id), null, factory, ct));
api.MapPost("/ask", (Ask ask, HttpContext ctx, Orchestrator orchestrator, CancellationToken ct) => orchestrator.AskAsync(ask, ctx, ct));
api.MapGet("/chats", (HttpContext ctx, WorkspaceStore store) => store.List((string)ctx.Items["owner"]!, Available(ctx)));
api.MapGet("/chats/{id}", (string id, HttpContext ctx, WorkspaceStore store) =>
    store.History((string)ctx.Items["owner"]!, id, Available(ctx)) is object turns ? Results.Ok(turns) : Results.NotFound());
api.MapPost("/chats/search", (ChatSearch search, HttpContext ctx, WorkspaceStore store) =>
    store.List((string)ctx.Items["owner"]!, Available(ctx), search.Query?.Trim()));
api.MapPost("/chats/{id}/ratings/{index:int}", (string id, int index, Rating rating, HttpContext ctx, WorkspaceStore store) =>
    store.Rate((string)ctx.Items["owner"]!, id, index, rating.Vote, Available(ctx)));
api.MapDelete("/chats/{id}", (string id, HttpContext ctx, WorkspaceStore store) =>
    store.Delete((string)ctx.Items["owner"]!, id) ? Results.NoContent() : Results.NotFound());
var admin = api.MapGroup("/admin");
admin.AddEndpointFilter(async (context, next) =>
{
    if (context.HttpContext.Items["admin"] is not true) return Error(403, "Administrator access required.");
    return await next(context);
});
admin.MapGet("/monitor", (WorkspaceStore store, CancellationToken ct) => store.Report(ct));
admin.MapGet("/catalog", (HttpContext ctx) =>
{
    var active = (Topic[])ctx.Items["catalog"]!;
    return new
    {
        topics = active.Select(t => new { t.Id, t.Title }),
        slots = topics.ExceptBy(active.Select(t => t.Id), t => t.Id).Select(t => t.Id)
    };
});
admin.MapGet("/users", (IHttpClientFactory factory, CancellationToken ct) =>
    Manage(directory, null, factory, ct));
admin.MapPost("/users", (JsonElement body, HttpContext ctx, IHttpClientFactory factory, CancellationToken ct) =>
{
    var catalog = (Topic[])ctx.Items["catalog"]!;
    if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("action", out var action) ||
        action.ValueKind != JsonValueKind.String) return Task.FromResult(Error(400, "Invalid action."));
    var request = body.Deserialize<AdminChange>(JsonSerializerOptions.Web);
    if (request == null || request.Action != action.GetString()) return Task.FromResult(Error(400, "Invalid action."));
    if (request.Action == "grant" && !catalog.Any(t => t.Id == request.Topic))
        return Task.FromResult(Error(400, "Unknown topic."));
    if (request.Action == "bank" && (!topics.Any(t => t.Id == request.Topic && t.Slot)
        || catalog.Any(t => t.Id == request.Topic || t.Title.Equals(request.Title?.Trim(), StringComparison.OrdinalIgnoreCase))
        || request.Title?.Contains('|') == true))
        return Task.FromResult(Error(400, "Select a free service and a unique bank name."));
    return Manage(directory, body, factory, ct);
});
admin.MapGet("/documents/{id}", (string id, HttpContext ctx, IHttpClientFactory factory, CancellationToken ct) =>
    Manage(Available(ctx).SingleOrDefault(t => t.Id == id && id != "people"), null, factory, ct));
admin.MapPost("/documents/{id}", (string id, JsonElement body, HttpContext ctx, IHttpClientFactory factory, CancellationToken ct) =>
    Manage(Available(ctx).SingleOrDefault(t => t.Id == id && id != "people"), body, factory, ct));
api.MapGet("/files/{topic}/{file?}", (string topic, string? file, int? seq, HttpContext ctx, IHttpClientFactory factory, CancellationToken ct) =>
    Files(ctx, topic, file, seq, null, factory, ct));
admin.MapPost("/files/{topic}", (string topic, string name, HttpContext ctx, IHttpClientFactory factory, CancellationToken ct) =>
    Files(ctx, topic, null, null, name, factory, ct));
admin.MapDelete("/files/{topic}/{file}", (string topic, string file, HttpContext ctx, IHttpClientFactory factory, CancellationToken ct) =>
    Files(ctx, topic, file, null, null, factory, ct));
app.Run();

async Task<IResult> Files(HttpContext ctx, string topic, string? file, int? seq, string? name, IHttpClientFactory factory, CancellationToken ct)
{
    var target = Available(ctx).SingleOrDefault(t => t.Id == topic && topic != "people");
    if (target == null) return Error(403, "Topic unavailable.");
    if (file != null && !Guid.TryParseExact(file, "N", out _)) return Error(404, "File unavailable.");
    using var client = CreateClient(target, factory);
    var path = file == null ? "/files" : "/files/" + file + (seq == null ? "" : "?seq=" + seq);
    using var request = new HttpRequestMessage(new HttpMethod(ctx.Request.Method), path);
    if (name != null)
    {
        if (ctx.Request.ContentType != "application/octet-stream" || ctx.Request.ContentLength is null or <= 0 or > 10485760)
            return Error(400, "Select a file up to 10 MiB.");
        request.RequestUri = new Uri("/files?name=" + Uri.EscapeDataString(name), UriKind.Relative);
        request.Content = new StreamContent(ctx.Request.Body);
        request.Content.Headers.ContentLength = ctx.Request.ContentLength;
    }
    try
    {
        using var result = await client.SendAsync(request, ct);
        if (result.StatusCode == HttpStatusCode.NotFound) return Error(404, "Source removed or replaced.");
        var type = result.Content.Headers.ContentType?.MediaType;
        if (type == "application/json")
            return Results.Json(await result.Content.ReadFromJsonAsync<JsonElement>(ct), statusCode: (int)result.StatusCode);
        if (result.IsSuccessStatusCode && type is "text/plain" or "application/pdf" or "application/octet-stream")
        {
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            var filename = result.Content.Headers.ContentDisposition?.FileNameStar;
            return Results.Bytes(await result.Content.ReadAsByteArrayAsync(ct), type == "text/plain" ? "text/plain; charset=utf-8" : type, filename);
        }
    }
    catch (Exception) when (!ct.IsCancellationRequested) { }
    return Error(503, "Source unavailable. Check the specialist and local embedding model.");
}

static async Task<IResult> Manage(Topic? target, JsonElement? body, IHttpClientFactory factory, CancellationToken ct)
{
    if (target == null) return Error(403, "Topic unavailable.");
    using var client = CreateClient(target, factory);
    try
    {
        using var result = body == null ? await client.GetAsync("/admin", ct)
            : await client.PostAsJsonAsync("/admin", body, ct);
        if (result.IsSuccessStatusCode || (int)result.StatusCode is 400 or 409)
            return Results.Json(await result.Content.ReadFromJsonAsync<JsonElement>(ct), statusCode: (int)result.StatusCode);
    }
    catch (Exception) when (!ct.IsCancellationRequested) { }
    return Error(503, "Management service unavailable.");
}

static IResult Error(int code, string error) => Results.Json(new { error }, statusCode: code);

static HttpClient CreateClient(Topic topic, IHttpClientFactory factory)
{
    var client = factory.CreateClient("agent");
    client.BaseAddress = new Uri(topic.Url);
    client.DefaultRequestHeaders.Add("X-Service-Key", string.IsNullOrEmpty(topic.Key) ? "demo-key" : topic.Key);
    return client;
}

static async Task<IResult> Forward(Topic? topic, string? question, IHttpClientFactory factory, CancellationToken ct)
{
    if (topic == null) return Error(403, "Topic unavailable.");
    using var client = CreateClient(topic, factory);
    try
    {
        using var response = question == null ? await client.GetAsync("/documents", ct)
            : await client.PostAsJsonAsync("/ask", new { question }, ct);
        if (response.IsSuccessStatusCode)
            return Results.Json(await response.Content.ReadFromJsonAsync<JsonElement>(ct));
    }
    catch (Exception) when (!ct.IsCancellationRequested) { }
    return Error(503, "Topic service unavailable. Please try again later.");
}


record Rating(int Vote);
record ChatSearch(string? Query);
record Topic(string Id, string Title, string Example, string Keywords, string Url, string Key, bool Slot = false);
record AccessState(bool Admin, Dictionary<string, string> Banks, string[] Grants);
record AdminChange(string Action, string? Topic, string? Title);
