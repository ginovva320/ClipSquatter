namespace ClipSquatter;

static class Program
{
    // A copy pointed at a separate data folder (testing) gets its own instance lock.
    static readonly string Suffix = Environment.GetEnvironmentVariable("CLIPSQUATTER_DATA") is { Length: > 0 } d
        ? "." + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(d.ToLowerInvariant())))[..12]
        : "";
    static readonly string MutexName = "ClipSquatter.SingleInstance" + Suffix;
    static readonly string ShowEventName = "ClipSquatter.ShowWindow" + Suffix;

    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, MutexName, out bool isFirst);
        if (!isFirst)
        {
            // Already running: ask that instance to show its window, then leave.
            try { using var ev = EventWaitHandle.OpenExisting(ShowEventName); ev.Set(); } catch { }
            return;
        }

        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var app = new App
        {
            ShowEvent = showEvent,
            StartInBackground = args.Contains("--background", StringComparer.OrdinalIgnoreCase),
        };
        app.InitializeComponent();
        app.Run();
    }
}
