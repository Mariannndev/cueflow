using System.Text.Json.Nodes;
using Cueflow.Core;
using Cueflow.Together;

namespace Cueflow.Stage;

/// <summary>The "listen together" panel on the stage: open a room or join one; the room itself lives in the app.</summary>
internal sealed partial class StageController
{
    private TogetherController? _together;

    public void UseTogether(TogetherController together)
    {
        _together = together;
        together.Changed += () => { if (_pageReady) SendTogether(); };
    }

    private void OnTogether(JsonObject m)
    {
        if (_together is not { } t) return;
        string? Text(string key) => m[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        switch (Text("op"))
        {
            case "open": t.Open(); break;
            case "join": t.Join(Text("link") ?? ""); break;
            case "leave": t.Leave(); break;
            case "address": t.UseAddress(Text("address") ?? ""); break;
            case "clear": t.ClearError(); break;
            case "copy":
                if (t.Link is { } link)
                {
                    try { System.Windows.Clipboard.SetText(link); Notice(Loc.T("together.copied")); }
                    catch (Exception ex) { Log.Warn($"Room: copy failed: {ex.Message}"); }
                }
                break;
            default: SendTogether(); break;
        }
    }

    private void SendTogether()
    {
        if (_together is not { } t) return;
        _window?.Send(new JsonObject
        {
            ["type"] = "together", ["role"] = t.Role, ["link"] = t.Link, ["guests"] = t.Guests, ["status"] = t.Status, ["error"] = t.Error,
            ["address"] = t.Address, ["addresses"] = new JsonArray(t.Addresses.Select(a => (JsonNode)a).ToArray()),
        });
    }
}
