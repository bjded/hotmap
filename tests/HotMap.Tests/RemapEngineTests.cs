using HotMap.Core;

namespace HotMap.Tests;

public class RemapEngineTests
{
    private const int F = 'F', M = 'M', F9 = 120, Backslash = 220;

    private static HotMapConfig Config(Action<HotMapConfig>? tweak = null)
    {
        var c = HotMapConfig.Default();
        c.Remaps.Add(new Remap { Name = "Pick Up and Interact", From = new Chord(F), To = new Chord(Keys.LeftClick) });
        c.Remaps.Add(new Remap { Name = "Dodge Roll", From = new Chord(Keys.Shift), To = new Chord(F9) });
        c.PauseKey = new Chord(Backslash);
        tweak?.Invoke(c);
        return c;
    }

    private static RemapEngine Engine(Action<HotMapConfig>? tweak = null) => new(Config(tweak));

    private static Output Down(int code) => new(code, true);
    private static Output Up(int code) => new(code, false);

    [Fact]
    public void Press_and_release_map_one_to_one()
    {
        var e = Engine();
        var down = e.OnInput(F, true, true);
        Assert.True(down.Swallow);
        Assert.Equal(new[] { Down(Keys.LeftClick) }, down.Outputs);

        var up = e.OnInput(F, false, true);
        Assert.True(up.Swallow);
        Assert.Equal(new[] { Up(Keys.LeftClick) }, up.Outputs);
    }

    [Fact]
    public void Held_key_repeats_send_nothing_extra()
    {
        var e = Engine();
        e.OnInput(F, true, true);
        var repeat = e.OnInput(F, true, true);
        Assert.True(repeat.Swallow);
        Assert.Null(repeat.Outputs);
    }

    [Fact]
    public void Unmapped_keys_pass_through()
    {
        var e = Engine();
        Assert.Equal(Decision.Pass, e.OnInput('Q', true, true));
        Assert.Equal(Decision.Pass, e.OnInput('Q', false, true));
    }

    [Fact]
    public void Nothing_is_remapped_outside_the_game()
    {
        var e = Engine();
        Assert.Equal(Decision.Pass, e.OnInput(F, true, false));
        Assert.Equal(Decision.Pass, e.OnInput(F, false, false));
        Assert.Equal(Decision.Pass, e.OnInput(Backslash, true, false));
        Assert.False(e.Paused);
    }

    [Fact]
    public void Left_and_right_shift_both_trigger_a_shift_remap()
    {
        var e = Engine();
        Assert.Equal(new[] { Down(F9) }, e.OnInput(Keys.RShift, true, true).Outputs);
        Assert.Equal(new[] { Up(F9) }, e.OnInput(Keys.RShift, false, true).Outputs);
        Assert.Equal(new[] { Down(F9) }, e.OnInput(Keys.LShift, true, true).Outputs);
    }

    [Fact]
    public void Remap_fires_whatever_modifiers_are_held()
    {
        var e = Engine();
        Assert.Equal(Decision.Pass, e.OnInput(Keys.LCtrl, true, true));
        Assert.Equal(new[] { Down(Keys.LeftClick) }, e.OnInput(F, true, true).Outputs);
    }

    [Fact]
    public void Target_with_modifiers_wraps_the_key()
    {
        var e = Engine(c => c.Remaps.Add(new Remap { Name = "Bar 2", From = new Chord(Keys.Mouse4), To = new Chord('1', ctrl: true) }));
        Assert.Equal(new[] { Down(Keys.LCtrl), Down('1') }, e.OnInput(Keys.Mouse4, true, true).Outputs);
        Assert.Equal(new[] { Up('1'), Up(Keys.LCtrl) }, e.OnInput(Keys.Mouse4, false, true).Outputs);
    }

    [Fact]
    public void Disabled_and_incomplete_remaps_do_nothing()
    {
        var e = Engine(c =>
        {
            c.Remaps[0].Enabled = false;
            c.Remaps.Add(new Remap { Name = "Half", From = new Chord('G') });
        });
        Assert.Equal(Decision.Pass, e.OnInput(F, true, true));
        Assert.Equal(Decision.Pass, e.OnInput('G', true, true));
    }

    [Fact]
    public void Pause_key_toggles_and_is_hidden_from_the_game()
    {
        var e = Engine();
        Assert.True(e.OnInput(Backslash, true, true).Swallow);
        Assert.True(e.OnInput(Backslash, false, true).Swallow);
        Assert.True(e.ManualPaused);

        Assert.Equal(Decision.Pass, e.OnInput(F, true, true));
        Assert.Equal(Decision.Pass, e.OnInput(F, false, true));
        Assert.Equal(Decision.Pass, e.OnInput(Keys.LShift, true, true));
        e.OnInput(Keys.LShift, false, true);

        e.OnInput(Backslash, true, true);
        e.OnInput(Backslash, false, true);
        Assert.False(e.Paused);
        Assert.Equal(new[] { Down(Keys.LeftClick) }, e.OnInput(F, true, true).Outputs);
    }

    [Fact]
    public void Pausing_releases_whatever_was_held()
    {
        var e = Engine();
        e.OnInput(F, true, true);
        var pause = e.OnInput(Backslash, true, true);
        Assert.Equal(new[] { Up(Keys.LeftClick) }, pause.Outputs);

        // The physical release of F afterwards must not reach the game or release twice.
        var up = e.OnInput(F, false, true);
        Assert.True(up.Swallow);
        Assert.Null(up.Outputs);
    }

    [Fact]
    public void Chat_key_pauses_until_chat_key_or_escape()
    {
        var e = Engine();
        var open = e.OnInput(Keys.Enter, true, true);
        Assert.False(open.Swallow);
        Assert.True(e.ChatOpen);
        Assert.Equal(Decision.Pass, e.OnInput(F, true, true));
        e.OnInput(F, false, true);

        e.OnInput(Keys.Enter, false, true);
        e.OnInput(Keys.Enter, true, true);
        Assert.False(e.ChatOpen);

        e.OnInput(Keys.Enter, false, true);
        e.OnInput(Keys.Enter, true, true);
        Assert.True(e.ChatOpen);
        Assert.False(e.OnInput(Keys.Esc, true, true).Swallow);
        Assert.False(e.ChatOpen);
    }

    [Fact]
    public void Custom_chat_key_is_respected_and_setting_can_be_off()
    {
        var custom = Engine(c => c.ChatKey = new Chord('Y'));
        custom.OnInput(Keys.Enter, true, true);
        Assert.False(custom.ChatOpen);
        custom.OnInput('Y', true, true);
        Assert.True(custom.ChatOpen);

        var off = Engine(c => c.PauseInChat = false);
        off.OnInput(Keys.Enter, true, true);
        Assert.False(off.Paused);
    }

    [Fact]
    public void Pause_key_clears_a_stuck_chat_pause()
    {
        var e = Engine();
        e.OnInput(Keys.Enter, true, true);
        e.OnInput(Keys.Enter, false, true);
        Assert.True(e.Paused);
        e.OnInput(Backslash, true, true);
        Assert.False(e.Paused);
    }

    [Fact]
    public void Open_key_needs_its_exact_modifiers_even_when_shift_is_remapped()
    {
        var e = Engine(c => c.OpenKey = new Chord(M, ctrl: true, shift: true));
        Assert.Equal(Decision.Pass, e.OnInput(M, true, true));
        e.OnInput(M, false, true);

        e.OnInput(Keys.LCtrl, true, true);
        e.OnInput(Keys.LShift, true, true); // remapped to dodge, hidden from the game
        var open = e.OnInput(M, true, true);
        Assert.True(open.Swallow);
        Assert.Equal(EngineAction.OpenWindow, open.Action);
        Assert.True(e.OnInput(M, false, true).Swallow);
    }

    [Fact]
    public void Open_key_does_nothing_outside_the_game()
    {
        var e = Engine(c => c.OpenKey = new Chord(M, ctrl: true, shift: true));
        e.OnInput(Keys.LCtrl, true, false);
        e.OnInput(Keys.LShift, true, false);
        Assert.Equal(EngineAction.None, e.OnInput(M, true, false).Action);
    }

    [Fact]
    public void Losing_focus_releases_held_keys_once()
    {
        var e = Engine();
        e.OnInput(F, true, true);
        Assert.Equal(new[] { Up(Keys.LeftClick) }, e.ReleaseAll());
        Assert.Empty(e.ReleaseAll());
        var up = e.OnInput(F, false, false);
        Assert.True(up.Swallow);
        Assert.Null(up.Outputs);
    }

    [Fact]
    public void Release_is_honoured_even_if_focus_was_lost_first()
    {
        var e = Engine();
        e.OnInput(F, true, true);
        var up = e.OnInput(F, false, false);
        Assert.Equal(new[] { Up(Keys.LeftClick) }, up.Outputs);
    }

    [Fact]
    public void New_config_releases_held_keys_and_takes_effect()
    {
        var e = Engine();
        e.OnInput(F, true, true);
        var next = Config(c => c.Remaps[0].To = new Chord(Keys.RightClick));
        Assert.Equal(new[] { Up(Keys.LeftClick) }, e.SetConfig(next));
        e.OnInput(F, false, true);
        Assert.Equal(new[] { Down(Keys.RightClick) }, e.OnInput(F, true, true).Outputs);
    }

    [Fact]
    public void Every_press_yields_at_most_one_mapped_key()
    {
        var e = Engine();
        foreach (int key in new[] { F, Keys.LShift })
        {
            var outputs = e.OnInput(key, true, true).Outputs!;
            Assert.Single(outputs, o => o.Down && !Keys.IsModifier(Keys.Normalize(o.Code)));
            e.OnInput(key, false, true);
        }
    }
}

public class ConfigTests
{
    [Fact]
    public void Round_trips_through_json()
    {
        var c = HotMapConfig.Default();
        c.Remaps.Add(new Remap { Name = "Pick Up", From = new Chord('F'), To = new Chord(Keys.LeftClick) });
        c.Remaps.Add(new Remap { Name = "Dodge", From = new Chord(Keys.Shift), To = new Chord(120) });
        c.PauseKey = new Chord(220);
        var back = ConfigStore.Parse(ConfigStore.Serialize(c));
        Assert.Equal(c.PauseKey, back.PauseKey);
        Assert.Equal(c.OpenKey, back.OpenKey);
        Assert.Equal(2, back.Remaps.Count);
        Assert.Equal(new Chord(Keys.LeftClick), back.Remaps[0].To);
    }

    [Fact]
    public void Sanitizing_repairs_bad_values()
    {
        var c = new HotMapConfig
        {
            OpenKey = new Chord(0),
            PauseKey = new Chord(9999),
            ChatKey = new Chord(Keys.Enter, ctrl: true),
            Remaps =
            {
                new Remap { Name = new string('x', 200), From = new Chord('F', ctrl: true), To = new Chord(Keys.RShift) },
                new Remap { Name = "Bad", From = new Chord(-5), To = new Chord(700) },
            },
        }.Sanitized();

        Assert.Equal(HotMapConfig.Default().OpenKey, c.OpenKey);
        Assert.Equal(HotMapConfig.Default().PauseKey, c.PauseKey);
        Assert.Equal(new Chord(Keys.Enter), c.ChatKey);
        Assert.Equal(HotMapConfig.MaxNameLength, c.Remaps[0].Name.Length);
        Assert.Equal(new Chord('F'), c.Remaps[0].From);
        Assert.Equal(new Chord(Keys.Shift), c.Remaps[0].To);
        Assert.False(c.Remaps[1].From.IsSet);
        Assert.False(c.Remaps[1].To.IsSet);
    }

    [Fact]
    public void Remap_count_is_bounded()
    {
        var c = new HotMapConfig();
        for (int i = 0; i < 500; i++) c.Remaps.Add(new Remap { From = new Chord('A'), To = new Chord('B') });
        Assert.Equal(HotMapConfig.MaxRemaps, c.Sanitized().Remaps.Count);
    }

    [Fact]
    public void Unreadable_file_falls_back_to_defaults_and_is_kept()
    {
        var dir = Directory.CreateTempSubdirectory("hotmap-test");
        try
        {
            var path = Path.Combine(dir.FullName, "config.json");
            File.WriteAllText(path, "{ not json");
            var c = ConfigStore.Load(path);
            Assert.Empty(c.Remaps); // a fresh install starts with no remaps
            Assert.Equal(HotMapConfig.Default().OpenKey, c.OpenKey);
            Assert.True(File.Exists(path + ".bad"));

            c.Remaps.Add(new Remap { Name = "Pick Up", From = new Chord('F'), To = new Chord(Keys.LeftClick) });
            ConfigStore.Save(path, c);
            Assert.Single(ConfigStore.Load(path).Remaps);
        }
        finally { dir.Delete(recursive: true); }
    }

    [Fact]
    public void Key_names_read_naturally()
    {
        Assert.Equal("Ctrl + Shift + M", Keys.Describe(new Chord('M', ctrl: true, shift: true)));
        Assert.Equal("Left Click", Keys.Describe(new Chord(Keys.LeftClick)));
        Assert.Equal("\\", Keys.Describe(new Chord(220)));
        Assert.Equal("F9", Keys.Describe(new Chord(120)));
        Assert.Equal("", Keys.Describe(default));
    }
}
