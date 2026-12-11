using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Cueflow.Core;

namespace Cueflow.Integrations.Spotify;

/// <summary>Thin Spotify Web API client: bearer auth, one retry on 401 (refresh) and on 429 (Retry-After).</summary>
internal sealed class SpotifyApi
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("https://api.spotify.com/v1/"),
        Timeout = TimeSpan.FromSeconds(15),
    };

    private readonly SpotifyAuth _auth;

    public SpotifyApi(SpotifyAuth auth) => _auth = auth;

    /// <summary>Last non-success status (403 = no Premium, 404 = no active device).</summary>
    public HttpStatusCode? LastError { get; private set; }

    public Task<JsonDocument?> GetAsync(string path) => SendAsync(HttpMethod.Get, path, null);
    public Task<JsonDocument?> PutAsync(string path, object? body = null) => SendAsync(HttpMethod.Put, path, body);
    public Task<JsonDocument?> PostAsync(string path, object? body = null) => SendAsync(HttpMethod.Post, path, body);
    public Task<JsonDocument?> DeleteAsync(string path, object? body = null) => SendAsync(HttpMethod.Delete, path, body);

    /// <summary>Returns the parsed body (an empty object for 2xx without a body), or null on failure.</summary>
    public async Task<JsonDocument?> SendAsync(HttpMethod method, string path, object? body)
    {
        LastError = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var token = await _auth.GetTokenAsync(forceRefresh: attempt > 0 && LastError == HttpStatusCode.Unauthorized);
            if (token is null) { LastError = HttpStatusCode.Unauthorized; return null; }

            using var req = new HttpRequestMessage(method, path);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null)
                req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            else if (method != HttpMethod.Get)
                req.Content = new StringContent("", Encoding.UTF8, "application/json");

            HttpResponseMessage resp;
            try { resp = await Http.SendAsync(req); }
            catch (Exception ex)
            {
                Log.Warn($"Spotify {method} {path}: {ex.Message}");
                return null;
            }

            using (resp)
            {
                if (resp.IsSuccessStatusCode)
                {
                    var text = await resp.Content.ReadAsStringAsync();
                    try { return JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text); }
                    catch { return JsonDocument.Parse("{}"); }
                }

                LastError = resp.StatusCode;
                if (resp.StatusCode == HttpStatusCode.Unauthorized) continue;
                if (resp.StatusCode == (HttpStatusCode)429)
                {
                    var wait = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
                    if (wait > TimeSpan.FromSeconds(10)) return null;
                    await Task.Delay(wait);
                    continue;
                }
                if (resp.StatusCode != HttpStatusCode.NotFound)
                    Log.Warn($"Spotify {method} {path}: {(int)resp.StatusCode} {await resp.Content.ReadAsStringAsync()}");
                return null;
            }
        }
        return null;
    }
}
