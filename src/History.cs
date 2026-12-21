using System.Text.Json;

namespace ClipSquatter;

sealed class HistoryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Source { get; set; } = "";
    public string? Output { get; set; }
    public string? Preset { get; set; }
    public DateTime FinishedAt { get; set; }
    public long SourceBytes { get; set; }
    public long OutputBytes { get; set; }
    public bool Failed { get; set; }
    public string? Error { get; set; }
}

/// <summary>The "Converted" list, newest first, kept in history.json.</summary>
static class HistoryStore
{
    public const int MaxEntries = 200;
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    static string FilePath => Path.Combine(AppSettings.DataDir, "history.json");

    public static List<HistoryEntry> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(FilePath), Json) ?? new();
        }
        catch (Exception ex) { Log.Write("Couldn't read history: " + ex.Message); }
        return new();
    }

    public static void Save(IEnumerable<HistoryEntry> entries)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.DataDir);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(entries.Take(MaxEntries).ToList(), Json));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex) { Log.Write("Couldn't save history: " + ex.Message); }
    }
}
