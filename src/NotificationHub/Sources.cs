using System.IO;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace NotificationHub;

public interface INotificationSource
{
    string Name { get; }
    /// <summary>Returns null if the source works, or a reason it can't be used.</summary>
    Task<string?> StartAsync();
    Task<IReadOnlyList<HubNotification>> ReadAsync();
}

/// <summary>
/// Official Windows API for reading notifications. Needs the user to allow
/// "notification access" for apps. Some Windows setups only allow this for
/// installed (packaged) apps, so we fall back to <see cref="DatabaseSource"/>.
/// </summary>
public sealed class ListenerSource : INotificationSource
{
    private UserNotificationListener? _listener;
    public string Name => "Windows notification access";

    public async Task<string?> StartAsync()
    {
        try
        {
            _listener = UserNotificationListener.Current;
            var status = await _listener.RequestAccessAsync();
            if (status != UserNotificationListenerAccessStatus.Allowed)
                return $"access is {status}";
            // Make sure reading really works before we trust it.
            await _listener.GetNotificationsAsync(NotificationKinds.Toast);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public async Task<IReadOnlyList<HubNotification>> ReadAsync()
    {
        var result = new List<HubNotification>();
        if (_listener == null) return result;

        var items = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
        foreach (var n in items)
        {
            try
            {
                string windowsApp = "";
                try { windowsApp = n.AppInfo?.DisplayInfo?.DisplayName ?? ""; } catch { }

                var binding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                var lines = binding?.GetTextElements().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList()
                            ?? new List<string>();

                string appId = "";
                try { appId = n.AppInfo?.AppUserModelId ?? ""; } catch { }
                string raw = string.Join("\n", lines.Prepend(windowsApp).Prepend(appId));

                result.Add(Builder.Make($"L{n.Id}|{n.CreationTime.UtcTicks}", windowsApp, lines, raw, n.CreationTime));
            }
            catch
            {
                // Skip a notification we can't read rather than failing the whole batch.
            }
        }
        return result;
    }
}

/// <summary>
/// Reads Windows' own notification database (the one behind the Notification
/// Center). Works without special permissions for any app on your account.
/// </summary>
public sealed class DatabaseSource : INotificationSource
{
    private static readonly string DbPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Microsoft", "Windows", "Notifications", "wpndatabase.db");

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "NotificationHub");
    private readonly Dictionary<string, string> _appNames = new(StringComparer.OrdinalIgnoreCase);

    public string Name => "Windows notification database";

    public async Task<string?> StartAsync()
    {
        if (!File.Exists(DbPath)) return "notification database not found";
        try
        {
            await ReadAsync();
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public Task<IReadOnlyList<HubNotification>> ReadAsync() => Task.Run(ReadCore);

    private IReadOnlyList<HubNotification> ReadCore()
    {
        // Windows keeps this file open, so read from a fresh copy.
        Directory.CreateDirectory(_tempDir);
        string copy = Path.Combine(_tempDir, "wpn-copy.db");
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            string src = DbPath + suffix, dst = copy + suffix;
            if (File.Exists(src)) CopyShared(src, dst);
            else if (File.Exists(dst)) File.Delete(dst);
        }

        var result = new List<HubNotification>();
        var cs = new SqliteConnectionStringBuilder { DataSource = copy, Pooling = false }.ToString();
        using (var conn = new SqliteConnection(cs))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT n.Id, n.Payload, n.ArrivalTime, h.PrimaryId
                FROM Notification n
                LEFT JOIN NotificationHandler h ON h.RecordId = n.HandlerId
                WHERE n.Type = 'toast'
                ORDER BY n.ArrivalTime DESC
                LIMIT 500";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                try
                {
                    long id = r.GetInt64(0);
                    string payload = r.IsDBNull(1) ? "" : ReadPayload(r, 1);
                    long arrival = r.IsDBNull(2) ? 0 : r.GetInt64(2);
                    string appId = r.IsDBNull(3) ? "" : r.GetString(3);

                    var time = arrival > 0
                        ? new DateTimeOffset(DateTime.FromFileTimeUtc(arrival))
                        : DateTimeOffset.Now;

                    var lines = ExtractTexts(payload);
                    string windowsApp = FriendlyAppName(appId);
                    string raw = appId + "\n" + payload;
                    result.Add(Builder.Make($"D{id}|{arrival}", windowsApp, lines, raw, time));
                }
                catch { }
            }
        }
        SqliteConnection.ClearAllPools();
        return result;
    }

    private static string ReadPayload(SqliteDataReader r, int col)
    {
        var value = r.GetValue(col);
        return value is byte[] bytes ? Encoding.UTF8.GetString(bytes).TrimEnd('\0') : value?.ToString() ?? "";
    }

    private static void CopyShared(string src, string dst)
    {
        using var input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var output = new FileStream(dst, FileMode.Create, FileAccess.Write, FileShare.None);
        input.CopyTo(output);
    }

    private static List<string> ExtractTexts(string xml)
    {
        try
        {
            var doc = XDocument.Parse(xml);
            var binding = doc.Descendants("binding")
                .FirstOrDefault(b => (string?)b.Attribute("template") == "ToastGeneric")
                ?? doc.Descendants("binding").FirstOrDefault();
            var texts = (binding ?? doc.Root!).Descendants("text")
                .Where(t => (string?)t.Attribute("placement") != "attribution")
                .Select(t => t.Value.Trim())
                .Where(t => t.Length > 0)
                .ToList();
            return texts;
        }
        catch
        {
            return new List<string>();
        }
    }

    /// <summary>Turns an app id like "Microsoft.YourPhone_8wekyb3d8bbwe!App" into "Phone Link".</summary>
    private string FriendlyAppName(string appId)
    {
        if (_appNames.TryGetValue(appId, out var cached)) return cached;
        string name = appId;
        string lower = appId.ToLowerInvariant();
        if (lower.Contains("yourphone") || lower.Contains("phonelink")) name = "Phone Link";
        else if (lower.Contains("discord")) name = "Discord";
        else if (lower.Contains("outlook")) name = "Outlook";
        else if (lower.Contains("windowscommunicationsapps")) name = "Mail";
        else if (lower.Contains("teams")) name = "Microsoft Teams";
        else if (lower.Contains("chrome")) name = "Google Chrome";
        else if (lower.Contains("msedge") || lower.Contains("microsoftedge")) name = "Microsoft Edge";
        else if (lower.Contains("firefox")) name = "Firefox";
        else if (lower.Contains("whatsapp")) name = "WhatsApp";
        else if (lower.Contains("slack")) name = "Slack";
        else if (lower.Contains("spotify")) name = "Spotify";
        else
        {
            // "Publisher.AppName_hash!App" -> "AppName"; "C:\...\app.exe" -> "app"
            string s = appId;
            int bang = s.IndexOf('!'); if (bang > 0) s = s[..bang];
            int us = s.IndexOf('_'); if (us > 0) s = s[..us];
            if (s.Contains('\\')) s = Path.GetFileNameWithoutExtension(s);
            int dot = s.LastIndexOf('.'); if (dot >= 0 && dot < s.Length - 1) s = s[(dot + 1)..];
            name = string.IsNullOrWhiteSpace(s) ? "Other" : s;
        }
        _appNames[appId] = name;
        return name;
    }
}

internal static class Builder
{
    public static HubNotification Make(string key, string windowsApp, List<string> lines, string raw, DateTimeOffset time)
    {
        string app = AppCatalog.Identify(windowsApp, lines, raw);

        // If Phone Link put the app name on its own line, don't repeat it as the title.
        var content = lines.Where(l => !l.Equals(app, StringComparison.OrdinalIgnoreCase)).ToList();
        if (content.Count == 0) content = lines;

        return new HubNotification
        {
            Key = key,
            WindowsApp = string.IsNullOrWhiteSpace(windowsApp) ? "Windows" : windowsApp,
            App = app,
            Title = content.FirstOrDefault() ?? "(no text)",
            Body = string.Join("\n", content.Skip(1)),
            Time = time,
            Raw = raw.Length > 4000 ? raw[..4000] : raw,
        };
    }
}
