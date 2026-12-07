using System.Text.Json;

namespace HotMap.Core;

public sealed class Remap
{
    public string Name { get; set; } = "";
    /// <summary>The single key or mouse button the player presses. Never carries modifiers.</summary>
    public Chord From { get; set; }
    /// <summary>What the game receives. May carry modifiers, such as Ctrl + 1.</summary>
    public Chord To { get; set; }
    public bool Enabled { get; set; } = true;
}

public sealed class HotMapConfig
{
    public const int MaxRemaps = 64;
    public const int MaxNameLength = 40;

    public List<Remap> Remaps { get; set; } = new();
    public Chord OpenKey { get; set; }
    public Chord PauseKey { get; set; }
    public bool PauseInChat { get; set; } = true;
    public Chord ChatKey { get; set; }
    public bool StartWithWindows { get; set; }

    public static HotMapConfig Default() => new()
    {
        Remaps =
        {
            new Remap { Name = "Pick Up and Interact", From = new Chord('F'), To = new Chord(Keys.LeftClick) },
            new Remap { Name = "Dodge Roll", From = new Chord(Keys.Shift), To = new Chord(120) }, // F9
        },
        OpenKey = new Chord('M', ctrl: true, alt: true),
        PauseKey = new Chord(Keys.Pause),
        PauseInChat = true,
        ChatKey = new Chord(Keys.Enter),
        StartWithWindows = false,
    };

    /// <summary>
    /// Brings a config from disk or from the window into a shape the engine can trust:
    /// bounded sizes, valid codes, no modifiers on "you press", and working control keys.
    /// </summary>
    public HotMapConfig Sanitized()
    {
        var d = Default();
        var clean = new HotMapConfig
        {
            OpenKey = ValidChord(OpenKey) ? OpenKey : d.OpenKey,
            PauseKey = ValidChord(PauseKey) ? PauseKey : d.PauseKey,
            PauseInChat = PauseInChat,
            ChatKey = ValidChord(ChatKey) ? ChatKey.WithoutModifiers() : d.ChatKey,
            StartWithWindows = StartWithWindows,
        };
        foreach (var r in (Remaps ?? new()).Where(r => r is not null).Take(MaxRemaps))
        {
            var name = (r.Name ?? "").Trim();
            if (name.Length > MaxNameLength) name = name[..MaxNameLength];
            clean.Remaps.Add(new Remap
            {
                Name = name,
                From = ValidCode(r.From.Code) ? new Chord(Keys.Normalize(r.From.Code)) : default,
                To = ValidChord(r.To) ? r.To with { Code = Keys.Normalize(r.To.Code) } : default,
                Enabled = r.Enabled,
            });
        }
        return clean;
    }

    private static bool ValidCode(int code) => code is > 0 and < 256;
    private static bool ValidChord(Chord c) => ValidCode(c.Code);
}

public static class ConfigStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static HotMapConfig Parse(string json) =>
        (JsonSerializer.Deserialize<HotMapConfig>(json, Json) ?? HotMapConfig.Default()).Sanitized();

    public static string Serialize(HotMapConfig config) => JsonSerializer.Serialize(config, Json);

    /// <summary>Loads the config, falling back to defaults. A file that cannot be read is kept as ".bad".</summary>
    public static HotMapConfig Load(string path)
    {
        if (!File.Exists(path)) return HotMapConfig.Default();
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            try { File.Copy(path, path + ".bad", overwrite: true); } catch (Exception) { /* best effort */ }
            return HotMapConfig.Default();
        }
    }

    public static void Save(string path, HotMapConfig config)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(config.Sanitized()));
        File.Move(tmp, path, overwrite: true);
    }
}
