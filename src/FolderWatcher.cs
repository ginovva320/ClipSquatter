namespace ClipSquatter;

/// <summary>Watches folders (and their subfolders) and reports video files that appear.</summary>
sealed class FolderWatcher : IDisposable
{
    static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".mov", ".avi", ".webm", ".m4v", ".wmv", ".flv",
        ".ts", ".mts", ".m2ts", ".mpg", ".mpeg", ".3gp",
    };

    public const string TempSuffix = ".converting.mp4";

    readonly Action<string> onVideo;
    readonly List<FileSystemWatcher> watchers = new();
    string outputFolder = "";

    public FolderWatcher(Action<string> onVideo) => this.onVideo = onVideo;

    public void Update(IEnumerable<WatchFolder> folders, string output)
    {
        DisposeWatchers();
        outputFolder = output;
        foreach (var wf in folders)
        {
            var folder = wf.Folder;
            if (!Directory.Exists(folder))
            {
                Log.Write($"Watch folder not found, skipping: {folder}");
                continue;
            }
            var w = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = wf.IncludeSubfolders,
                NotifyFilter = NotifyFilters.FileName,
                InternalBufferSize = 64 * 1024,
            };
            w.Created += (_, e) => Report(e.FullPath);
            w.Renamed += (_, e) => Report(e.FullPath);
            w.Error += (_, e) =>
            {
                Log.Write($"Watcher error on {folder}: {e.GetException().Message}");
                try { w.EnableRaisingEvents = false; w.EnableRaisingEvents = true; } catch { }
            };
            w.EnableRaisingEvents = true;
            watchers.Add(w);
        }
    }

    void Report(string path)
    {
        if (IsVideo(path, outputFolder)) onVideo(path);
    }

    /// <summary>True for video files that aren't our own output or temp files.</summary>
    public static bool IsVideo(string path, string outputFolder) =>
        VideoExtensions.Contains(Path.GetExtension(path))
        && !path.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase)
        && !(outputFolder.Length > 0 && PathUtil.IsInside(path, outputFolder));

    public static List<string> FindExisting(string folder, string outputFolder)
    {
        try
        {
            var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            return Directory.EnumerateFiles(folder, "*", opts).Where(p => IsVideo(p, outputFolder)).ToList();
        }
        catch { return new(); }
    }

    void DisposeWatchers()
    {
        foreach (var w in watchers) w.Dispose();
        watchers.Clear();
    }

    public void Dispose() => DisposeWatchers();
}

static class PathUtil
{
    /// <summary>True if <paramref name="path"/> is <paramref name="folder"/> or anything under it.</summary>
    public static bool IsInside(string path, string folder)
    {
        try
        {
            var p = Path.GetFullPath(path).TrimEnd('\\') + "\\";
            var f = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
            return p.StartsWith(f, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static bool SameFile(string? a, string? b) =>
        a != null && b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public static bool SameFolder(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }
}
