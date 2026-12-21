using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace ClipSquatter;

public partial class SettingsWindow : Window
{
    sealed class FolderRow : ObservableObject
    {
        public required string Folder { get; init; }
        bool includeSubfolders = true;
        public bool IncludeSubfolders { get => includeSubfolders; set => Set(ref includeSubfolders, value); }
    }

    sealed record Choice(string Value, string Text);

    readonly ObservableCollection<FolderRow> folders = new();

    internal AppSettings Result { get; }
    /// <summary>Videos already in newly added folders that the user agreed to convert.</summary>
    internal List<string> FilesToConvert { get; } = new();

    internal SettingsWindow(AppSettings current, bool firstRun)
    {
        InitializeComponent();
        Result = current.Clone();

        if (firstRun)
        {
            Welcome.Visibility = Visibility.Visible;
            SaveButton.Content = "Done";
            Title = "Set up ClipSquatter";
        }

        foreach (var wf in Result.WatchFolders)
            folders.Add(new FolderRow { Folder = wf.Folder, IncludeSubfolders = wf.IncludeSubfolders });
        FolderList.ItemsSource = folders;
        folders.CollectionChanged += (_, _) => UpdateEmptyState();
        UpdateEmptyState();

        OutputBox.Text = Result.OutputFolder.Length > 0
            ? Result.OutputFolder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Shareable");
        StartupBox.IsChecked = Result.StartWithWindows;

        var choices = new List<Choice>
        {
            new(Presets.Auto25, "Auto – under 25 MB – recommended"),
            new(Presets.Auto10, "Auto – under 10 MB (Discord without Nitro)"),
        };
        choices.AddRange(Presets.All.Select(p => new Choice(p.Name, p.Name)));
        PresetBox.ItemsSource = choices;
        PresetBox.SelectedValue = choices.Any(c => c.Value == Result.Preset) ? Result.Preset : Presets.Auto25;

        GpuBox.IsChecked = Result.UseGpu;
        var version = typeof(SettingsWindow).Assembly.GetName().Version;
        VersionText.Text = $"ClipSquatter {version?.ToString(3)} · converts with HandBrake (GPL)";
    }

    void UpdateEmptyState() =>
        NoFolders.Visibility = folders.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose a folder to watch for new videos" };
        if (dlg.ShowDialog(this) != true) return;
        var path = dlg.FolderName;
        if (folders.Any(f => PathUtil.SameFolder(f.Folder, path))) return;
        folders.Add(new FolderRow { Folder = path });

        Mouse.OverrideCursor = Cursors.Wait;
        var existing = FolderWatcher.FindExisting(path, OutputBox.Text);
        Mouse.OverrideCursor = null;
        if (existing.Count == 0) return;

        var answer = MessageBox.Show(this,
            existing.Count == 1
                ? "This folder already has 1 video. Convert it too?"
                : $"This folder already has {existing.Count} videos. Convert them too?",
            "ClipSquatter", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Yes) FilesToConvert.AddRange(existing);
    }

    void RemoveFolder_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not FolderRow row) return;
        folders.Remove(row);
        FilesToConvert.RemoveAll(f => PathUtil.IsInside(f, row.Folder));
    }

    void ChangeOutput_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose where shareable videos are saved" };
        if (Directory.Exists(OutputBox.Text)) dlg.InitialDirectory = OutputBox.Text;
        if (dlg.ShowDialog(this) == true) OutputBox.Text = dlg.FolderName;
    }

    void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(Log.FilePath))
            Process.Start(new ProcessStartInfo(Log.FilePath) { UseShellExecute = true });
        else
            MessageBox.Show(this, "Nothing has been logged yet.", "ClipSquatter");
    }

    void Save_Click(object sender, RoutedEventArgs e)
    {
        if (folders.Count == 0)
        {
            MessageBox.Show(this, "Add at least one folder to watch.", "ClipSquatter", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try { Directory.CreateDirectory(OutputBox.Text); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Can't use that output folder:\n" + ex.Message, "ClipSquatter", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var watchFolders = folders.Select(f => new WatchFolder { Folder = f.Folder, IncludeSubfolders = f.IncludeSubfolders }).ToList();
        Result.WatchFolders = watchFolders;
        Result.OutputFolder = OutputBox.Text;
        Result.StartWithWindows = StartupBox.IsChecked == true;
        Result.Preset = PresetBox.SelectedValue as string ?? Presets.Auto25;
        Result.UseGpu = GpuBox.IsChecked == true;

        // Drop existing videos that are no longer in scope (e.g. "Subfolders" was unticked after adding).
        FilesToConvert.RemoveAll(f => PathUtil.IsInside(f, Result.OutputFolder) || !watchFolders.Any(w => w.Covers(f)));

        DialogResult = true;
    }
}
