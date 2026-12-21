using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClipSquatter;

sealed class AppSettings
{
    public List<WatchFolder> WatchFolders { get; set; } = new();
    public string OutputFolder { get; set; } = "";
    public bool StartWithWindows { get; set; } = true;
    public string Preset { get; set; } = Presets.Auto25;
    public bool UseGpu { get; set; }
    public bool Paused { get; set; }

    [JsonIgnore]
    public bool IsConfigured => WatchFolders.Count > 0 && !string.IsNullOrWhiteSpace(OutputFolder);

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>%APPDATA%\ClipSquatter, overridable with CLIPSQUATTER_DATA for testing.</summary>
    public static string DataDir =>
        Environment.GetEnvironmentVariable("CLIPSQUATTER_DATA") is { Length: > 0 } d
            ? d
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipSquatter");

    static string FilePath => Path.Combine(DataDir, "settings.json");

    /// <summary>One-time copy of settings and history from the app's old name, VideoWatcher.</summary>
    public static void MigrateFromOldName()
    {
        try
        {
            if (Environment.GetEnvironmentVariable("CLIPSQUATTER_DATA") is { Length: > 0 }) return;
            var old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VideoWatcher");
            if (Directory.Exists(DataDir) || !Directory.Exists(old)) return;

            Directory.CreateDirectory(DataDir);
            foreach (var name in new[] { "settings.json", "history.json" })
                if (File.Exists(Path.Combine(old, name)))
                    File.Copy(Path.Combine(old, name), Path.Combine(DataDir, name));
            Log.Write("Copied settings from VideoWatcher");
        }
        catch (Exception ex) { Log.Write("Couldn't copy old settings: " + ex.Message); }
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new();
        }
        catch (Exception ex) { Log.Write("Couldn't read settings: " + ex.Message); }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(DataDir);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, FilePath, overwrite: true);
    }

    public AppSettings Clone() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, Json), Json)!;
}

[JsonConverter(typeof(WatchFolderJsonConverter))]
sealed class WatchFolder
{
    public string Folder { get; set; } = "";
    public bool IncludeSubfolders { get; set; } = true;

    /// <summary>Whether a file in this folder (or below it) is in scope for this watch folder.</summary>
    public bool Covers(string file) =>
        IncludeSubfolders
            ? PathUtil.IsInside(file, Folder)
            : PathUtil.SameFolder(System.IO.Path.GetDirectoryName(file) ?? "", Folder);
}

/// <summary>Reads both the current object form and the older plain-string form (subfolders on).</summary>
sealed class WatchFolderJsonConverter : JsonConverter<WatchFolder>
{
    public override WatchFolder Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
            return new WatchFolder { Folder = reader.GetString() ?? "" };

        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;
        return new WatchFolder
        {
            Folder = root.TryGetProperty("Folder", out var f) ? f.GetString() ?? "" : "",
            IncludeSubfolders = !root.TryGetProperty("IncludeSubfolders", out var s) || s.GetBoolean(),
        };
    }

    public override void Write(Utf8JsonWriter writer, WatchFolder value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("Folder", value.Folder);
        writer.WriteBoolean("IncludeSubfolders", value.IncludeSubfolders);
        writer.WriteEndObject();
    }
}
