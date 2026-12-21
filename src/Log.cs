namespace ClipSquatter;

static class Log
{
    static readonly object Gate = new();
    public static string FilePath => Path.Combine(AppSettings.DataDir, "log.txt");

    public static void Write(string message)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(AppSettings.DataDir);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > 1_000_000)
                    File.Move(FilePath, Path.Combine(AppSettings.DataDir, "log.old.txt"), overwrite: true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
            }
            catch { /* logging must never crash the app */ }
        }
    }
}
