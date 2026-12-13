using System.Windows.Media;

namespace NotificationHub;

/// <summary>
/// Works out which real app a notification came from. Phone Link shows every
/// iPhone notification as "Phone Link", so we look for clues in the text.
/// </summary>
public static class AppCatalog
{
    private sealed record KnownApp(string Name, string Color, string[] ExactNames, string[] Clues);

    // ExactNames: matched against the Windows app name or a whole line of text.
    // Clues: matched anywhere in the raw notification (bundle ids, icon paths...).
    private static readonly KnownApp[] Known =
    {
        new("iMessage",  "#34C759", new[] { "Messages", "iMessage", "Text Message", "SMS" },
                                    new[] { "com.apple.mobilesms", "imessage" }),
        new("Snapchat",  "#FFFC00", new[] { "Snapchat" }, new[] { "snapchat", "picaboo" }),
        new("Discord",   "#5865F2", new[] { "Discord" }, new[] { "discord" }),
        new("Email",     "#4AA3F0", new[] { "Mail", "Gmail", "Outlook", "Outlook (new)", "Yahoo Mail", "Spark" },
                                    new[] { "com.apple.mobilemail", "com.google.gmail", "microsoft.outlook", "outlook", "gmail" }),
        new("Instagram", "#E1306C", new[] { "Instagram" }, new[] { "instagram", "burbn" }),
        new("WhatsApp",  "#25D366", new[] { "WhatsApp" }, new[] { "whatsapp" }),
        new("Messenger", "#0084FF", new[] { "Messenger" }, new[] { "com.facebook.messenger" }),
        new("Phone",     "#30D158", new[] { "Phone", "Missed call" }, new[] { "com.apple.mobilephone", "missed call" }),
        new("TikTok",    "#FE2C55", new[] { "TikTok" }, new[] { "tiktok", "musically" }),
        new("Teams",     "#6264A7", new[] { "Microsoft Teams", "Teams" }, new[] { "msteams" }),
        new("Slack",     "#E01E5A", new[] { "Slack" }, new[] { "slack" }),
    };

    private static readonly string[] PhoneLinkNames = { "Phone Link", "Your Phone", "Link to Windows", "Phone Link (Preview)" };

    public static bool IsPhoneLink(string windowsApp) =>
        PhoneLinkNames.Any(n => windowsApp.Contains(n, StringComparison.OrdinalIgnoreCase));

    /// <summary>Returns the friendly app name for a notification.</summary>
    public static string Identify(string windowsApp, IEnumerable<string> lines, string raw)
    {
        // 1. The Windows app itself is a known app (e.g. Discord desktop, Outlook).
        foreach (var app in Known)
            if (app.ExactNames.Any(n => windowsApp.Equals(n, StringComparison.OrdinalIgnoreCase))
                || app.Clues.Any(c => windowsApp.Contains(c, StringComparison.OrdinalIgnoreCase)))
                return app.Name;

        bool viaPhone = IsPhoneLink(windowsApp);
        if (!viaPhone)
            return string.IsNullOrWhiteSpace(windowsApp) ? "Other" : windowsApp;

        // 2. A whole line of the notification is an app name (Phone Link often shows it).
        var lineList = lines.Select(l => l.Trim()).ToList();
        foreach (var app in Known)
            if (lineList.Any(l => app.ExactNames.Any(n => l.Equals(n, StringComparison.OrdinalIgnoreCase))))
                return app.Name;

        // 3. Clues in the raw data (bundle ids, icon file names, attribution text).
        foreach (var app in Known)
            if (app.Clues.Any(c => raw.Contains(c, StringComparison.OrdinalIgnoreCase)))
                return app.Name;

        return "iPhone (other)";
    }

    private static readonly Dictionary<string, Brush> BrushCache = new();

    public static Brush BrushFor(string appName)
    {
        if (BrushCache.TryGetValue(appName, out var cached)) return cached;
        var known = Known.FirstOrDefault(k => k.Name == appName);
        string hex = known?.Color ?? PaletteFor(appName);
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        BrushCache[appName] = brush;
        return brush;
    }

    /// <summary>Icon (Segoe Fluent / MDL2 glyph) drawn on the app's colored tile.</summary>
    public static string GlyphFor(string appName) => appName switch
    {
        "iMessage" or "WhatsApp" or "Messenger" or "Teams" or "Slack" => "\uE8BD", // chat bubble
        "Snapchat" => "\uE722",   // camera
        "Discord" => "\uE7FC",    // game controller
        "Email" => "\uE715",      // mail
        "Phone" => "\uE717",      // phone
        "Instagram" or "TikTok" => "\uE714", // video
        _ => "\uEA8F",            // bell
    };

    public static Brush GlyphBrushFor(string appName) =>
        appName == "Snapchat" ? Brushes.Black : Brushes.White;

    private static string PaletteFor(string name)
    {
        string[] palette = { "#FF9F0A", "#BF5AF2", "#64D2FF", "#FF6961", "#AC8E68", "#63E6BE", "#A0A0B0" };
        int h = 0;
        foreach (var ch in name) h = (h * 31 + ch) & 0x7fffffff;
        return palette[h % palette.Length];
    }
}
