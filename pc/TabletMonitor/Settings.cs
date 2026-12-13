using System.Text.Json;

namespace TabletMonitor;

/// <summary>
/// %APPDATA%\TabletMonitor\settings.json. Empty Width and Height = tablet resolution;
/// empty X and Y = to the right of the other monitors.
/// </summary>
public record Settings
{
    public int? X { get; init; }
    public int? Y { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public int Fps { get; init; } = 60;
    public int BitrateMbit { get; init; } = 20;

    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static Settings Load(string path) => Read(path) ?? new();

    /// <summary>Defaults if the file is missing, null if it exists but cannot be read.</summary>
    static Settings? Read(string path)
    {
        if (!File.Exists(path)) return new();
        try
        {
            if (JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) is not { } s) return null;
            bool size = s.Width is >= 640 and <= 7680 && s.Height is >= 480 and <= 4320;
            return s with
            {
                Fps = Math.Clamp(s.Fps, 1, 60),
                BitrateMbit = Math.Clamp(s.BitrateMbit, 1, 200),
                Width = size ? s.Width : null,
                Height = size ? s.Height : null,
            };
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null;
        }
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Options));

    /// <summary>A file mistyped by hand is left alone: the rest would be lost.</summary>
    public static void SavePosition(string path, int x, int y)
    {
        if (Read(path) is { } s && (s.X, s.Y) != (x, y)) (s with { X = x, Y = y }).Save(path);
    }
}
