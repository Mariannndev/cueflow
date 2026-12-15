using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cueflow.Core;

namespace Cueflow.Integrations.Spotify;

/// <summary>
/// Spotify sign-in: Authorization Code + PKCE (no client secret), loopback redirect on 127.0.0.1.
/// The refresh token is stored DPAPI-encrypted for the current Windows user in %USERPROFILE%\Cueflow\spotify.dat.
/// No Cueflow account is involved: the user signs in to Spotify directly in their browser.
/// </summary>
internal sealed class SpotifyAuth
{
    public const int Port = 43721;
    public static readonly string RedirectUri = $"http://127.0.0.1:{Port}/callback";

    public static readonly string[] Scopes =
    {
        "user-read-playback-state", "user-modify-playback-state", "user-read-currently-playing",
        "playlist-read-private", "playlist-read-collaborative", "user-library-read", "user-library-modify",
    };

    private static readonly string TokenFile = Path.Combine(ConfigStore.DirectoryPath, "spotify.dat");
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly Func<string?> _clientId;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private string? _accessToken;
    private DateTime _expiresUtc;
    private string? _refreshToken;

    public SpotifyAuth(Func<string?> clientId)
    {
        _clientId = clientId;
        _refreshToken = LoadRefreshToken();
    }

    public bool IsConnected => _refreshToken is not null && !string.IsNullOrWhiteSpace(_clientId());
    public event Action? ConnectionChanged;

    /// <summary>The authorize URL and the PKCE verifier that goes with it.</summary>
    public static (string Url, string Verifier, string State) BuildAuthorizeUrl(string clientId)
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(64));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url(RandomNumberGenerator.GetBytes(16));
        var url = "https://accounts.spotify.com/authorize" +
                  $"?client_id={Uri.EscapeDataString(clientId)}" +
                  "&response_type=code" +
                  $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
                  "&code_challenge_method=S256" +
                  $"&code_challenge={challenge}" +
                  $"&state={state}" +
                  $"&scope={Uri.EscapeDataString(string.Join(' ', Scopes))}";
        return (url, verifier, state);
    }

    /// <summary>Opens the browser at Spotify's consent page and waits (up to 5 minutes) for the redirect.</summary>
    public async Task<bool> ConnectAsync(CancellationToken ct = default)
    {
        var clientId = _clientId();
        if (string.IsNullOrWhiteSpace(clientId)) return false;
        var (url, verifier, state) = BuildAuthorizeUrl(clientId);

        var listener = new TcpListener(IPAddress.Loopback, Port);
        try { listener.Start(); }
        catch (SocketException ex)
        {
            Log.Warn($"Spotify callback port {Port} busy: {ex.Message}");
            return false;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            timeout.CancelAfter(TimeSpan.FromMinutes(5));

            // Every connection is served on its own: a browser may open a spare one that never says anything, and the
            // real redirect must not wait behind it. The first answer that carries this sign-in's state decides.
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var gate = new SemaphoreSlim(1, 1); // one code exchange at a time
            _ = AcceptAsync(listener, state, verifier, clientId, result, gate, timeout.Token);
            bool ok = await result.Task.WaitAsync(timeout.Token);
            if (ok) ConnectionChanged?.Invoke();
            return ok;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Warn($"Spotify sign-in: could not open the browser: {ex.Message}");
            return false;
        }
        finally
        {
            timeout.Cancel(); // ends the connections still waiting
            listener.Stop();
        }
    }

    private async Task AcceptAsync(TcpListener listener, string state, string verifier, string clientId,
        TaskCompletionSource<bool> result, SemaphoreSlim gate, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && !result.Task.IsCompleted)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct); }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { return; }
            _ = ServeAsync(client, state, verifier, clientId, result, gate, ct);
        }
    }

    private async Task ServeAsync(TcpClient client, string state, string verifier, string clientId,
        TaskCompletionSource<bool> result, SemaphoreSlim gate, CancellationToken ct)
    {
        using var connection = client;
        try
        {
            var stream = connection.GetStream();
            using var quiet = CancellationTokenSource.CreateLinkedTokenSource(ct);
            quiet.CancelAfter(TimeSpan.FromSeconds(30)); // a connection that says nothing is let go
            var requestLine = await ReadRequestLineAsync(stream, quiet.Token);
            var parts = requestLine.Split(' ');
            var path = parts.Length > 1 ? parts[1].Split('?')[0] : "";
            if (path != "/callback") { await RespondAsync(stream, 404, "Not found"); return; }

            var query = ParseQuery(requestLine);
            // Another sign-in's redirect (an old tab reloaded): not this one's answer, and no reason to give up.
            if (query.GetValueOrDefault("state") != state)
            {
                await RespondAsync(stream, 400, Page(Loc.T("spotify.authFailed")));
                return;
            }

            await gate.WaitAsync(ct);
            try
            {
                if (result.Task.IsCompleted)
                {
                    await RespondAsync(stream, 200, Page(Loc.T(result.Task.Result ? "spotify.authDone" : "spotify.authFailed")));
                    return;
                }
                // Refused on Spotify's page ("error=access_denied"): the answer is no.
                bool ok = query.TryGetValue("code", out var code) && await ExchangeAsync(new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["code"] = code,
                    ["redirect_uri"] = RedirectUri,
                    ["client_id"] = clientId,
                    ["code_verifier"] = verifier,
                });
                try { await RespondAsync(stream, 200, Page(Loc.T(ok ? "spotify.authDone" : "spotify.authFailed"))); }
                finally { result.TrySetResult(ok); }
            }
            finally { gate.Release(); }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // This connection went away (or the sign-in is over): the others carry on.
        }
    }

    public void Disconnect()
    {
        _accessToken = null;
        _refreshToken = null;
        try { File.Delete(TokenFile); } catch { }
        ConnectionChanged?.Invoke();
    }

    /// <summary>A valid access token, refreshed when needed; null when not connected.</summary>
    public async Task<string?> GetTokenAsync(bool forceRefresh = false)
    {
        if (!forceRefresh && _accessToken is not null && DateTime.UtcNow < _expiresUtc) return _accessToken;
        if (_refreshToken is null) return null;
        var clientId = _clientId();
        if (string.IsNullOrWhiteSpace(clientId)) return null;

        await _refreshGate.WaitAsync();
        try
        {
            if (!forceRefresh && _accessToken is not null && DateTime.UtcNow < _expiresUtc) return _accessToken;
            var ok = await ExchangeAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = _refreshToken,
                ["client_id"] = clientId,
            });
            return ok ? _accessToken : null;
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private async Task<bool> ExchangeAsync(Dictionary<string, string> form)
    {
        try
        {
            using var resp = await Http.PostAsync("https://accounts.spotify.com/api/token", new FormUrlEncodedContent(form));
            var body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
            {
                Log.Warn($"Spotify token exchange failed: {(int)resp.StatusCode} {body}");
                if (resp.StatusCode == HttpStatusCode.BadRequest && form["grant_type"] == "refresh_token")
                    Disconnect(); // revoked
                return false;
            }
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            _accessToken = root.GetProperty("access_token").GetString();
            _expiresUtc = DateTime.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt32() - 60);
            if (root.TryGetProperty("refresh_token", out var rt) && rt.GetString() is { } refresh)
            {
                _refreshToken = refresh;
                SaveRefreshToken(refresh);
            }
            return _accessToken is not null;
        }
        catch (Exception ex)
        {
            Log.Warn($"Spotify token exchange error: {ex.Message}");
            return false;
        }
    }

    // ---------- storage ----------

    private static string? LoadRefreshToken()
    {
        try
        {
            if (!File.Exists(TokenFile)) return null;
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(TokenFile), Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (Exception ex)
        {
            Log.Warn($"Spotify token unreadable: {ex.Message}");
            return null;
        }
    }

    private static void SaveRefreshToken(string token)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!);
            File.WriteAllBytes(TokenFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(token), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex)
        {
            Log.Warn($"Spotify token not saved: {ex.Message}");
        }
    }

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Cueflow.Spotify.v1");

    // ---------- tiny HTTP ----------

    private static async Task<string> ReadRequestLineAsync(NetworkStream stream, CancellationToken ct)
    {
        var buf = new byte[8192];
        int total = 0;
        while (total < buf.Length)
        {
            int n = await stream.ReadAsync(buf.AsMemory(total), ct);
            if (n == 0) break;
            total += n;
            if (Encoding.ASCII.GetString(buf, 0, total).Contains("\r\n\r\n")) break;
        }
        var text = Encoding.ASCII.GetString(buf, 0, total);
        var end = text.IndexOf("\r\n", StringComparison.Ordinal);
        return end < 0 ? text : text[..end];
    }

    private static Dictionary<string, string> ParseQuery(string requestLine)
    {
        var result = new Dictionary<string, string>();
        var parts = requestLine.Split(' ');
        if (parts.Length < 2) return result;
        var q = parts[1].IndexOf('?');
        if (q < 0) return result;
        foreach (var pair in parts[1][(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            result[Uri.UnescapeDataString(kv[0])] = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "";
        }
        return result;
    }

    private static async Task RespondAsync(NetworkStream stream, int status, string html)
    {
        var body = Encoding.UTF8.GetBytes(html);
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status} OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head);
        await stream.WriteAsync(body);
    }

    private static string Page(string message) =>
        "<!DOCTYPE html><meta charset=utf-8><title>Cueflow</title>" +
        "<body style=\"font:16px Segoe UI,sans-serif;background:#111;color:#eee;display:grid;place-items:center;height:90vh\">" +
        $"<div>{WebUtility.HtmlEncode(message)}</div></body>";

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
