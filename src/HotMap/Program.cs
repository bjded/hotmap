using Microsoft.Win32;

namespace HotMap;

internal static class AppInfo
{
    public const string Version = "0.1.1";
}

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        // Developer check: draw the toasts to PNG files and exit.
        if (args.Length == 2 && args[0] == "--render-toast")
        {
            ToastWindow.RenderSamples(args[1]);
            foreach (int size in new[] { 16, 20, 24, 32, 40, 48, 64, 256 }) // sources for HotMap.ico
            {
                using var art = new Bitmap(size, size);
                using (var g = Graphics.FromImage(art)) TrayContext.DrawBadge(g, new RectangleF(0, 0, size, size), false);
                art.Save(Path.Combine(args[1], $"icon-{size}.png"));
            }
            foreach (bool paused in new[] { false, true })
            {
                using var icon = TrayContext.DrawIcon(paused);
                using var image = icon.ToBitmap();
                image.Save(Path.Combine(args[1], paused ? "tray-paused.png" : "tray-active.png"));
            }
            return;
        }

        using var mutex = new Mutex(true, @"Local\HotMap.SingleInstance", out bool first);
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HotMap.OpenWindow");
        if (!first)
        {
            wake.Set();
            return;
        }

        Application.ThreadException += (_, e) => ErrorLog.Write(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) ErrorLog.Write(ex); };
        Application.Run(new TrayContext(wake, startHidden: args.Contains("--tray")));
    }
}

internal static class ErrorLog
{
    private static readonly string Path = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HotMap", "error.log");

    public static void Write(Exception e)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            if (File.Exists(Path) && new FileInfo(Path).Length > 256 * 1024) File.Delete(Path);
            File.AppendAllText(Path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {e}\n\n");
        }
        catch (Exception) { /* logging must never cause a second failure */ }
    }
}

/// <summary>The "Start With Windows" setting: one value under the current user's Run key.</summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", ValueName = "HotMap";

    public static void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key is null) return;
        if (enabled)
        {
            string command = $"\"{Environment.ProcessPath}\" --tray";
            if (key.GetValue(ValueName) as string != command) key.SetValue(ValueName, command);
        }
        else if (key.GetValue(ValueName) is not null)
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
