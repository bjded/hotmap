using System.Drawing.Drawing2D;
using System.Drawing.Text;
using HotMap.Core;

namespace HotMap;

/// <summary>Owns the tray icon and ties the hooks, the toast and the window together.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly string _configPath = Path.Combine(AppContext.BaseDirectory, "config.json");
    private readonly Control _ui = new();
    private readonly InputHooks _hooks;
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToastWindow _toast = new();
    private readonly System.Windows.Forms.Timer _focusTimer = new() { Interval = 200 };
    private readonly Icon _iconActive = DrawIcon(false), _iconPaused = DrawIcon(true);
    private readonly RegisteredWaitHandle _wakeWait;
    private HotMapConfig _config;
    private SettingsWindow? _window;
    private bool _focused, _announced;

    public TrayContext(EventWaitHandle wake, bool startHidden)
    {
        _ = _ui.Handle; // gives other threads a way back onto this one
        _config = ConfigStore.Load(_configPath);

        _hooks = new InputHooks(new RemapEngine(_config));
        _hooks.OpenRequested += () => _ui.BeginInvoke(OpenWindow);
        _hooks.PausedChanged += () => _ui.BeginInvoke(() => Refresh(announce: true));

        _pauseItem = new ToolStripMenuItem("Pause Remaps", null, (_, _) => { _hooks.Apply(e => e.TogglePause()); Refresh(announce: true); });
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open HotMap", null, (_, _) => OpenWindow());
        menu.Items.Add(_pauseItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Icon = _iconActive, Text = "HotMap", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => OpenWindow();

        _focusTimer.Tick += (_, _) => CheckFocus();
        _focusTimer.Start();

        // Starting HotMap a second time just opens the window of the copy already running.
        _wakeWait = ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => _ui.BeginInvoke(OpenWindow), null, Timeout.Infinite, false);

        if (!_hooks.HooksInstalled)
            MessageBox.Show("HotMap could not start listening for keys, so remaps will not work. Close it and try again.", "HotMap", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        else if (!startHidden)
            OpenWindow();
    }

    private void CheckFocus()
    {
        bool focused = GameWindow.IsFocused();
        if (focused == _focused) return;
        _focused = focused;
        if (!focused) _hooks.Apply(e => e.ReleaseAll()); // never leave a key held down in the game

        bool announce = focused && !_announced;
        _announced |= focused;
        Refresh(announce);
    }

    /// <summary>Brings the tray icon and the toast in line with the current state.</summary>
    private void Refresh(bool announce)
    {
        bool paused = _hooks.Paused;
        _tray.Icon = paused ? _iconPaused : _iconActive;
        _tray.Text = paused ? "HotMap (paused)" : "HotMap";
        _pauseItem.Text = paused ? "Resume Remaps" : "Pause Remaps";

        IntPtr game = _focused ? GameWindow.Focused() : IntPtr.Zero;
        if (game == IntPtr.Zero) _toast.HideNow();
        else if (paused) _toast.ShowState(true, game);
        else if (announce) _toast.ShowState(false, game);
        else _toast.HideNow();
    }

    private void OpenWindow()
    {
        if (_window is { IsDisposed: false })
        {
            InputHooks.BringToFront(_window.Handle);
            return;
        }
        _window = new SettingsWindow(_config, GameWindow.Focused(), Save, _iconActive);
        _window.FormClosed += (_, _) => _window = null;
        _window.Show();
        InputHooks.BringToFront(_window.Handle);
    }

    private bool Save(HotMapConfig next)
    {
        next = next.Sanitized();
        try
        {
            ConfigStore.Save(_configPath, next);
            Autostart.Apply(next.StartWithWindows);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            ErrorLog.Write(e);
            return false;
        }
        _config = next;
        _hooks.Apply(e => e.SetConfig(next));
        Refresh(announce: false);
        return true;
    }

    protected override void ExitThreadCore()
    {
        _focusTimer.Stop();
        _wakeWait.Unregister(null);
        _hooks.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _window?.Close();
        _toast.Dispose();
        _iconActive.Dispose();
        _iconPaused.Dispose();
        base.ExitThreadCore();
    }

    internal static Icon DrawIcon(bool paused)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
            DrawBadge(g, new RectangleF(0, 0, 32, 32), paused);
        IntPtr handle = bitmap.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); }
        finally { Native.DestroyIcon(handle); }
    }

    /// <summary>The HotMap mark: a dark square with a gold edge (red when paused) and a centred H.</summary>
    internal static void DrawBadge(Graphics g, RectangleF box, bool paused)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half; // so the middle of the box is its true centre
        float unit = box.Width / 32f, edge = Math.Max(1f, MathF.Round(2 * unit));
        Color line = paused ? Color.FromArgb(0xB5, 0x43, 0x2C) : Color.FromArgb(0xD9, 0xB8, 0x5C);
        Color text = paused ? Color.FromArgb(0xE0, 0xA0, 0x8C) : Color.FromArgb(0xF4, 0xE5, 0xAB);

        var outer = RectangleF.Inflate(box, -MathF.Round(unit), -MathF.Round(unit));
        using var edgeBrush = new SolidBrush(line);
        using var fill = new SolidBrush(Color.FromArgb(0x14, 0x14, 0x0F));
        g.FillRectangle(edgeBrush, outer);
        g.FillRectangle(fill, RectangleF.Inflate(outer, -edge, -edge));

        // Centre the letter by its drawn outline, not by the font's line box.
        using var family = new FontFamily("Constantia");
        using var letter = new GraphicsPath();
        letter.AddString("H", family, (int)FontStyle.Bold, 21 * unit, PointF.Empty, StringFormat.GenericTypographic);
        var bounds = letter.GetBounds();
        g.TranslateTransform(box.X + box.Width / 2 - (bounds.Left + bounds.Width / 2), box.Y + box.Height / 2 - (bounds.Top + bounds.Height / 2));
        using var brush = new SolidBrush(text);
        g.FillPath(brush, letter);
        g.Restore(state);
    }
}
