namespace FilmField.Services;

internal static class DiagLog
{
    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FilmField");
    private static readonly string Flag = Path.Combine(Dir, "vlc-diag.enable");
    private static readonly string Log = Path.Combine(Dir, "vlc-diag.log");
    private static readonly object Gate = new();

    internal static void Write(string message)
    {
        try
        {
            if (!File.Exists(Flag))
            {
                return;
            }
            var text = $"[{DateTime.Now:HH:mm:ss.fff}] t{Environment.CurrentManagedThreadId} {message}\n";
            lock (Gate)
            {
                File.AppendAllText(Log, text);
            }
        }
        catch
        {
        }
    }
}
