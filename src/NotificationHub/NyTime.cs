namespace NotificationHub;

/// <summary>Everything in the hub is shown in New York time.</summary>
public static class NyTime
{
    private static readonly TimeZoneInfo Zone = Find();

    private static TimeZoneInfo Find()
    {
        foreach (var id in new[] { "Eastern Standard Time", "America/New_York" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
        }
        return TimeZoneInfo.Local;
    }

    public static DateTime Now => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone).DateTime;
    public static DateTime From(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, Zone).DateTime;
}
