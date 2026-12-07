using System.Drawing.Drawing2D;
using System.Text.Json;
using HotMap.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using K = HotMap.Core.Keys;

namespace HotMap;

/// <summary>
/// The HotMap window. The page inside is the bundled ui.html; it can only exchange a few
/// small messages with this class and cannot browse anywhere else.
/// </summary>
internal sealed class SettingsWindow : Form
{
    private const int PageWidth = 640, FirstHeight = 470;

    private readonly WebView2 _web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
    private readonly HotMapConfig _config;
    private readonly Func<HotMapConfig, bool> _save;
    private readonly IntPtr _game;
    private bool _navigated, _placed, _moved;

    public SettingsWindow(HotMapConfig config, IntPtr gameWindow, Func<HotMapConfig, bool> save, Icon icon)
    {
        _config = config;
        _save = save;
        _game = gameWindow;

        Text = "HotMap";
        Icon = icon;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.Black;
        TopMost = true;
        Controls.Add(_web);
        ApplySize(FirstHeight);
        Location = new Point(-32000, -32000); // stays off screen until the page reports its real size
    }

    private float Scale96 => DeviceDpi / 96f;

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HotMap", "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(null, data);
            await _web.EnsureCoreWebView2Async(environment);
            if (IsDisposed) return;

            var core = _web.CoreWebView2;
            var s = core.Settings;
            s.AreDefaultContextMenusEnabled = false;
            s.AreDevToolsEnabled = false;
            s.AreBrowserAcceleratorKeysEnabled = false;
            s.AreHostObjectsAllowed = false;
            s.IsZoomControlEnabled = false;
            s.IsPinchZoomEnabled = false;
            s.IsSwipeNavigationEnabled = false;
            s.IsStatusBarEnabled = false;
            s.IsGeneralAutofillEnabled = false;
            s.IsPasswordAutosaveEnabled = false;

            // The bundled page is the only thing this window ever shows.
            core.NavigationStarting += (_, a) => { if (_navigated) a.Cancel = true; else _navigated = true; };
            core.NewWindowRequested += (_, a) => a.Handled = true;
            core.WebMessageReceived += OnMessage;

            using var stream = typeof(SettingsWindow).Assembly.GetManifestResourceStream("HotMap.ui.html")!;
            using var reader = new StreamReader(stream);
            core.NavigateToString(reader.ReadToEnd());
            _web.Focus();

            await Task.Delay(3000); // if the page never reports a size, show the window anyway
            if (!IsDisposed && !_placed) Place();
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(ex);
            MessageBox.Show(this,
                "HotMap could not open its window because the Microsoft Edge WebView2 Runtime is missing or failed to start.\n\n" +
                "Your remaps keep working. Install the WebView2 Runtime from Microsoft to change them.",
                "HotMap", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Close();
        }
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String) return;

            switch (type.GetString())
            {
                case "ready":
                    _web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
                    {
                        type = "init",
                        config = _config,
                        defaults = HotMapConfig.Default(),
                        names = K.Names.ToDictionary(p => p.Key.ToString(), p => p.Value),
                        version = AppInfo.Version,
                    }, ConfigStore.Json));
                    break;

                case "size":
                    if (root.TryGetProperty("height", out var h) && h.TryGetInt32(out int height))
                    {
                        ApplySize(Math.Clamp(height, 200, 900));
                        Place();
                    }
                    break;

                case "save":
                    bool ok = root.TryGetProperty("config", out var c)
                        && c.Deserialize<HotMapConfig>(ConfigStore.Json) is { } next
                        && _save(next);
                    _web.CoreWebView2.PostWebMessageAsJson(ok ? """{"type":"saved","ok":true}""" : """{"type":"saved","ok":false}""");
                    break;

                case "close":
                    BeginInvoke(Close); // not from inside the browser's own callback
                    break;

                case "drag":
                    _moved = true;
                    Native.ReleaseCapture();
                    Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, Native.HTCAPTION, IntPtr.Zero);
                    break;
            }
        }
        catch (JsonException) { /* a malformed message is ignored */ }
    }

    /// <summary>Sizes the window to the page and cuts the corners beside the title plate.</summary>
    private void ApplySize(int pageHeight)
    {
        float s = Scale96;
        var size = new Size((int)Math.Round(PageWidth * s), (int)Math.Round(pageHeight * s));
        if (size != ClientSize) ClientSize = size;


        // The title plate rises 30px above the frame; everything else up there is cut away.
        PointF P(float x, float y) => new((90 + x) * s, (1 + y) * s);
        using var shape = new GraphicsPath(FillMode.Winding);
        shape.AddRectangle(new RectangleF(0, 30 * s, size.Width, size.Height - 30 * s));
        // These follow the plate and its diamonds in ui.html, grown by about a pixel for the gold edge.
        shape.AddPolygon(new[]
        {
            P(73.6f, 9), P(386.4f, 9), P(398.4f, 19), P(408.5f, 19), P(421.4f, 32), P(408.5f, 45), P(398.4f, 45),
            P(386.4f, 55), P(73.6f, 55), P(61.6f, 45), P(51.5f, 45), P(38.6f, 32), P(51.5f, 19), P(61.6f, 19),
        });
        foreach (var (cx, cy) in new[] { (230f, 10f), (40f, 32f), (420f, 32f) })
            shape.AddPolygon(new[] { P(cx, cy - 7.2f), P(cx + 7.2f, cy), P(cx, cy + 7.2f), P(cx - 7.2f, cy) });
        Region = new Region(shape);
    }

    /// <summary>Keeps the window centred over the game's screen until the player drags it somewhere.</summary>
    private void Place()
    {
        if (_moved) return;
        _placed = true;
        var area = (_game != IntPtr.Zero ? Screen.FromHandle(_game) : Screen.PrimaryScreen ?? Screen.AllScreens[0]).Bounds;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        _web.Dispose();
        if (_game != IntPtr.Zero && Native.IsWindow(_game) && GameWindow.IsGame(_game)) Native.SetForegroundWindow(_game);
    }
}
