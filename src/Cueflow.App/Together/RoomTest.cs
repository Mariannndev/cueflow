using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace Cueflow.Together;

/// <summary>The room over this computer's own network: Cueflow.exe --room-test &lt;out.txt&gt;.</summary>
internal static class RoomTest
{
    public static int Run(string report)
    {
        var lines = new List<string>();
        int fails = 0;
        void Check(bool ok, string what) { lines.Add($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) fails++; File.WriteAllLines(report, lines); }
        try { RunAsync(Check).GetAwaiter().GetResult(); }
        catch (Exception ex) { Check(false, "exception " + ex); }
        lines.Add(fails == 0 ? "ALL CHECKS PASSED" : $"{fails} FAILED");
        File.WriteAllLines(report, lines);
        return fails == 0 ? 0 : 1;
    }

    private static async Task RunAsync(Action<bool, string> check)
    {
        check(RoomLink.Parse("cueflow-room://192.168.1.5:47710/AAAAAAAAAAAAAAAAAAAAAA") is { Host: "192.168.1.5", Port: 47710 }, "link parses");
        check(RoomLink.Parse("cueflow-room://[fe80::1]:47710/AAAAAAAAAAAAAAAAAAAAAA") is { Host: "fe80::1" }, "IPv6 link parses");
        foreach (var bad in new[] { "http://192.168.1.5:47710/AAAAAAAAAAAAAAAAAAAAAA", "cueflow-room://192.168.1.5/AAAAAAAAAAAAAAAAAAAAAA",
                     "cueflow-room://192.168.1.5:47710/short", "cueflow-room://u:p@192.168.1.5:47710/AAAAAAAAAAAAAAAAAAAAAA",
                     "cueflow-room://192.168.1.5:47710/AAAAAAAAAAAAAAAAAAAAAA?x=1", "cueflow-room://192.168.1.5:80/AAAAAAAAAAAAAAAAAAAAAA", "" })
            check(RoomLink.Parse(bad) is null, $"bad link refused: '{bad}'");

        using var host = RoomHost.Start(System.Net.IPAddress.Loopback);
        var link = new RoomLink("127.0.0.1", host.Port, host.Key);
        check(RoomLink.Parse(link.ToString()) == link, "own link round-trips");

        // A wrong key: the room says nothing and lets go.
        var wrong = link with { Key = new string('A', 22) };
        bool refused = false;
        try { (await RoomGuest.ConnectAsync(wrong, CancellationToken.None)).Dispose(); } catch { refused = true; }
        check(refused, "wrong key refused");

        // Silence instead of a hello: dropped after a few seconds.
        using (var mute = new TcpClient())
        {
            await mute.ConnectAsync("127.0.0.1", host.Port);
            var buf = new byte[16];
            var read = mute.GetStream().ReadAsync(buf).AsTask();
            bool closed = await Task.WhenAny(read, Task.Delay(8000)) == read && SafeResult(read) == 0;
            check(closed, "silent connection dropped");
        }

        // A huge line instead of a hello: dropped.
        using (var flood = new TcpClient())
        {
            await flood.ConnectAsync("127.0.0.1", host.Port);
            bool dropped;
            try
            {
                await flood.GetStream().WriteAsync(Encoding.ASCII.GetBytes(new string('x', 20000)));
                var buf = new byte[16];
                var read = flood.GetStream().ReadAsync(buf).AsTask();
                dropped = await Task.WhenAny(read, Task.Delay(8000)) == read && SafeResult(read) == 0;
            }
            catch (IOException) { dropped = true; }
            check(dropped, "oversized line dropped");
        }

        // A real guest hears the state; one who comes later gets the last one at once.
        var a = await RoomGuest.ConnectAsync(link, CancellationToken.None);
        var gotA = new TaskCompletionSource<JsonObject>();
        a.State += m => gotA.TrySetResult(m);
        await Task.Delay(200);
        check(host.GuestCount == 1, "one guest counted");
        host.Send(new JsonObject { ["type"] = "state", ["title"] = "Стефанія", ["artist"] = "KALUSH", ["pos"] = 12.5, ["playing"] = true });
        var ma = await Within(gotA.Task);
        check(RoomWire.Text(ma?["title"]) == "Стефанія" && RoomWire.Number(ma?["pos"]) == 12.5, "guest hears the song");
        var b = await RoomGuest.ConnectAsync(link, CancellationToken.None);
        var gotB = new TaskCompletionSource<JsonObject>();
        b.State += m => gotB.TrySetResult(m);
        // (the last state may arrive before the handler is set: ask again by sending a new one)
        host.Send(new JsonObject { ["type"] = "state", ["title"] = "Стефанія", ["artist"] = "KALUSH", ["pos"] = 13, ["playing"] = false });
        var mb = await Within(gotB.Task);
        check(mb is not null && RoomWire.Text(mb["artist"]) == "KALUSH", "second guest hears it");

        // At most eight.
        var more = new List<RoomGuest>();
        for (int i = 0; i < RoomHost.MaxGuests; i++)
            try { more.Add(await RoomGuest.ConnectAsync(link, CancellationToken.None)); } catch { }
        await Task.Delay(300);
        check(host.GuestCount == RoomHost.MaxGuests, $"no more than {RoomHost.MaxGuests} guests (have {host.GuestCount})");

        // Closing: guests hear goodbye.
        var ended = new TaskCompletionSource<string>();
        a.Ended += why => ended.TrySetResult(why);
        host.Dispose();
        check(await Within(ended.Task) == "bye", "guests told the room closed");
        a.Dispose(); b.Dispose();
        foreach (var g in more) g.Dispose();
    }

    private static int SafeResult(Task<int> t) { try { return t.Result; } catch { return 0; } }

    private static async Task<T?> Within<T>(Task<T> t) where T : class =>
        await Task.WhenAny(t, Task.Delay(5000)) == t ? t.Result : null;
}
