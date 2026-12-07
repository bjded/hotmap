namespace HotMap.Core;

/// <summary>
/// One key or mouse button, optionally with modifiers. Codes are Windows virtual-key
/// codes; mouse buttons use their VK codes too (1 left, 2 right, 4 middle, 5 and 6 side).
/// Code 0 means "not set".
/// </summary>
public record struct Chord
{
    public int Code { get; set; }
    public bool Ctrl { get; set; }
    public bool Shift { get; set; }
    public bool Alt { get; set; }

    public Chord(int code, bool ctrl = false, bool shift = false, bool alt = false)
    {
        Code = code; Ctrl = ctrl; Shift = shift; Alt = alt;
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public readonly bool IsSet => Code != 0;
    public readonly Chord WithoutModifiers() => new(Code);
}

public static class Keys
{
    public const int LeftClick = 1, RightClick = 2, MiddleClick = 4, Mouse4 = 5, Mouse5 = 6;
    public const int Enter = 13, Shift = 16, Ctrl = 17, Alt = 18, Pause = 19, Esc = 27;
    public const int LShift = 160, RShift = 161, LCtrl = 162, RCtrl = 163, LAlt = 164, RAlt = 165;

    public static bool IsMouse(int code) => code is LeftClick or RightClick or MiddleClick or Mouse4 or Mouse5;

    /// <summary>Folds left/right modifier codes into the generic Shift, Ctrl and Alt codes.</summary>
    public static int Normalize(int code) => code switch
    {
        LShift or RShift => Shift,
        LCtrl or RCtrl => Ctrl,
        LAlt or RAlt => Alt,
        _ => code,
    };

    public static bool IsModifier(int normalizedCode) => normalizedCode is Shift or Ctrl or Alt;

    public static readonly IReadOnlyDictionary<int, string> Names = BuildNames();

    private static Dictionary<int, string> BuildNames()
    {
        var n = new Dictionary<int, string>
        {
            [1] = "Left Click", [2] = "Right Click", [4] = "Middle Click", [5] = "Mouse 4", [6] = "Mouse 5",
            [8] = "Backspace", [9] = "Tab", [13] = "Enter", [16] = "Shift", [17] = "Ctrl", [18] = "Alt",
            [19] = "Pause", [20] = "Caps Lock", [27] = "Esc", [32] = "Space", [33] = "Page Up", [34] = "Page Down",
            [35] = "End", [36] = "Home", [37] = "Left", [38] = "Up", [39] = "Right", [40] = "Down",
            [44] = "Print Screen", [45] = "Insert", [46] = "Delete",
            [106] = "Num *", [107] = "Num +", [109] = "Num -", [110] = "Num .", [111] = "Num /",
            [144] = "Num Lock", [145] = "Scroll Lock",
            [186] = ";", [187] = "=", [188] = ",", [189] = "-", [190] = ".", [191] = "/", [192] = "`",
            [219] = "[", [220] = "\\", [221] = "]", [222] = "'",
        };
        for (int c = '0'; c <= '9'; c++) n[c] = ((char)c).ToString();
        for (int c = 'A'; c <= 'Z'; c++) n[c] = ((char)c).ToString();
        for (int i = 0; i <= 9; i++) n[96 + i] = $"Num {i}";
        for (int i = 1; i <= 24; i++) n[111 + i] = $"F{i}";
        return n;
    }

    public static string Describe(Chord chord)
    {
        if (!chord.IsSet) return "";
        var parts = new List<string>(4);
        if (chord.Ctrl) parts.Add("Ctrl");
        if (chord.Shift) parts.Add("Shift");
        if (chord.Alt) parts.Add("Alt");
        parts.Add(Names.TryGetValue(chord.Code, out var name) ? name : $"Key {chord.Code}");
        return string.Join(" + ", parts);
    }
}
