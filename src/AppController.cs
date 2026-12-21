using System.Collections.Specialized;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ClipSquatter;

/// <summary>The app itself: tray icon, folder watcher, converter, history and windows.</summary>
sealed class AppController
{
    readonly App app;
    readonly Dispatcher ui;
    readonly Converter converter;
    readonly FolderWatcher watcher;
    readonly List<HistoryEntry> history;
    readonly Forms.NotifyIcon tray;
    readonly Forms.ToolStripMenuItem pauseItem;
    readonly System.Drawing.Icon idleIcon = AppIcons.Make(AppIcons.Blue);
    readonly System.Drawing.Icon busyIcon = AppIcons.Make(AppIcons.Amber);
    readonly System.Drawing.Icon pausedIcon = AppIcons.Make(AppIcons.Gray, pauseSymbol: true);
    readonly DispatcherTimer flashTimer = new() { Interval = TimeSpan.FromSeconds(4) };

    AppSettings settings;
    MainWindow? window;
    SettingsWindow? settingsWindow;
    string? lastCurrent;
    int batchDone;
    Guid? balloonTarget;
    bool quitting;

    public MainViewModel Vm { get; } = new();

    public AppController(App app, EventWaitHandle showEvent, bool background)
    {
        this.app = app;
        ui = app.Dispatcher;
        settings = AppSettings.Load();

        history = HistoryStore.Load();
        foreach (var h in history) Vm.History.Add(new HistoryItem(h));

        converter = new Converter(settings);
        converter.QueueChanged += () => Post(RefreshQueue);
        converter.Progress += (pct, eta) => Post(() => SetProgress(pct, eta));
        converter.Completed += entry => Post(() => OnCompleted(entry));
        watcher = new FolderWatcher(converter.Enqueue);

        pauseItem = new Forms.ToolStripMenuItem("Pause", null, (_, _) => TogglePause());
        var menu = new Forms.ContextMenuStrip();
        var openItem = new Forms.ToolStripMenuItem("Open ClipSquatter", null, (_, _) => ShowMain(null));
        openItem.Font = new System.Drawing.Font(openItem.Font, System.Drawing.FontStyle.Bold);
        menu.Items.Add(openItem);
        menu.Items.Add("Open shareable videos", null, (_, _) => OpenOutput(null));
        menu.Items.Add("Settings…", null, (_, _) => ShowSettings(false));
        menu.Items.Add(pauseItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => Quit());

        tray = new Forms.NotifyIcon { Icon = idleIcon, Text = "ClipSquatter", ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowMain(null); };
        tray.BalloonTipClicked += (_, _) => ShowMain(balloonTarget);

        flashTimer.Tick += (_, _) => { flashTimer.Stop(); Vm.Flash = ""; };

        // Launching the app again (e.g. from the Start menu) shows the window here.
        ThreadPool.RegisterWaitForSingleObject(showEvent, (_, _) => Post(() => ShowMain(null)), null, Timeout.Infinite, false);

        Vm.Paused = settings.Paused;
        if (!settings.IsConfigured)
        {
            Post(() => ShowSettings(firstRun: true));
        }
        else
        {
            Apply();
            if (!background) Post(() => ShowMain(null));
        }
    }

    void Post(Action action) => ui.BeginInvoke(action);

    void Apply()
    {
        converter.Settings = settings;
        if (converter.CurrentFile == null) DeleteLeftoverTempFiles();
        watcher.Update(settings.WatchFolders, settings.OutputFolder);
        Startup.Set(settings.StartWithWindows);
        RefreshQueue();
    }

    /// <summary>Half-written files from a crash, forced quit or shutdown mid-conversion.</summary>
    void DeleteLeftoverTempFiles()
    {
        try
        {
            if (!Directory.Exists(settings.OutputFolder)) return;
            foreach (var f in Directory.EnumerateFiles(settings.OutputFolder, "*" + FolderWatcher.TempSuffix))
                try { File.Delete(f); } catch { }
        }
        catch { }
    }

    // ---- State shown in the window and tray ----

    void RefreshQueue()
    {
        var current = converter.CurrentFile;
        if (!PathUtil.SameFile(current, lastCurrent))
        {
            lastCurrent = current;
            Vm.Progress = 0;
            Vm.Indeterminate = true;
            Vm.ProgressText = "Starting…";
        }
        Vm.CurrentName = current == null ? null : Path.GetFileName(current);
        Vm.CurrentDetail = converter.CurrentPreset is { } p ? DescribePreset(p) : "Getting ready…";

        var waiting = converter.Waiting;
        bool same = waiting.Length == Vm.Queue.Count
                    && waiting.Select((w, i) => w.Path == Vm.Queue[i].Path && w.Ready == Vm.Queue[i].Ready).All(x => x);
        if (!same)
        {
            Vm.Queue.Clear();
            foreach (var (path, ready) in waiting) Vm.Queue.Add(new QueueItem(path, ready));
        }

        int n = settings.WatchFolders.Count;
        Vm.StatusText = settings.Paused
            ? "Paused"
            : $"Watching {n} folder{(n == 1 ? "" : "s")}";
        UpdateTray();
    }

    static string DescribePreset(SocialPreset p)
    {
        var quality = p.Name.Split(' ').Last(); // e.g. "720p60"
        return $"Fitting under {p.SizeMB} MB at {quality}";
    }

    void SetProgress(int pct, TimeSpan? eta)
    {
        if (converter.CurrentFile == null) return;
        Vm.Indeterminate = false;
        Vm.Progress = pct;
        Vm.ProgressText = eta is { } t && t > TimeSpan.Zero ? $"{pct}% · about {FormatEta(t)} left" : $"{pct}%";
        UpdateTray();
    }

    static string FormatEta(TimeSpan t) =>
        t.TotalSeconds < 60 ? $"{Math.Max(1, (int)t.TotalSeconds)} sec"
        : t.TotalMinutes < 60 ? $"{(int)Math.Ceiling(t.TotalMinutes)} min"
        : $"{(int)t.TotalHours} hr {t.Minutes} min";

    void UpdateTray()
    {
        string text;
        if (settings.Paused)
        {
            tray.Icon = pausedIcon;
            text = "ClipSquatter – paused";
        }
        else if (Vm.CurrentName is { } name)
        {
            tray.Icon = busyIcon;
            if (name.Length > 40) name = name[..37] + "…";
            text = Vm.Indeterminate ? $"Converting {name}" : $"Converting {name} – {(int)Vm.Progress}%";
            if (Vm.Queue.Count > 0) text += $" (+{Vm.Queue.Count} waiting)";
        }
        else
        {
            tray.Icon = idleIcon;
            text = "ClipSquatter – " + Vm.StatusText.ToLowerInvariant();
        }
        tray.Text = text.Length > 127 ? text[..126] : text;
        pauseItem.Text = settings.Paused ? "Resume" : "Pause";
    }

    void OnCompleted(HistoryEntry entry)
    {
        history.Insert(0, entry);
        if (history.Count > HistoryStore.MaxEntries) history.RemoveRange(HistoryStore.MaxEntries, history.Count - HistoryStore.MaxEntries);
        HistoryStore.Save(history);

        Vm.History.Insert(0, new HistoryItem(entry));
        while (Vm.History.Count > HistoryStore.MaxEntries) Vm.History.RemoveAt(Vm.History.Count - 1);

        if (entry.Failed)
        {
            Notify($"Couldn't convert {Path.GetFileName(entry.Source)}", entry.Error ?? "", Forms.ToolTipIcon.Warning, entry.Id);
            return;
        }

        batchDone++;
        if (converter.Count == 0)
        {
            if (batchDone == 1)
                Notify("Ready to share", Path.GetFileName(entry.Output!), Forms.ToolTipIcon.Info, entry.Id);
            else
                Notify("Ready to share", $"{batchDone} videos converted.", Forms.ToolTipIcon.Info, null);
            batchDone = 0;
        }
    }

    void Notify(string title, string text, Forms.ToolTipIcon icon, Guid? target)
    {
        balloonTarget = target;
        tray.ShowBalloonTip(5000, title, text, icon);
    }

    void FlashMessage(string text)
    {
        Vm.Flash = text;
        flashTimer.Stop();
        flashTimer.Start();
    }

    // ---- Actions (tray menu and window buttons) ----

    public void ShowMain(Guid? highlight)
    {
        if (quitting) return;
        window ??= new MainWindow(this);
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();

        if (highlight is { } id && Vm.History.FirstOrDefault(h => h.Entry.Id == id) is { } item)
        {
            Vm.Selected = item;
            window.ScrollToSelected();
        }
    }

    public void ShowSettings(bool firstRun)
    {
        if (settingsWindow != null) { settingsWindow.Activate(); return; }

        settingsWindow = new SettingsWindow(settings, firstRun);
        if (window is { IsVisible: true }) settingsWindow.Owner = window;
        bool? ok = settingsWindow.ShowDialog();
        var result = settingsWindow;
        settingsWindow = null;

        if (ok == true)
        {
            settings = result.Result;
            try { settings.Save(); } catch (Exception ex) { Log.Write("Couldn't save settings: " + ex.Message); }
            Apply();
            foreach (var file in result.FilesToConvert) converter.Enqueue(file);
            if (firstRun) ShowMain(null);
        }
        else if (firstRun)
        {
            Quit();
        }
    }

    public void TogglePause()
    {
        settings.Paused = !settings.Paused;
        Vm.Paused = settings.Paused;
        try { settings.Save(); } catch { }
        RefreshQueue();
    }

    public void CancelCurrent() => converter.CancelCurrent();

    public void RemoveFromQueue(QueueItem item) => converter.Remove(item.Path);

    public void Copy(HistoryItem item)
    {
        if (!OutputExists(item)) return;
        try
        {
            Clipboard.SetFileDropList(new StringCollection { item.Entry.Output! });
            FlashMessage("Copied. Paste it into Discord, an email or a chat.");
        }
        catch (Exception ex)
        {
            Log.Write("Clipboard error: " + ex.Message);
            FlashMessage("Couldn't copy right now. Try again.");
        }
    }

    public void ShowInFolder(HistoryItem item)
    {
        if (OutputExists(item)) OpenOutput(item.Entry.Output);
    }

    bool OutputExists(HistoryItem item)
    {
        if (item.Entry.Output is { } o && File.Exists(o)) return true;
        FlashMessage("That file isn't there anymore. It may have been moved or deleted.");
        return false;
    }

    public void Retry(HistoryItem item)
    {
        if (!File.Exists(item.Entry.Source))
        {
            FlashMessage("The original video isn't there anymore.");
            return;
        }
        history.Remove(item.Entry);
        HistoryStore.Save(history);
        Vm.History.Remove(item);
        converter.Enqueue(item.Entry.Source);
    }

    public void ClearHistory()
    {
        history.Clear();
        HistoryStore.Save(history);
        Vm.History.Clear();
    }

    public void OpenOutput(string? file)
    {
        try
        {
            if (file != null && File.Exists(file))
                Process.Start("explorer.exe", $"/select,\"{file}\"");
            else if (Directory.Exists(settings.OutputFolder))
                Process.Start(new ProcessStartInfo(settings.OutputFolder) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Write("Couldn't open folder: " + ex.Message); }
    }

    public void Quit()
    {
        quitting = true;
        tray.Visible = false;
        watcher.Dispose();
        converter.Shutdown();
        tray.Dispose();
        window?.CloseForReal();
        app.Shutdown();
    }
}
