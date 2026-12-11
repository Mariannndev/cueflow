using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Cueflow.Core;
using Microsoft.Win32;

namespace Cueflow.Browser;

/// <summary>Names shared by the extension, the relay and the app.</summary>
internal static class BridgeNames
{
    public const string HostName = "com.cueflow.bridge";

    /// <summary>Fixed by the "key" in browser-extension/manifest.json.</summary>
    public const string ExtensionId = "lfkfolbjcbfdcalaekpfpflfobpnlloe";

    /// <summary>Per-user pipe name (the pipe itself is also restricted to the current user).</summary>
    public static string PipeName =>
        "Cueflow.Bridge." + (WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName);
}

/// <summary>
/// Chrome Native Messaging host mode. The browser starts <c>Cueflow.exe chrome-extension://ID/</c>
/// and speaks length-prefixed JSON over stdio; this relay forwards each message, as one JSON line,
/// to the running app's named pipe and back. If the app is not running it is started (hidden, in the tray).
/// </summary>
internal static class NativeHostRelay
{
    public static bool IsHostInvocation(string[] args) =>
        args.Length > 0 && args[0].StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase);

    public static int Run(string[] args)
    {
        try
        {
            using var stdin = Console.OpenStandardInput();
            using var stdout = Console.OpenStandardOutput();
            using var pipe = ConnectToApp();
            if (pipe is null)
            {
                Log.Warn("Native host: Cueflow is not reachable");
                return 1;
            }

            var origin = args[0];
            var writeLock = new object();
            var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 64 * 1024, leaveOpen: true);
            var writer = new StreamWriter(pipe, new UTF8Encoding(false), 64 * 1024, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
            writer.WriteLine(JsonSerializer.Serialize(new { type = "origin", origin }));

            // App -> browser.
            var toBrowser = new Thread(() =>
            {
                var len = new byte[4];
                try
                {
                    string? line;
                    while ((line = reader.ReadLine()) is not null)
                    {
                        var bytes = Encoding.UTF8.GetBytes(line);
                        if (bytes.Length > 1024 * 1024) continue; // Chrome's limit for host -> extension
                        BinaryPrimitives.WriteInt32LittleEndian(len, bytes.Length);
                        lock (writeLock)
                        {
                            stdout.Write(len);
                            stdout.Write(bytes);
                            stdout.Flush();
                        }
                    }
                }
                catch { /* pipe closed */ }
                Environment.Exit(0); // app went away: let the browser reconnect later
            }) { IsBackground = true };
            toBrowser.Start();

            // Browser -> app.
            var header = new byte[4];
            while (ReadExactly(stdin, header))
            {
                int len = BinaryPrimitives.ReadInt32LittleEndian(header);
                if (len <= 0 || len > 64 * 1024 * 1024) break;
                var body = new byte[len];
                if (!ReadExactly(stdin, body)) break;
                // Chrome sends compact JSON, so it is a single line already.
                writer.WriteLine(Encoding.UTF8.GetString(body));
            }
            return 0; // browser closed the port
        }
        catch (Exception ex)
        {
            Log.Error("Native host relay failed", ex);
            return 1;
        }
    }

    private static NamedPipeClientStream? ConnectToApp()
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            var pipe = new NamedPipeClientStream(".", BridgeNames.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                pipe.Connect(attempt == 0 ? 1500 : 15000);
                return pipe;
            }
            catch (TimeoutException)
            {
                pipe.Dispose();
                if (attempt == 0) StartApp();
            }
        }
        return null;
    }

    private static void StartApp()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is not null)
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
        }
        catch (Exception ex)
        {
            Log.Warn($"Native host could not start Cueflow: {ex.Message}");
        }
    }

    private static bool ReadExactly(Stream s, byte[] buffer)
    {
        int read = 0;
        while (read < buffer.Length)
        {
            int n = s.Read(buffer, read, buffer.Length - read);
            if (n <= 0) return false;
            read += n;
        }
        return true;
    }
}

/// <summary>
/// Registers the native messaging host for Chrome, Edge, Brave, Chromium and Vivaldi (HKCU, no admin).
/// The manifest lives in %USERPROFILE%\Cueflow and points at the current Cueflow.exe, so it follows the app
/// wherever it is installed (including profiles with non-Latin user names: everything here is Unicode).
/// </summary>
internal static class NativeHostRegistration
{
    private static readonly string[] BrowserKeys =
    {
        @"Software\Google\Chrome\NativeMessagingHosts",
        @"Software\Microsoft\Edge\NativeMessagingHosts",
        @"Software\BraveSoftware\Brave-Browser\NativeMessagingHosts",
        @"Software\Chromium\NativeMessagingHosts",
        @"Software\Vivaldi\NativeMessagingHosts",
    };

    public static string ManifestPath { get; } = Core.AppFolders.In("NativeMessagingHost", BridgeNames.HostName + ".json");

    public static void Ensure(IEnumerable<string> extraExtensionIds)
    {
        try
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("no process path");
            var origins = new[] { BridgeNames.ExtensionId }.Concat(extraExtensionIds)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => $"chrome-extension://{id.Trim()}/")
                .Distinct()
                .ToArray();

            var manifest = JsonSerializer.Serialize(new
            {
                name = BridgeNames.HostName,
                description = "Cueflow desktop bridge",
                path = exe,
                type = "stdio",
                allowed_origins = origins,
            }, new JsonSerializerOptions { WriteIndented = true });

            Directory.CreateDirectory(Path.GetDirectoryName(ManifestPath)!);
            if (!File.Exists(ManifestPath) || File.ReadAllText(ManifestPath) != manifest)
                File.WriteAllText(ManifestPath, manifest, new UTF8Encoding(false));

            foreach (var key in BrowserKeys)
            {
                using var k = Registry.CurrentUser.CreateSubKey($@"{key}\{BridgeNames.HostName}");
                if (k.GetValue(null) as string != ManifestPath)
                    k.SetValue(null, ManifestPath);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Native messaging registration failed: {ex.Message}");
        }
    }
}
