namespace HotMap.Core;

/// <summary>A key or mouse button for the host to send to Windows.</summary>
public readonly record struct Output(int Code, bool Down);

public enum EngineAction { None, OpenWindow }

/// <summary>What the host should do with one physical input event.</summary>
public readonly record struct Decision(bool Swallow, IReadOnlyList<Output>? Outputs = null, EngineAction Action = EngineAction.None)
{
    public static readonly Decision Pass = new(false);
    public static readonly Decision Block = new(true);
}

/// <summary>
/// Decides, for each physical key or mouse event, whether the game should see it and
/// what to send instead. Pure logic with no Windows calls, so it can be tested directly.
/// One press produces at most one mapped press: there are no sequences, repeats or timers.
/// </summary>
public sealed class RemapEngine
{
    private HotMapConfig _config;
    private readonly Dictionary<int, Chord> _remaps = new();

    /// <summary>Source keys currently held, with the target each one is holding down.</summary>
    private readonly Dictionary<int, Chord> _held = new();
    /// <summary>Keys whose press was hidden from the game, so their release is hidden too.</summary>
    private readonly HashSet<int> _swallowed = new();
    /// <summary>Modifier keys physically down, by raw left/right code.</summary>
    private readonly HashSet<int> _physicalMods = new();

    public bool ManualPaused { get; private set; }
    public bool ChatOpen { get; private set; }
    public bool Paused => ManualPaused || ChatOpen;

    public RemapEngine(HotMapConfig config)
    {
        _config = config.Sanitized();
        Index();
    }

    /// <summary>Applies a new config. Returns releases for anything that was being held.</summary>
    public IReadOnlyList<Output> SetConfig(HotMapConfig config)
    {
        var releases = ReleaseAll();
        _config = config.Sanitized();
        if (!_config.PauseInChat) ChatOpen = false;
        Index();
        return releases;
    }

    private void Index()
    {
        _remaps.Clear();
        foreach (var r in _config.Remaps)
        {
            if (!r.Enabled || !r.From.IsSet || !r.To.IsSet) continue;
            if (r.From.Code == r.To.Code && !r.To.Ctrl && !r.To.Shift && !r.To.Alt) continue;
            _remaps.TryAdd(r.From.Code, r.To); // first remap for a key wins
        }
    }

    /// <summary>Pauses or resumes from the tray menu. Resuming also clears the chat guess.</summary>
    public IReadOnlyList<Output> TogglePause()
    {
        if (Paused) { ManualPaused = false; ChatOpen = false; return Array.Empty<Output>(); }
        ManualPaused = true;
        return ReleaseAll();
    }

    /// <summary>Lets go of every mapped key being held, for example when the game loses focus.</summary>
    public IReadOnlyList<Output> ReleaseAll()
    {
        if (_held.Count == 0) return Array.Empty<Output>();
        var outputs = new List<Output>();
        foreach (var (source, target) in _held)
        {
            AddRelease(outputs, target);
            _swallowed.Add(source);
        }
        _held.Clear();
        return outputs;
    }

    /// <param name="code">Raw virtual-key code of the physical key or mouse button.</param>
    /// <param name="down">True for press, false for release.</param>
    /// <param name="gameFocused">True only while the game window has focus.</param>
    public Decision OnInput(int code, bool down, bool gameFocused)
    {
        int key = Keys.Normalize(code);
        if (Keys.IsModifier(key))
        {
            if (down) _physicalMods.Add(code); else _physicalMods.Remove(code);
        }

        if (!down)
        {
            if (_held.Remove(key, out var target))
            {
                _swallowed.Remove(key);
                var outputs = new List<Output>(4);
                AddRelease(outputs, target);
                return new Decision(true, outputs);
            }
            return _swallowed.Remove(key) ? Decision.Block : Decision.Pass;
        }

        if (!gameFocused) return Decision.Pass;

        // Auto-repeat of a key we are already handling.
        if (_held.ContainsKey(key) || _swallowed.Contains(key)) return Decision.Block;

        if (Matches(_config.OpenKey, key))
        {
            _swallowed.Add(key);
            return new Decision(true, null, EngineAction.OpenWindow);
        }

        if (Matches(_config.PauseKey, key))
        {
            _swallowed.Add(key);
            return new Decision(true, TogglePause());
        }

        if (_config.PauseInChat && !ManualPaused)
        {
            if (key == _config.ChatKey.Code)
            {
                ChatOpen = !ChatOpen;
                var releases = ChatOpen ? ReleaseAll() : Array.Empty<Output>();
                return new Decision(false, releases.Count > 0 ? releases : null);
            }
            if (key == Keys.Esc && ChatOpen)
            {
                ChatOpen = false;
                return Decision.Pass;
            }
        }

        if (Paused) return Decision.Pass;

        if (_remaps.TryGetValue(key, out var to))
        {
            _held[key] = to;
            var outputs = new List<Output>(4);
            AddPress(outputs, to);
            return new Decision(true, outputs);
        }

        return Decision.Pass;
    }

    /// <summary>A control key matches when its key is pressed with exactly its modifiers physically held.</summary>
    private bool Matches(Chord chord, int key)
    {
        if (!chord.IsSet || chord.Code != key) return false;
        bool ctrl = false, shift = false, alt = false;
        foreach (int raw in _physicalMods)
        {
            int m = Keys.Normalize(raw);
            if (m == key) continue; // the chord's own key, when it is a modifier
            if (m == Keys.Ctrl) ctrl = true; else if (m == Keys.Shift) shift = true; else if (m == Keys.Alt) alt = true;
        }
        return chord.Ctrl == ctrl && chord.Shift == shift && chord.Alt == alt;
    }

    private static void AddPress(List<Output> outputs, Chord c)
    {
        if (c.Ctrl) outputs.Add(new Output(Keys.LCtrl, true));
        if (c.Shift) outputs.Add(new Output(Keys.LShift, true));
        if (c.Alt) outputs.Add(new Output(Keys.LAlt, true));
        outputs.Add(new Output(c.Code, true));
    }

    private static void AddRelease(List<Output> outputs, Chord c)
    {
        outputs.Add(new Output(c.Code, false));
        if (c.Alt) outputs.Add(new Output(Keys.LAlt, false));
        if (c.Shift) outputs.Add(new Output(Keys.LShift, false));
        if (c.Ctrl) outputs.Add(new Output(Keys.LCtrl, false));
    }
}
