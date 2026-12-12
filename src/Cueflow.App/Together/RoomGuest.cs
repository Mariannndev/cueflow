using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text.Json.Nodes;

namespace Cueflow.Together;

/// <summary>
/// A guest's side of a room: connects with the key, then hears what the host plays. Only "state", "pong" and "bye"
/// are listened to; their values are checked where they are used. It pings every few seconds to know the delay.
/// </summary>
internal sealed class RoomGuest : IDisposable
{
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(40);
    private readonly TcpClient _client;
    private readonly Stream _stream;
    private readonly LineReader _reader;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _writing = new(1, 1);
    private long _delayTicks;

    public RoomLink Link { get; }

    /// <summary>One way, half the last round trip.</summary>
    public TimeSpan Delay => TimeSpan.FromTicks(Interlocked.Read(ref _delayTicks));

    /// <summary>What the host plays (on a pool thread).</summary>
    public event Action<JsonObject>? State;

    /// <summary>The room is over for this guest: "bye" when the host closed it, "lost" otherwise (on a pool thread).</summary>
    public event Action<string>? Ended;

    private RoomGuest(TcpClient client, RoomLink link)
    {
        _client = client;
        _stream = client.GetStream();
        _reader = new LineReader(_stream);
        Link = link;
    }

    public static async Task<RoomGuest> ConnectAsync(RoomLink link, CancellationToken ct)
    {
        var client = new TcpClient { NoDelay = true };
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(8));
            await client.ConnectAsync(link.Host, link.Port, cts.Token);
            var guest = new RoomGuest(client, link);
            await guest.SendAsync(new JsonObject { ["type"] = "hello", ["key"] = link.Key, ["v"] = 1 });
            var welcome = RoomWire.Parse(await guest._reader.ReadAsync(TimeSpan.FromSeconds(6), cts.Token));
            if (RoomWire.Text(welcome?["type"]) != "welcome") throw new InvalidDataException("not a room, or a wrong key");
            _ = guest.ListenAsync();
            _ = guest.PingAsync();
            return guest;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private async Task ListenAsync()
    {
        string why = "lost";
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var line = await _reader.ReadAsync(Idle, _stop.Token);
                if (line is null) break;
                var m = RoomWire.Parse(line);
                switch (RoomWire.Text(m?["type"]))
                {
                    case "state": State?.Invoke(m!); break;
                    case "pong":
                        var sent = (long)RoomWire.Number(m!["t"]);
                        var trip = Stopwatch.GetTimestamp() - sent;
                        if (sent > 0 && trip > 0 && trip < Stopwatch.Frequency * 10)
                            Interlocked.Exchange(ref _delayTicks, TimeSpan.FromSeconds(trip / (double)Stopwatch.Frequency / 2).Ticks);
                        break;
                    case "bye": why = "bye"; return;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or InvalidDataException or ObjectDisposedException) { }
        finally
        {
            if (!_stop.IsCancellationRequested) Ended?.Invoke(why);
        }
    }

    private async Task PingAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                await SendAsync(new JsonObject { ["type"] = "ping", ["t"] = Stopwatch.GetTimestamp() });
                await Task.Delay(TimeSpan.FromSeconds(8), _stop.Token);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
    }

    private async Task SendAsync(JsonObject m)
    {
        await _writing.WaitAsync(_stop.Token);
        try { await RoomWire.WriteAsync(_stream, m.ToJsonString(), _stop.Token); }
        finally { _writing.Release(); }
    }

    public void Dispose()
    {
        if (_stop.IsCancellationRequested) return;
        _stop.Cancel();
        _client.Dispose();
    }
}
