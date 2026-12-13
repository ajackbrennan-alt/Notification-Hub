using Forms = System.Windows.Forms;

namespace NotificationHub;

/// <summary>The little bell by the clock that keeps the hub running in the background.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private bool _tipShown;

    public TrayIcon(Action open, Action quit)
    {
        var startWithWindows = new Forms.ToolStripMenuItem("Start with Windows")
        {
            Checked = Installer.StartsWithWindows,
            CheckOnClick = true,
            Enabled = Installer.IsRunningInstalled,
            ToolTipText = Installer.IsRunningInstalled ? null : "Install the app to use this",
        };
        startWithWindows.CheckedChanged += (_, _) => Installer.StartsWithWindows = startWithWindows.Checked;

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Notification Hub", null, (_, _) => open());
        menu.Items.Add(startWithWindows);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => quit());

        _icon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "Notification Hub",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
    }

    public void ShowHiddenTip()
    {
        if (_tipShown) return;
        _tipShown = true;
        _icon.ShowBalloonTip(4000, "Still running",
            "Notification Hub keeps collecting notifications here. Right-click the bell to quit.", Forms.ToolTipIcon.None);
    }

    private static System.Drawing.Icon LoadIcon()
    {
        try
        {
            var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/AppIcon.ico"))?.Stream;
            if (stream != null) return new System.Drawing.Icon(stream);
        }
        catch { }
        return System.Drawing.SystemIcons.Application;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
