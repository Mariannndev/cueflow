using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cueflow.Core;

namespace Cueflow.License;

internal enum LicenseState { None, Active, Expired, Invalid, Revoked }

/// <summary>
/// Licence activation that a slow or offline Windows start can never undo:
/// the key is verified locally (ECDSA signature, microseconds), the activation is cached DPAPI-encrypted,
/// and the optional online check (only for revoked keys) runs later in the background with a short timeout.
/// Network errors, timeouts and server outages never deactivate; only an explicit "revoked" answer does.
/// </summary>
internal sealed class LicenseService
{
    /// <summary>Public key from tools/LicenseTool (newkeys). Replace it with your own before release.</summary>
    private const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEQf8MdVDu3B2ehMhmwFBJffbc/z8km7j5/r9BIaOHV1d3LVJNhNxkZyAhkXR1O0M0UvlO8/pkONu2Q+rjcJtxBA==";

    private static string CachePath => Path.Combine(ConfigStore.DirectoryPath, "license.dat");

    private sealed class Cache
    {
        public string Key { get; set; } = "";
        public DateTime ActivatedUtc { get; set; }
        public DateTime? LastOnlineOkUtc { get; set; }
        public bool Revoked { get; set; }
    }

    private readonly ConfigStore _config;
    private Cache? _cache;
    private Timer? _check;

    public LicenseService(ConfigStore config)
    {
        _config = config;
        Load();
    }

    public LicenseState State { get; private set; }
    public LicensePayload? Payload { get; private set; }
    public bool IsPro => State == LicenseState.Active && Payload?.Edition is "pro" or "lifetime";

    public event EventHandler? Changed;

    /// <summary>Text for the settings window.</summary>
    public string Describe() => State switch
    {
        LicenseState.Active => Payload!.Expires is { } x
            ? Loc.T("license.activeUntil", Payload.Name, Payload.Edition.ToUpperInvariant(), x.ToString("d", System.Globalization.CultureInfo.CurrentCulture))
            : Loc.T("license.active", Payload.Name, Payload.Edition.ToUpperInvariant()),
        LicenseState.Expired => Loc.T("license.expired", Payload?.Expires?.ToString("d", System.Globalization.CultureInfo.CurrentCulture) ?? ""),
        LicenseState.Revoked => Loc.T("license.revoked"),
        LicenseState.Invalid => Loc.T("license.invalid"),
        _ => Loc.T("license.none"),
    };

    private static ECDsa Key()
    {
        var k = ECDsa.Create();
        k.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey), out _);
        return k;
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(CachePath)) { Evaluate(null); return; }
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(CachePath), Entropy, DataProtectionScope.CurrentUser);
            _cache = JsonSerializer.Deserialize<Cache>(plain);
        }
        catch (Exception ex)
        {
            // A damaged cache is not a reason to lose the activation: keep the file for the next try.
            Log.Warn($"Licence cache unreadable: {ex.Message}");
            _cache = null;
        }
        Evaluate(_cache);
    }

    private void Evaluate(Cache? c)
    {
        Payload = null;
        if (c is null || c.Key.Length == 0) { State = LicenseState.None; return; }
        using var key = Key();
        var p = LicenseFormat.Verify(c.Key, key);
        if (p is null) { State = LicenseState.Invalid; return; }
        Payload = p;
        if (c.Revoked) State = LicenseState.Revoked;
        // A day of slack for clocks and time zones.
        else if (p.Expires is { } x && DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)) > x) State = LicenseState.Expired;
        else State = LicenseState.Active;
    }

    /// <summary>Activate a key typed or pasted by the user. Works offline.</summary>
    public bool Activate(string key)
    {
        key = LicenseFormat.Normalize(key);
        using var pub = Key();
        var p = LicenseFormat.Verify(key, pub);
        if (p is null) return false;
        var c = new Cache { Key = key, ActivatedUtc = DateTime.UtcNow };
        Evaluate(c);
        if (State is LicenseState.Active or LicenseState.Expired)
        {
            _cache = c;
            Save();
            Log.Info($"Licence activated: {p.Edition} for {p.Name} ({p.Id})");
            Changed?.Invoke(this, EventArgs.Empty);
            ScheduleOnlineCheck(TimeSpan.FromSeconds(3));
        }
        return State == LicenseState.Active;
    }

    public void Deactivate()
    {
        _cache = null;
        try { if (File.Exists(CachePath)) File.Delete(CachePath); } catch { }
        Evaluate(null);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Cueflow.license.v1");

    private void Save()
    {
        if (_cache is null) return;
        try
        {
            var data = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(_cache), Entropy, DataProtectionScope.CurrentUser);
            var tmp = CachePath + ".tmp";
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, CachePath, overwrite: true);
        }
        catch (Exception ex) { Log.Warn($"Licence cache save: {ex.Message}"); }
    }

    // ---------- optional online check (revocation only) ----------

    /// <summary>Start of the app: check much later than startup, so a slow boot or a missing network never matters.</summary>
    public void Start() => ScheduleOnlineCheck(TimeSpan.FromMinutes(2));

    private void ScheduleOnlineCheck(TimeSpan delay)
    {
        if (string.IsNullOrWhiteSpace(_config.Current.License.CheckUrl) || _cache is null) return;
        _check?.Dispose();
        _check = new Timer(_ => _ = CheckOnlineAsync(), null, delay, TimeSpan.FromHours(24));
    }

    /// <summary>
    /// POST {"id","key","machine"} → {"status":"ok"|"revoked"}. Anything else (offline, 5xx, timeout, garbage)
    /// leaves the activation exactly as it is.
    /// </summary>
    public async Task<string> CheckOnlineAsync()
    {
        var url = _config.Current.License.CheckUrl;
        var c = _cache;
        if (string.IsNullOrWhiteSpace(url) || c is null || Payload is null) return "skipped";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Cueflow/" + typeof(LicenseService).Assembly.GetName().Version);
            var body = JsonSerializer.Serialize(new { id = Payload.Id, key = c.Key, machine = MachineHash() });
            using var resp = await http.PostAsync(url, new StringContent(body, Encoding.UTF8, "application/json"));
            if (!resp.IsSuccessStatusCode) { Log.Info($"Licence check: HTTP {(int)resp.StatusCode}, keeping the activation"); return "kept"; }
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var status = doc.RootElement.TryGetProperty("status", out var s) ? s.GetString() : null;
            if (status == "revoked")
            {
                c.Revoked = true;
                Log.Warn($"Licence {Payload.Id} was revoked by the server");
            }
            else if (status == "ok") { c.LastOnlineOkUtc = DateTime.UtcNow; c.Revoked = false; }
            else return "kept";
            Save();
            var before = State;
            Evaluate(c);
            if (State != before) Changed?.Invoke(this, EventArgs.Empty);
            return status!;
        }
        catch (Exception ex)
        {
            Log.Info($"Licence check skipped ({ex.GetType().Name}): activation kept");
            return "kept";
        }
    }

    /// <summary>Anonymous per-machine id (hash), so a server can count devices without learning anything.</summary>
    private static string MachineHash()
    {
        string guid = "";
        try { guid = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", "") as string ?? ""; } catch { }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("Cueflow|" + guid)))[..32];
    }
}
