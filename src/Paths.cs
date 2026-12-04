namespace GravityCursor;

/// <summary>数据目录解析：默认 %APPDATA%\GravityCursor，可用 GRAVITYCURSOR_HOME 覆盖（便于测试与便携运行）。</summary>
public static class Paths
{
    public static string Home
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("GRAVITYCURSOR_HOME");
            if (!string.IsNullOrWhiteSpace(custom))
            {
                return custom;
            }

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "GravityCursor");
        }
    }

    public static string EnsureHome()
    {
        try { Directory.CreateDirectory(Home); } catch { }
        return Home;
    }
}
