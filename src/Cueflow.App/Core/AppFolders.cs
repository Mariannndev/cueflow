namespace Cueflow.Core;

/// <summary>
/// Everything Cueflow keeps (settings, sign-ins, queue, covers) is in one folder: %USERPROFILE%\Cueflow.
/// Not under AppData: Windows gives a program started from a Store app (a terminal in it, for example) a private
/// copy of AppData, and Cueflow then looked signed out and reset, depending on where it was started from.
/// </summary>
internal static class AppFolders
{
    public static string Data { get; } = Open();

    public static string In(params string[] parts) => Path.Combine(parts.Prepend(Data).ToArray());

    private static string Open()
    {
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Cueflow");
        Directory.CreateDirectory(data);
        return data;
    }
}
