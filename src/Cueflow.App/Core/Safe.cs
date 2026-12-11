namespace Cueflow.Core;

/// <summary>
/// Work that runs again and again (timers): one failure is written to the log and the next run tries again.
/// An exception left to the UI thread would close the whole app (see <see cref="ShutdownGuard"/>).
/// </summary>
internal static class Safe
{
    private static readonly Dictionary<string, DateTime> LastLogged = new();

    public static void Run(string what, Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            lock (LastLogged)
            {
                // The same failure ten times a second would fill the log: once a minute is enough.
                if (LastLogged.TryGetValue(what, out var at) && DateTime.UtcNow - at < TimeSpan.FromMinutes(1)) return;
                LastLogged[what] = DateTime.UtcNow;
            }
            Log.Error($"{what} failed", ex);
        }
    }
}
