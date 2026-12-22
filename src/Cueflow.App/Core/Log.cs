namespace Cueflow.Core;

/// <summary>Tiny append-only file logger (no dependencies, never throws).</summary>
internal static class Log
{
    // Synthetic tracks and intentionally failed starts should not appear in the user's player log.
    private static readonly bool OfflineCheck = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault()
        is "--queue-selftest" or "--search-selftest" or "--clip-selftest" or "--glass-compile" or "--fx-render";
    // The web players' checks need their lines, but next to their report: --webplayer-test <what> <outDir>.
    private static readonly string? CheckDir = Environment.GetCommandLineArgs().Skip(1).ToArray() is ["--webplayer-test", _, var dir, ..] ? dir : null;
    private static readonly object Gate = new();

    public static string Directory { get; } =
        Core.AppFolders.In("logs");

    public static string FilePath { get; } = Path.Combine(CheckDir ?? Directory, "cueflow.log");

    public static string LastIssue { get; private set; } = "—";
    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex}");

    private static void Write(string level, string message)
    {
        if (OfflineCheck) return;
        try
        {
            lock (Gate)
            {
                if (level != "INFO") LastIssue = $"{DateTime.Now:HH:mm:ss} · {message.Split('\n')[0]}";
                System.IO.Directory.CreateDirectory(CheckDir ?? Directory);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 2 * 1024 * 1024)
                    File.Move(FilePath, FilePath + ".old", overwrite: true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }
}
