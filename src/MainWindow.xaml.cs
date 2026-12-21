using System.ComponentModel;
using System.Windows;

namespace ClipSquatter;

public partial class MainWindow : Window
{
    readonly AppController app;
    bool closeForReal;

    internal MainWindow(AppController app)
    {
        this.app = app;
        InitializeComponent();
        DataContext = app.Vm;
    }

    /// <summary>Closing the window just hides it; the app keeps running in the tray.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!closeForReal)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    public void CloseForReal()
    {
        closeForReal = true;
        Close();
    }

    public void ScrollToSelected()
    {
        if (app.Vm.Selected is { } item) HistoryList.ScrollIntoView(item);
    }

    static T? Item<T>(object sender) where T : class => (sender as FrameworkElement)?.DataContext as T;

    void Pause_Click(object sender, RoutedEventArgs e) => app.TogglePause();
    void OpenFolder_Click(object sender, RoutedEventArgs e) => app.OpenOutput(null);
    void Settings_Click(object sender, RoutedEventArgs e) => app.ShowSettings(false);
    void Cancel_Click(object sender, RoutedEventArgs e) => app.CancelCurrent();
    void ClearHistory_Click(object sender, RoutedEventArgs e) => app.ClearHistory();

    void RemoveQueued_Click(object sender, RoutedEventArgs e)
    {
        if (Item<QueueItem>(sender) is { } item) app.RemoveFromQueue(item);
    }

    void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (Item<HistoryItem>(sender) is { } item) app.Copy(item);
    }

    void ShowInFolder_Click(object sender, RoutedEventArgs e)
    {
        if (Item<HistoryItem>(sender) is { } item) app.ShowInFolder(item);
    }

    void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (Item<HistoryItem>(sender) is { } item) app.Retry(item);
    }
}
