using System.IO;
using System.Text.Json;

namespace NotificationHub;

/// <summary>Saves your notifications so they stay in the hub after Windows clears them.</summary>
public sealed class HistoryStore
{
    private const int MaxItems = 2000;
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotificationHub");
    private static readonly string FilePath = Path.Combine(Folder, "history.json");

    public sealed class Data
    {
        public List<HubNotification> Items { get; set; } = new();
        public HashSet<string> Removed { get; set; } = new();
        public string Source { get; set; } = "Auto";
    }

    public Data Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath)) ?? new Data();
        }
        catch { /* corrupt file: start fresh */ }
        return new Data();
    }

    public void Save(Data data)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            data.Items = data.Items.OrderByDescending(i => i.Time).Take(MaxItems).ToList();
            if (data.Removed.Count > 5000) data.Removed = data.Removed.TakeLast(2500).ToHashSet();
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(data));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch { }
    }
}
