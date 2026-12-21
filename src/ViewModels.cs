using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ClipSquatter;

abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name!);
        return true;
    }

    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

sealed class MainViewModel : ObservableObject
{
    public ObservableCollection<QueueItem> Queue { get; } = new();
    public ObservableCollection<HistoryItem> History { get; } = new();

    public MainViewModel()
    {
        Queue.CollectionChanged += (_, _) => { Raise(nameof(HasQueue)); Raise(nameof(QueueHeader)); };
        History.CollectionChanged += (_, _) => { Raise(nameof(HasHistory)); Raise(nameof(NoHistory)); };
    }

    string statusText = "";
    public string StatusText { get => statusText; set => Set(ref statusText, value); }

    bool paused;
    public bool Paused
    {
        get => paused;
        set
        {
            if (!Set(ref paused, value)) return;
            Raise(nameof(PauseGlyph)); Raise(nameof(PauseTip)); Raise(nameof(IdleText));
        }
    }
    public string PauseGlyph => paused ? "\uE768" : "\uE769";
    public string PauseTip => paused ? "Resume" : "Pause";

    // Converting now
    string? currentName;
    public string? CurrentName
    {
        get => currentName;
        set { if (Set(ref currentName, value)) { Raise(nameof(HasCurrent)); Raise(nameof(IsIdle)); } }
    }
    public bool HasCurrent => currentName != null;
    public bool IsIdle => currentName == null;
    public string IdleText => paused
        ? "Paused. New videos will wait in the queue."
        : "Nothing converting right now. New videos start automatically.";

    string currentDetail = "";
    public string CurrentDetail { get => currentDetail; set => Set(ref currentDetail, value); }

    double progress;
    public double Progress { get => progress; set => Set(ref progress, value); }

    bool indeterminate = true;
    public bool Indeterminate { get => indeterminate; set => Set(ref indeterminate, value); }

    string progressText = "";
    public string ProgressText { get => progressText; set => Set(ref progressText, value); }

    // Up next
    public bool HasQueue => Queue.Count > 0;
    public string QueueHeader => $"Up next ({Queue.Count})";

    // Converted
    public bool HasHistory => History.Count > 0;
    public bool NoHistory => History.Count == 0;

    HistoryItem? selected;
    public HistoryItem? Selected { get => selected; set => Set(ref selected, value); }

    // Short confirmation line at the bottom of the window ("Copied…")
    string flash = "";
    public string Flash { get => flash; set { if (Set(ref flash, value)) Raise(nameof(HasFlash)); } }
    public bool HasFlash => flash.Length > 0;
}

sealed class QueueItem
{
    public QueueItem(string path, bool ready) { Path = path; Ready = ready; }
    public string Path { get; }
    public bool Ready { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string Note => Ready ? "" : "still being saved…";
    public bool HasNote => !Ready;
}

sealed class HistoryItem
{
    public HistoryItem(HistoryEntry entry) => Entry = entry;
    public HistoryEntry Entry { get; }

    public bool IsDone => !Entry.Failed;
    public bool IsFailed => Entry.Failed;
    public string Glyph => Entry.Failed ? "\uE7BA" : "\uE930";
    public string Name => System.IO.Path.GetFileName(Entry.Output ?? Entry.Source);
    public string ToolTip => Entry.Output is { } o ? $"{Entry.Source}\n→ {o}" : Entry.Source;

    public string Detail => Entry.Failed
        ? $"{When(Entry.FinishedAt)} · {Entry.Error}"
        : $"{When(Entry.FinishedAt)} · {Size(Entry.SourceBytes)} → {Size(Entry.OutputBytes)}";

    static string When(DateTime t)
    {
        var time = t.ToString("t");
        if (t.Date == DateTime.Today) return time;
        if (t.Date == DateTime.Today.AddDays(-1)) return "Yesterday " + time;
        return t.ToString("MMM d") + ", " + time;
    }

    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.#} MB",
        _ => $"{Math.Max(1, bytes / 1024)} KB",
    };
}
