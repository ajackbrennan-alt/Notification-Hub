using System.IO;
using System.Threading;
using System.Windows;

namespace NotificationHub;

public partial class App : Application
{
    private const string MutexName = "NotificationHub.SingleInstance";
    private const string ShowEventName = "NotificationHub.ShowWindow";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private TrayIcon? _tray;
    private MainWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Notification Hub", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };
        base.OnStartup(e);
        SessionEnding += (_, _) => Quit(); // let Windows shut down / sign out

        var args = e.Args.Select(a => a.ToLowerInvariant()).ToArray();

        if (args.Contains("--uninstall"))
        {
            CloseOtherCopies();
            Installer.Uninstall();
            Shutdown();
            return;
        }

        // Run from the download (not the installed copy)? Offer to install or update.
        if (!Installer.IsRunningInstalled && !args.Contains("--portable"))
        {
            var answer = MessageBox.Show(
                Installer.IsInstalled
                    ? "Update the installed Notification Hub to this version?"
                    : "Install Notification Hub on this PC?\n\nThis adds it to your Start menu and desktop, starts it with Windows, " +
                      "and lets you uninstall it from Settings > Apps.\n\nChoose No to just run it once without installing.",
                "Notification Hub", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes)
            {
                CloseOtherCopies();
                if (Installer.Install(out string? error))
                {
                    Installer.LaunchInstalled();
                    Shutdown();
                    return;
                }
                MessageBox.Show("Install didn't work: " + error + "\n\nRunning without installing instead.",
                    "Notification Hub", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // Only one copy at a time: a second launch just brings the first one forward.
        _mutex = new Mutex(true, MutexName, out bool firstInstance);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        if (!firstInstance)
        {
            _showEvent.Set();
            Shutdown();
            return;
        }
        var listener = new Thread(() =>
        {
            while (_showEvent.WaitOne())
                Dispatcher.BeginInvoke(ShowMainWindow);
        }) { IsBackground = true };
        listener.Start();

        _window = new MainWindow();
        _tray = new TrayIcon(ShowMainWindow, Quit);
        _window.HiddenToTray += () => _tray.ShowHiddenTip();

        if (args.Contains("--background")) _window.StartHidden();
        else _window.Show();
    }

    private void ShowMainWindow()
    {
        if (_window == null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void Quit()
    {
        _window?.SaveAndQuit();
        _tray?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Stops other running copies so their files can be replaced or removed.</summary>
    private static void CloseOtherCopies()
    {
        int me = Environment.ProcessId;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("NotificationHub"))
        {
            try
            {
                if (p.Id == me) continue;
                p.Kill();
                p.WaitForExit(3000);
            }
            catch { }
        }
    }
}
