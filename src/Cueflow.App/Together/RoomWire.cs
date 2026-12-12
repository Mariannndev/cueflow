using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Cueflow.Together;

/// <summary>
/// "Listening together": the room's address and its key, as one line the host gives to friends:
/// cueflow-room://192.168.1.5:47710/&lt;key&gt;. The key is 16 random bytes; without it the room says nothing.
/// </summary>
internal sealed record RoomLink(string Host, int Port, string Key)
{
    public const string Prefix = "cueflow-room://";

    public override string ToString() => $"{Prefix}{(Host.Contains(':') ? $"[{Host}]" : Host)}:{Port}/{Key}";

    public static RoomLink? Parse(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 300 || !text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return null;
        if (!Uri.TryCreate("http://" + text[Prefix.Length..], UriKind.Absolute, out var u)) return null;
        if (u.UserInfo.Length > 0 || u.Query.Length > 0 || u.Fragment.Length > 0) return null;
        if (u.HostNameType is not (UriHostNameType.IPv4 or UriHostNameType.IPv6 or UriHostNameType.Dns)) return null;
        if (u.Port is < 1024 or > 65535) return null; // no port written means 80: not a room
        var key = u.AbsolutePath.Trim('/');
        if (!Regex.IsMatch(key, "^[A-Za-z0-9_-]{22}$")) return null;
        return new RoomLink(u.IdnHost.Trim('[', ']'), u.Port, key);
    }
}

/// <summary>The room speaks in lines of JSON, each at most <see cref="MaxLine"/> bytes; a longer one ends the talk.</summary>
internal static class RoomWire
{
    public const int MaxLine = 4096;

    public static JsonObject? Parse(string? line)
    {
        if (string.IsNullOrEmpty(line)) return null;
        try { return JsonNode.Parse(line) as JsonObject; } catch { return null; }
    }

    public static string? Text(JsonNode? n, int max = 300) =>
        n is JsonValue v && v.TryGetValue<string>(out var s) ? (s.Length > max ? s[..max] : s) : null;

    public static double Number(JsonNode? n) =>
        n is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : 0;

    public static async Task WriteAsync(Stream stream, string line, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(5)); // a peer that stops reading does not hold the room up
        await stream.WriteAsync(bytes, cts.Token);
    }

    /// <summary>The address friends on this network reach this computer at, best first (Wi-Fi or cable, then VPNs).</summary>
    public static IReadOnlyList<string> Addresses()
    {
        var list = new List<string>();
        try
        {
            // The way out to a private network (nothing is sent: a UDP "connect" only picks the interface).
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.Connect("10.255.255.255", 1);
            if (s.LocalEndPoint is IPEndPoint ep && !IPAddress.IsLoopback(ep.Address) && !ep.Address.Equals(IPAddress.Any)) list.Add(ep.Address.ToString());
        }
        catch (SocketException) { }
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var a in nic.GetIPProperties().UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(a.Address)) continue;
                    var text = a.Address.ToString();
                    if (text.StartsWith("169.254.", StringComparison.Ordinal) || list.Contains(text)) continue;
                    list.Add(text);
                }
            }
        }
        catch (NetworkInformationException) { }
        return list;
    }
}

/// <summary>Reads lines from a stream, refusing any longer than <see cref="RoomWire.MaxLine"/>.</summary>
internal sealed class LineReader
{
    private readonly Stream _stream;
    private readonly byte[] _buffer = new byte[2048];
    private int _start, _end;

    public LineReader(Stream stream) => _stream = stream;

    /// <summary>The next line, or null when the other side has gone.</summary>
    public async Task<string?> ReadAsync(TimeSpan idle, CancellationToken ct)
    {
        using var line = new MemoryStream();
        while (true)
        {
            if (_start == _end)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(idle);
                _start = 0;
                _end = await _stream.ReadAsync(_buffer, cts.Token);
                if (_end == 0) return null;
            }
            int nl = Array.IndexOf(_buffer, (byte)'\n', _start, _end - _start);
            int take = (nl < 0 ? _end : nl) - _start;
            if (line.Length + take > RoomWire.MaxLine) throw new InvalidDataException("line too long");
            line.Write(_buffer, _start, take);
            if (nl >= 0)
            {
                _start = nl + 1;
                return Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length).TrimEnd('\r');
            }
            _start = _end;
        }
    }
}
