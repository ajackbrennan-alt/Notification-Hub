using System.Windows.Media;

namespace NotificationHub;

/// <summary>One notification as shown in the hub.</summary>
public sealed class HubNotification
{
    /// <summary>Stable key used to avoid showing the same notification twice.</summary>
    public string Key { get; set; } = "";

    /// <summary>The app that showed it on Windows, e.g. "Phone Link" or "Outlook".</summary>
    public string WindowsApp { get; set; } = "";

    /// <summary>Friendly app it came from, e.g. "Snapchat" or "iMessage".</summary>
    public string App { get; set; } = "";

    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset Time { get; set; }

    /// <summary>Raw text we had to work with, kept to improve app detection.</summary>
    public string Raw { get; set; } = "";

    // ---- Display helpers (not saved) ----
    [System.Text.Json.Serialization.JsonIgnore]
    public string TimeText
    {
        get
        {
            var t = NyTime.From(Time);
            var today = NyTime.Now.Date;
            if (t.Date == today) return t.ToString("h:mm tt");
            if (t.Date == today.AddDays(-1)) return "Yesterday";
            return t.ToString("MMM d");
        }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsToday => NyTime.From(Time).Date == NyTime.Now.Date;

    [System.Text.Json.Serialization.JsonIgnore]
    public string Glyph => AppCatalog.GlyphFor(App);

    [System.Text.Json.Serialization.JsonIgnore]
    public Brush GlyphBrush => AppCatalog.GlyphBrushFor(App);

    [System.Text.Json.Serialization.JsonIgnore]
    public string Line1 => Title;

    [System.Text.Json.Serialization.JsonIgnore]
    public string Line2 => Body;

    [System.Text.Json.Serialization.JsonIgnore]
    public Brush AppBrush => AppCatalog.BrushFor(App);

    [System.Text.Json.Serialization.JsonIgnore]
    public string AppInitial => string.IsNullOrEmpty(App) ? "?" : App.Substring(0, 1).ToUpperInvariant();

    [System.Text.Json.Serialization.JsonIgnore]
    public string Via => string.Equals(WindowsApp, App, StringComparison.OrdinalIgnoreCase) ? "" : $"via {WindowsApp}";

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasBody => !string.IsNullOrWhiteSpace(Body);
}
