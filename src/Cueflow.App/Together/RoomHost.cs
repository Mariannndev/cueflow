using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Cueflow.Core;

namespace Cueflow.Together;

/// <summary>
/// The host's side of a room: a small listener that tells its guests what plays (the song, where in it, playing or
/// not). Nothing else goes out and nothing a guest says is acted on, except a ping. A guest must first give the
/// room's key; at most <see cref="MaxGuests"/> are in at once, and a silent connection is let go.
/// </summary>
internal sealed class RoomHost : IDisposable
{
    public const int FirstPort = 47710, MaxGuests = 8;
    private const int MaxWaiting = 16;
    private static readonly TimeSpan HelloTime = TimeSpan.FromSeconds(5), Idle = TimeSpan.FromSeconds(45);

    private readonly TcpListener _listener;
    private readonly byte[] _key;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Peer> _guests = new();
    private int _waiting;
    private volatile string? _last;

    public string Key { get; }
    public int Port { get; }
    public int GuestCount { get { lock (_guests) return _guests.Count; } }

    /// <summary>Someone came in or left (on a pool thread).</summary>
    public event Action? GuestsChanged;

    private sealed class Peer
    {
        public required TcpClient Client { get; init; }
        public required Stream Stream { get; init; }
        public SemaphoreSlim Writing { get; } = new(1, 1);
    }

    /// <param name="only">Listen on this address only (the self-test uses this computer's own, so no firewall asks).</param>
    public static RoomHost Start(IPAddress? only = null)
    {
        for (int port = FirstPort; port < FirstPort + 20; port++)
        {
            var listener = new TcpListener(only ?? IPAddress.Any, port);
            try { listener.Start(MaxWaiting); }
            catch (SocketException) { continue; } // taken
            return new RoomHost(listener, port);
        }
        throw new IOException("no free port for a room");
    }

    private RoomHost(TcpListener listener, int port)
    {
        _listener = listener;
        Port = port;
        var bytes = RandomNumberGenerator.GetBytes(16);
        Key = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        _key = Encoding.ASCII.GetBytes(Key);
        _ = AcceptAsync();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException ex) { Log.Warn($"Room: accept failed: {ex.Message}"); continue; }
            if (Interlocked.Increment(ref _waiting) > MaxWaiting || GuestCount >= MaxGuests)
            {
                Interlocked.Decrement(ref _waiting);
                client.Dispose();
                continue;
            }
            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        Peer? peer = null;
        bool waiting = true;
        try
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            var reader = new LineReader(stream);
            var hello = RoomWire.Parse(await reader.ReadAsync(HelloTime, _stop.Token));
            Interlocked.Decrement(ref _waiting);
            waiting = false;
            if (!KeyFits(hello)) { Log.Info("Room: a connection without the key was turned away"); return; }

            peer = new Peer { Client = client, Stream = stream };
            lock (_guests)
            {
                if (_guests.Count >= MaxGuests) return;
                _guests.Add(peer);
            }
            Log.Info($"Room: a guest came in ({GuestCount})");
            GuestsChanged?.Invoke();
            await SendAsync(peer, new JsonObject { ["type"] = "welcome", ["v"] = 1 }.ToJsonString());
            if (_last is { } last) await SendAsync(peer, last);

            while (!_stop.IsCancellationRequested)
            {
                var m = RoomWire.Parse(await reader.ReadAsync(Idle, _stop.Token) ?? throw new EndOfStreamException());
                if (RoomWire.Text(m?["type"]) == "ping")
                    await SendAsync(peer, new JsonObject { ["type"] = "pong", ["t"] = RoomWire.Number(m!["t"]) }.ToJsonString());
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or InvalidDataException or ObjectDisposedException) { }
        finally
        {
            if (waiting) Interlocked.Decrement(ref _waiting);
            bool left = false;
            if (peer is not null) lock (_guests) left = _guests.Remove(peer);
            client.Dispose();
            if (left)
            {
                Log.Info($"Room: a guest left ({GuestCount})");
                GuestsChanged?.Invoke();
            }
        }
    }

    private bool KeyFits(JsonObject? hello)
    {
        if (RoomWire.Text(hello?["type"]) != "hello" || RoomWire.Text(hello!["key"], 64) is not { } key) return false;
        var given = Encoding.ASCII.GetBytes(key);
        return given.Length == _key.Length && CryptographicOperations.FixedTimeEquals(given, _key);
    }

    /// <summary>What plays now, to every guest; a guest who comes in later gets the last one at once.</summary>
    public void Send(JsonObject state)
    {
        var line = state.ToJsonString();
        _last = line;
        Peer[] all;
        lock (_guests) all = _guests.ToArray();
        foreach (var p in all) _ = SendAsync(p, line);
    }

    private async Task SendAsync(Peer peer, string line)
    {
        try { await peer.Writing.WaitAsync(_stop.Token); }
        catch (OperationCanceledException) { return; }
        try { await RoomWire.WriteAsync(peer.Stream, line, _stop.Token); }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { peer.Client.Dispose(); }
        finally { peer.Writing.Release(); }
    }

    public void Dispose()
    {
        if (_stop.IsCancellationRequested) return;
        Peer[] all;
        lock (_guests) all = _guests.ToArray();
        // A short goodbye, so the guests can say the room closed rather than that it was lost.
        var bye = Encoding.UTF8.GetBytes(new JsonObject { ["type"] = "bye" }.ToJsonString() + "\n");
        foreach (var p in all)
        {
            if (!p.Writing.Wait(200)) continue;
            try { p.Stream.WriteTimeout = 500; p.Stream.Write(bye); } catch { }
            finally { p.Writing.Release(); }
        }
        _stop.Cancel();
        try { _listener.Stop(); } catch { }
        foreach (var p in all) p.Client.Dispose();
        Log.Info("Room: closed");
    }
}
