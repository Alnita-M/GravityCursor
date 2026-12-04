namespace GravityCursor;

public static class Log
{
    private static readonly object Gate = new();
    private const long MaxBytes = 512 * 1024;

    private static string FileName => Path.Combine(Paths.Home, "gravitycursor.log");

    /// <summary>超过阈值时轮转成 .old，保留上一份历史而不是直接删除。</summary>
    public static void Rotate()
    {
        try
        {
            var file = new FileInfo(FileName);
            if (!file.Exists || file.Length <= MaxBytes) return;

            var old = FileName + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(FileName, old);
        }
        catch { }
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message) => Write("ERR ", message);

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Paths.Home);
                File.AppendAllText(
                    FileName,
                    $"{DateTime.Now:MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
