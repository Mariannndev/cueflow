using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Cueflow.Core;

/// <summary>
/// JSON-dictionary localization, switchable at runtime without restart.
/// Dictionaries are embedded from Localization/*.json; a missing key falls back to English, then to the key.
/// </summary>
internal static class Loc
{
    private const string Prefix = "Cueflow.Localization.";
    // Known names so every language file need not be parsed at start just to list them; an unknown file still loads its own.
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["de"] = "Deutsch",
        ["en"] = "English",
        ["es"] = "Español",
        ["fr"] = "Français",
        ["ja"] = "日本語",
        ["ko"] = "한국어",
        ["pt-BR"] = "Português (Brasil)",
        ["tr"] = "Türkçe",
        ["uk"] = "Українська",
        ["zh-CN"] = "简体中文",
    };
    private static Dictionary<string, string> _english = new();
    private static Dictionary<string, string> _current = new();

    public static string Language { get; private set; } = "en";

    public static event EventHandler? Changed;

    /// <summary>Language codes that have a dictionary, with their native names.</summary>
    public static IReadOnlyList<(string Code, string Name)> Available { get; private set; } = Array.Empty<(string, string)>();

    public static void Initialize(string? preferred)
    {
        var asm = Assembly.GetExecutingAssembly();
        Available = asm.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
            .Select(n => n[Prefix.Length..^5])
            .Select(code => (Code: code, Name: Names.TryGetValue(code, out var name) ? name : Load(code).GetValueOrDefault("language.name", code)))
            .OrderBy(x => x.Code == "en" ? "" : x.Name, StringComparer.CurrentCulture)
            .ToList();

        _english = Load("en");
        SetLanguage(preferred ?? Detect(), raise: false);
    }

    public static string T(string key) =>
        _current.TryGetValue(key, out var v) ? v :
        _english.TryGetValue(key, out var e) ? e : key;

    public static string T(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);

    public static void SetLanguage(string code, bool raise = true)
    {
        if (!Available.Any(a => a.Code == code))
            code = "en";
        Language = code;
        _current = code == "en" ? _english : Load(code);
        if (raise)
            Changed?.Invoke(null, EventArgs.Empty);
    }

    private static string Detect()
    {
        var ui = CultureInfo.CurrentUICulture;
        foreach (var candidate in new[] { ui.Name, ui.TwoLetterISOLanguageName })
            if (Available.Any(a => a.Code.Equals(candidate, StringComparison.OrdinalIgnoreCase)))
                return Available.First(a => a.Code.Equals(candidate, StringComparison.OrdinalIgnoreCase)).Code;
        // pt-PT → pt-BR, zh-Hans-SG → zh-CN: same language, nearest dictionary.
        var prefix = ui.TwoLetterISOLanguageName + "-";
        return Available.FirstOrDefault(a => a.Code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Code ?? "en";
    }

    private static Dictionary<string, string> Load(string code)
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Prefix + code + ".json");
            if (s is null) return new();
            return JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? new();
        }
        catch (Exception ex)
        {
            Log.Warn($"Localization '{code}' failed to load: {ex.Message}");
            return new();
        }
    }
}
