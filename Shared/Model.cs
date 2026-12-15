using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Identity;
using Microsoft.Extensions.Configuration;

public static class Model
{
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(25) };
    static readonly DefaultAzureCredential Credential = new();

    public static async Task<string?> CompleteAsync(IConfiguration config, string instruction,
        string input, CancellationToken ct)
    {
        if (!bool.TryParse(config["AI:Enabled"], out var enabled) || !enabled) return null;
        var endpoint = new Uri(config["AI:Endpoint"]!);
        if (endpoint.Scheme != "https" || !endpoint.Host.EndsWith(".openai.azure.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Expected an Azure OpenAI endpoint");
        var token = await Credential.GetTokenAsync(new(["https://cognitiveservices.azure.com/.default"]), ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "/openai/v1/chat/completions"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        request.Content = JsonContent.Create(new {
            model = config["AI:Deployment"], max_completion_tokens = 600,
            messages = new[] { new { role = "system", content = instruction }, new { role = "user", content = input } }
        });
        using var response = await Client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        using var json = await response.Content.ReadFromJsonAsync<JsonDocument>(ct);
        return json!.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim();
    }
}
