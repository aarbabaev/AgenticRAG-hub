using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Identity;
using Microsoft.Extensions.Configuration;

public static class Model
{
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(25) };
    static readonly Lazy<DefaultAzureCredential> Credential = new(() => new DefaultAzureCredential());
    static readonly HttpClient Local = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    { Timeout = TimeSpan.FromMinutes(2) };

    public static async IAsyncEnumerable<string> StreamAsync(IConfiguration config, string instruction,
        string input, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        if (config["AI:Provider"] != "Ollama" || !bool.TryParse(config["AI:Enabled"], out var enabled) || !enabled)
        {
            var text = await CompleteAsync(config, instruction, input, ct);
            if (text != null) yield return text;
            yield break;
        }
        var endpoint = new Uri(config["AI:Endpoint"]!);
        if (endpoint.Scheme != "http" || !(endpoint.IsLoopback || endpoint.Host == "host.docker.internal"))
            throw new InvalidOperationException("Local endpoint required");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "/api/chat"));
        request.Content = JsonContent.Create(new
        {
            model = config["AI:Deployment"],
            stream = true,
            think = false,
            options = new { temperature = 0, num_predict = 650, num_ctx = 8192 },
            messages = new[] { new { role = "system", content = instruction }, new { role = "user", content = input } }
        });
        using var response = await Local.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        while (await reader.ReadLineAsync(ct) is string line)
        {
            using var parsed = JsonDocument.Parse(line);
            var data = parsed.RootElement;
            var token = data.GetProperty("message").GetProperty("content").GetString();
            if (!string.IsNullOrEmpty(token)) yield return token;
            if (data.GetProperty("done").GetBoolean()) yield break;
        }
        throw new IOException("Incomplete response");
    }

    public static async Task<string?> CompleteAsync(IConfiguration config, string instruction,
        string input, CancellationToken ct)
    {
        if (!bool.TryParse(config["AI:Enabled"], out var enabled) || !enabled) return null;
        var endpoint = new Uri(config["AI:Endpoint"]!);
        if (config["AI:Provider"] == "Ollama")
        {
            if (endpoint.Scheme != "http" || !(endpoint.IsLoopback || endpoint.Host == "host.docker.internal"))
                throw new InvalidOperationException("Expected a local Ollama endpoint");
            using var result = await Local.PostAsJsonAsync(new Uri(endpoint, "/api/chat"), new
            {
                model = config["AI:Deployment"],
                stream = false,
                think = false,
                options = new { temperature = 0, num_predict = 512, num_ctx = 8192 },
                messages = new[] { new { role = "system", content = instruction }, new { role = "user", content = input } }
            }, ct);
            result.EnsureSuccessStatusCode();
            using var local = await result.Content.ReadFromJsonAsync<JsonDocument>(ct);
            return local!.RootElement.GetProperty("message").GetProperty("content").GetString()?.Trim();
        }
        if (endpoint.Scheme != "https" || !endpoint.Host.EndsWith(".openai.azure.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Expected an Azure OpenAI endpoint");
        var token = await Credential.Value.GetTokenAsync(new(["https://cognitiveservices.azure.com/.default"]), ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "/openai/v1/chat/completions"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        request.Content = JsonContent.Create(new
        {
            model = config["AI:Deployment"],
            max_completion_tokens = 600,
            messages = new[] { new { role = "system", content = instruction }, new { role = "user", content = input } }
        });
        using var response = await Client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        using var json = await response.Content.ReadFromJsonAsync<JsonDocument>(ct);
        return json!.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim();
    }
}
