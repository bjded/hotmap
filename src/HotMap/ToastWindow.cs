using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace HotMap;

/// <summary>
/// The small "HotMap Paused" / "HotMap Active" plate at the top centre of the game.
/// It is see-through, clicks pass straight through it, and it never takes focus.
/// </summary>
internal sealed class ToastWindow : Form
{
    private const int HoldMs = 2000, FadeMs = 400, TickMs = 30;

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = TickMs };
    private Bitmap? _bitmap;
    private Point _position;
    private int _elapsed;
    private bool? _showing; // null hidden, true paused, false active

    public ToastWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        _timer.Tick += (_, _) => Fade();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    /// <summary>Paused stays up until it changes. Active shows briefly, then fades.</summary>
    public void ShowState(bool paused, IntPtr gameWindow)
    {
        if (gameWindow == IntPtr.Zero) { HideNow(); return; }
        if (_showing == paused && paused) return;

        float scale = Math.Max(1f, Native.GetDpiForWindow(gameWindow) / 96f);
        _bitmap?.Dispose();
        _bitmap = Render(paused, scale);

        var origin = new Native.POINT();
        Native.GetClientRect(gameWindow, out var client);
        Native.ClientToScreen(gameWindow, ref origin);
        _position = new Point(origin.X + (client.Right - _bitmap.Width) / 2, origin.Y + (int)Math.Round(14 * scale));

        _showing = paused;
        _elapsed = 0;
        _timer.Enabled = !paused;
        if (!Visible) Show();
        Blit(255);
    }

    public void HideNow()
    {
        _timer.Stop();
        _showing = null;
        if (Visible) Hide();
    }

    private void Fade()
    {
        _elapsed += TickMs;
        if (_elapsed <= HoldMs) return;
        int left = HoldMs + FadeMs - _elapsed;
        if (left <= 0) { HideNow(); return; }
        Blit((byte)(255 * left / FadeMs));
    }

    private void Blit(byte alpha)
    {
        if (_bitmap is null) return;
        IntPtr screen = Native.GetDC(IntPtr.Zero), memory = Native.CreateCompatibleDC(screen);
        IntPtr handle = _bitmap.GetHbitmap(Color.FromArgb(0)), previous = Native.SelectObject(memory, handle);
        try
        {
            var size = new Native.SIZE { Cx = _bitmap.Width, Cy = _bitmap.Height };
            var source = new Native.POINT();
            var target = new Native.POINT { X = _position.X, Y = _position.Y };
            var blend = new Native.BLENDFUNCTION { SourceConstantAlpha = alpha, AlphaFormat = 1 };
            Native.UpdateLayeredWindow(Handle, screen, ref target, ref size, memory, ref source, 0, ref blend, 2);
        }
        finally
        {
            Native.SelectObject(memory, previous);
            Native.DeleteObject(handle);
            Native.DeleteDC(memory);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _timer.Dispose(); _bitmap?.Dispose(); }
        base.Dispose(disposing);
    }

    // ---- drawing ---------------------------------------------------------------------

    public static Bitmap Render(bool paused, float scale)
    {
        float S(float v) => v * scale;
        using var family = SerifFamily();
        float ascent = (float)family.GetCellAscent(FontStyle.Regular) / family.GetEmHeight(FontStyle.Regular);
        float big = S(16), small = S(12.8f), tracking = S(0.64f);
        Color head = Color.FromArgb(0xE6, 0xDE, 0xC8);
        Color word = paused ? Color.FromArgb(0xE0, 0xA0, 0x8C) : Color.FromArgb(0xE7, 0xCF, 0x8E);

        // Small caps by hand: capitals at full size, the rest as smaller capitals.
        var glyphs = new List<(string Text, float Size, float X, Color Color)>();
        float x = 0;
        using (var scratch = new Bitmap(1, 1))
        using (var mg = Graphics.FromImage(scratch))
        {
            mg.TextRenderingHint = TextRenderingHint.AntiAlias;
            foreach (var (text, color) in new[] { ("HotMap", head), (paused ? "Paused" : "Active", word) })
            {
                if (x > 0) x += S(6);
                foreach (char c in text)
                {
                    float size = char.IsUpper(c) ? big : small;
                    string s = char.ToUpperInvariant(c).ToString();
                    using var font = new Font(family, size, FontStyle.Regular, GraphicsUnit.Pixel);
                    glyphs.Add((s, size, x, color));
                    x += mg.MeasureString(s, font, PointF.Empty, StringFormat.GenericTypographic).Width + tracking;
                }
            }
        }
        float textWidth = x - tracking;

        float pad = S(12), gap = S(9);
        int badge = (int)Math.Round(S(18) / 2) * 2; // even, so it centres on whole pixels
        int width = (int)Math.Ceiling(pad + badge + gap + textWidth + pad) + 2;
        int height = (int)Math.Round(S(34)) + 2;

        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);

        using (var plate = new SolidBrush(Color.FromArgb(140, 10, 10, 8)))
            g.FillRectangle(plate, 1, 1, width - 2, height - 2);
        using (var shadow = new Pen(Color.FromArgb(115, 0, 0, 0)))
            g.DrawRectangle(shadow, 0, 0, width - 1, height - 1);
        using (var edge = new Pen(Color.FromArgb(153, 116, 104, 63)))
            g.DrawRectangle(edge, 1, 1, width - 3, height - 3);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        int badgeX = 1 + (int)Math.Round(pad), badgeY = (height - badge) / 2;
        TrayContext.DrawBadge(g, new RectangleF(badgeX, badgeY, badge, badge), paused);

        float left = badgeX + badge + gap;
        float baseline = (height + big * 0.66f) / 2f;
        using var outline = new SolidBrush(Color.FromArgb(170, 0, 0, 0));
        foreach (var (text, size, gx, color) in glyphs)
        {
            using var path = new GraphicsPath();
            path.AddString(text, family, (int)FontStyle.Regular, size, new PointF(left + gx, baseline - size * ascent), StringFormat.GenericTypographic);
            g.TranslateTransform(0, S(1));
            g.FillPath(outline, path);
            g.ResetTransform();
            using var brush = new SolidBrush(color);
            g.FillPath(brush, path);
        }
        return bitmap;
    }

    private static FontFamily SerifFamily()
    {
        try { return new FontFamily("Constantia"); }
        catch (ArgumentException) { return new FontFamily(GenericFontFamilies.Serif); }
    }

    /// <summary>Writes both toasts as PNG files so their look can be checked without the game.</summary>
    public static void RenderSamples(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (bool paused in new[] { true, false })
            foreach (float scale in new[] { 1f, 1.5f })
            {
                using var bitmap = Render(paused, scale);
                bitmap.Save(Path.Combine(directory, $"toast-{(paused ? "paused" : "active")}-{scale * 100:0}.png"), ImageFormat.Png);
            }
    }
}
