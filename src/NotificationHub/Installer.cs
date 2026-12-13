using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace NotificationHub;

/// <summary>
/// Installs the app for the current user (no admin needed): copies it to
/// %LOCALAPPDATA%\Programs, adds Start menu + desktop shortcuts, starts it with
/// Windows, and registers it in Settings > Apps so it can be uninstalled.
/// </summary>
public static class Installer
{
    private const string AppName = "Notification Hub";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\NotificationHub";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "NotificationHub";

    public static readonly string InstallDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "NotificationHub");
    public static readonly string InstalledExe = Path.Combine(InstallDir, "NotificationHub.exe");

    private static string StartMenuShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");
    private static string DesktopShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");

    private static string CurrentExe => Environment.ProcessPath ?? "";

    public static bool IsInstalled => File.Exists(InstalledExe);

    public static bool IsRunningInstalled =>
        string.Equals(Path.GetFullPath(CurrentExe), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);

    public static bool StartsWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) != null;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(RunValue, $"\"{InstalledExe}\" --background");
            else key.DeleteValue(RunValue, false);
        }
    }

    public static bool Install(out string? error)
    {
        error = null;
        try
        {
            Directory.CreateDirectory(InstallDir);
            // The old copy may take a moment to release the file after closing.
            for (int attempt = 0; ; attempt++)
            {
                try { File.Copy(CurrentExe, InstalledExe, overwrite: true); break; }
                catch (IOException) when (attempt < 10) { Thread.Sleep(500); }
            }

            CreateShortcut(StartMenuShortcut);
            CreateShortcut(DesktopShortcut);
            StartsWithWindows = true;

            string version = typeof(Installer).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
            using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
            key.SetValue("DisplayName", AppName);
            key.SetValue("DisplayVersion", version);
            key.SetValue("Publisher", "Jack Brennan");
            key.SetValue("DisplayIcon", InstalledExe);
            key.SetValue("InstallLocation", InstallDir);
            key.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("EstimatedSize", (int)(new FileInfo(InstalledExe).Length / 1024), RegistryValueKind.DWord);
            key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static void LaunchInstalled() =>
        Process.Start(new ProcessStartInfo(InstalledExe) { UseShellExecute = true, WorkingDirectory = InstallDir });

    public static void Uninstall()
    {
        if (MessageBox.Show("Uninstall Notification Hub?", AppName, MessageBoxButton.YesNo, MessageBoxImage.Question)
            != MessageBoxResult.Yes) return;

        bool deleteHistory = MessageBox.Show("Also delete your saved notification history?", AppName,
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

        try { StartsWithWindows = false; } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
        foreach (var lnk in new[] { StartMenuShortcut, DesktopShortcut })
            try { if (File.Exists(lnk)) File.Delete(lnk); } catch { }

        var folders = new List<string> { InstallDir };
        if (deleteHistory) folders.Add(HistoryStore.Folder);

        // This exe can't delete itself while running, so let cmd do it after we exit.
        string rm = string.Join(" & ", folders.Select(f => $"rmdir /s /q \"{f}\""));
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c timeout /t 2 /nobreak > nul & {rm}")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        });

        MessageBox.Show("Notification Hub was uninstalled.", AppName, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static void CreateShortcut(string path)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is unavailable");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(path);
        shortcut.TargetPath = InstalledExe;
        shortcut.WorkingDirectory = InstallDir;
        shortcut.IconLocation = InstalledExe + ",0";
        shortcut.Description = "All your notifications in one place";
        shortcut.Save();
    }
}
