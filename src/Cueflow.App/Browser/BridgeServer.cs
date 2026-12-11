using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cueflow.Core;

namespace Cueflow.Browser;

/// <summary>One browser instance (one extension service worker) connected through the relay.</summary>
internal sealed class BridgeConnection
{
    private readonly StreamWriter _writer;
    private readonly object _gate = new();

    public BridgeConnection(int id, StreamWriter writer)
    {
        Id = id;
        _writer = writer;
    }

    public int Id { get; }
    public string Browser { get; set; } = "Browser";
    public string? Origin { get; set; }

    public void Send(object message)
    {
        try
        {
            var json = JsonSerializer.Serialize(message);
            lock (_gate) _writer.WriteLine(json);
        }
        catch (Exception ex)
        {
            Log.Warn($"Bridge send failed: {ex.Message}");
        }
    }
}

/// <summary>
/// Named-pipe server the native-messaging relays connect to. Pipe is current-user-only.
/// Messages are JSON lines; they are raised on the UI thread.
/// </summary>
internal sealed class BridgeServer : IDisposable
{
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly CancellationTokenSource _cts = new();
    private int _nextId;

    public event Action<BridgeConnection, JsonObject>? Message;
    public event Action<BridgeConnection>? Disconnected;

    public void Start()
    {
        for (int i = 0; i < 4; i++) _ = AcceptLoop(); // up to 4 waiting instances = several browsers at once
        Log.Info($"Browser bridge listening on \\\\.\\pipe\\{BridgeNames.PipeName}");
    }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(BridgeNames.PipeName, PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_cts.Token);
                _ = Serve(pipe);
            }
            catch (OperationCanceledException)
            {
                pipe?.Dispose();
                return;
            }
            catch (Exception ex)
            {
                pipe?.Dispose();
                Log.Warn($"Bridge accept failed: {ex.Message}");
                await Task.Delay(1000);
            }
        }
    }

    private async Task Serve(NamedPipeServerStream pipe)
    {
        var conn = new BridgeConnection(Interlocked.Increment(ref _nextId),
            new StreamWriter(pipe, new UTF8Encoding(false), 64 * 1024, leaveOpen: true) { AutoFlush = true, NewLine = "\n" });
        try
        {
            using var reader = new StreamReader(pipe, new UTF8Encoding(false));
            while (!_cts.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(_cts.Token);
                if (line is null) break;
                JsonObject? obj;
                try { obj = JsonNode.Parse(line) as JsonObject; }
                catch { continue; }
                if (obj is null) continue;

                if (obj["type"]?.GetValue<string>() == "origin")
                {
                    conn.Origin = obj["origin"]?.GetValue<string>();
                    continue;
                }
                if (obj["type"]?.GetValue<string>() == "hello")
                {
                    conn.Browser = obj["browser"]?.GetValue<string>() ?? "Browser";
                    Log.Info($"Browser connected: {conn.Browser} (extension {obj["version"]}, {conn.Origin})");
                }
                Post(() => Message?.Invoke(conn, obj));
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Warn($"Bridge connection {conn.Id} ended: {ex.Message}");
        }
        finally
        {
            pipe.Dispose();
            Post(() => Disconnected?.Invoke(conn));
        }
    }

    private void Post(Action a)
    {
        if (_ui is null) a();
        else _ui.Post(_ => a(), null);
    }

    public void Dispose() => _cts.Cancel();
}
