using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Concurrent;
using Microsoft.AspNetCore.RateLimiting;

internal static class GuestDemo
{
    public static void Configure(WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var origin = new Uri(config["Guest:Origin"]!);
        if (origin.Scheme != "https" && !origin.IsLoopback)
            throw new InvalidOperationException("Guest access requires HTTPS.");
        if (origin.Scheme == "https" && (config["Guest:EdgeKey"]?.Length != 64 ||
            !Uri.TryCreate(config["Guest:AuthOrigin"],UriKind.Absolute,out var auth) || auth.Scheme != "https"))
            throw new InvalidOperationException("Configure the public login host and edge key.");
        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext,string>(ctx =>
                {
                    var path = ctx.Request.Path;
                    var key = path == "/guest" || path == "/exchange" ? "login" : path == "/api/ask" ? "ask" : "other";
                    return RateLimitPartition.GetFixedWindowLimiter($"{ctx.Connection.RemoteIpAddress}/{key}",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = key == "login" ? 5 : key == "ask" ? 12 : 180, Window = TimeSpan.FromMinutes(1) });
                }),
                PartitionedRateLimiter.Create<HttpContext,string>(ctx =>
                    ctx.Request.Path == "/api/ask" ? RateLimitPartition.GetConcurrencyLimiter("model",
                        _ => new ConcurrencyLimiterOptions { PermitLimit = 3 }) : RateLimitPartition.GetNoLimiter("other")));
        });
        builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 16384);
        builder.Services.AddHttpClient("telegram", c =>
        {
            c.BaseAddress = new Uri("https://api.telegram.org/");
            c.Timeout = TimeSpan.FromSeconds(4);
        }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
    }

    public static void Use(WebApplication app)
    {
        var origin = app.Configuration["Guest:Origin"]!;
        var split = origin.StartsWith("https://");
        var auth = split ? app.Configuration["Guest:AuthOrigin"]! : origin;
        var tickets = new GuestTickets();
        app.Use(async (ctx,next) =>
        {
            var req = ctx.Request;
            if (split)
            {
                if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(app.Configuration["Guest:EdgeKey"]!),
                        Encoding.UTF8.GetBytes(req.Headers["X-Arm-Key"].ToString())) ||
                    !IPAddress.TryParse(req.Headers["X-Arm-Client"],out var ip))
                { ctx.Response.StatusCode = 403; return; }
                ctx.Connection.RemoteIpAddress = ip;
                req.Scheme = "https";
                req.Host = new HostString(req.Headers["X-Arm-Host"].ToString());
            }
            var current = $"{req.Scheme}://{req.Host}";
            var path = req.Path;
            if ((current != origin && current != auth) ||
                (req.Method is "POST" or "DELETE" && req.Headers.Origin != current) ||
                (split && current == auth && path != "/" && path != "/guest" && path != "/api/auth"
                    && path != "/arm.svg" && !path.StartsWithSegments("/assets")) ||
                (split && current == origin && path == "/guest"))
            { ctx.Response.StatusCode = 403; return; }
            await next();
        });
        app.UseRateLimiter();
        app.MapPost("/guest", async (GuestLogin input, HttpContext ctx, IHttpClientFactory clients) =>
        {
            if (input.Username != "guest" || input.Password != "TryArmAI") return Results.BadRequest();
            if (split) return Results.Ok(new { redirect = origin + "/#ticket=" + tickets.Issue() });
            return await SignIn(ctx,clients);
        });
        if (split) app.MapPost("/exchange", async (GuestTicket ticket,HttpContext ctx,IHttpClientFactory clients) =>
        {
            if (!tickets.Redeem(ticket.Code)) return Results.BadRequest();
            return await SignIn(ctx,clients);
        });
        async Task<IResult> SignIn(HttpContext ctx,IHttpClientFactory clients)
        {
            if (ctx.User.Identity?.IsAuthenticated == true) return Results.Ok();
            var claims = new[] { new Claim("oid",Guid.NewGuid().ToString()), new Claim(ClaimTypes.Name,"Demo Guest") };
            await ctx.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(claims,"Guest")));
            var settings = app.Configuration.GetSection("Guest:Telegram");
            if (split && ShouldNotify(ctx.Connection.RemoteIpAddress,settings["ExcludedIp"]) &&
                !string.IsNullOrWhiteSpace(settings["Token"]) && !string.IsNullOrWhiteSpace(settings["ChatId"]))
            {
                try
                {
                    using var client = clients.CreateClient("telegram");
                    var message = LoginNotice.Format(ctx.Connection.RemoteIpAddress!, ctx.Request.Headers,
                        settings, DateTimeOffset.UtcNow);
                    await Send(client,settings["Token"]!,settings["ChatId"]!,message);
                }
                catch (Exception)
                {
                    // Telegram URLs contain a token. Do not log exceptions, URLs or response bodies.
                    app.Logger.LogWarning("Guest sign-in notification failed.");
                }
            }
            return Results.Ok();
        }
    }

    internal static bool ShouldNotify(IPAddress? ip, string? excluded) =>
        ip != null && !IPAddress.IsLoopback(ip) && IPAddress.TryParse(excluded,out var owner)
        && !ip.MapToIPv6().Equals(owner.MapToIPv6());

    internal static async Task Send(HttpClient client,string token,string chatId,string message)
    {
        using var result = await client.PostAsJsonAsync($"/bot{token}/sendMessage", new {
            chat_id = chatId, text = message
        });
        result.EnsureSuccessStatusCode();
    }
}
record GuestTicket(string? Code);
sealed class GuestTickets
{
    readonly ConcurrentDictionary<string,DateTimeOffset> codes = new();
    public string Issue()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var pair in codes)
            if (pair.Value <= now) codes.TryRemove(pair.Key,out _);
        if (codes.Count >= 1024) throw new InvalidOperationException("Too many pending logins.");
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        codes[code] = now.AddMinutes(1);
        return code;
    }
    public bool Redeem(string? code) => code is { Length:64 } && codes.TryRemove(code,out var expires)
        && expires > DateTimeOffset.UtcNow;
}
record GuestLogin(string Username, string Password);
