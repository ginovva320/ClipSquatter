using System.Windows;
using System.Windows.Threading;

namespace ClipSquatter;

public partial class App : Application
{
    internal EventWaitHandle? ShowEvent { get; init; }
    internal bool StartInBackground { get; init; }
    AppController? controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        AppSettings.MigrateFromOldName();
        controller = new AppController(this, ShowEvent!, StartInBackground);
    }

    static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Write("Unexpected error: " + e.Exception);
        e.Handled = true; // keep running in the tray rather than vanish
    }
}
