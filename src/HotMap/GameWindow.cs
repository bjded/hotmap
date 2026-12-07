namespace HotMap;

/// <summary>
/// Recognises the game by its window title and window class only. HotMap never opens the
/// game process, so there is nothing here that reads or changes the game.
/// </summary>
internal static class GameWindow
{
    public const string Title = "Path of Exile 2";
    public const string ClassName = "POEWindowClass";

    /// <summary>The game window if it has focus right now, otherwise zero.</summary>
    public static IntPtr Focused()
    {
        IntPtr hwnd = Native.GetForegroundWindow();
        return hwnd != IntPtr.Zero && IsGame(hwnd) ? hwnd : IntPtr.Zero;
    }

    public static bool IsFocused() => Focused() != IntPtr.Zero;

    public static bool IsGame(IntPtr hwnd)
    {
        var buffer = new char[64];
        int n = Native.GetClassName(hwnd, buffer, buffer.Length);
        if (!buffer.AsSpan(0, n).SequenceEqual(ClassName)) return false;
        n = Native.GetWindowText(hwnd, buffer, buffer.Length);
        return buffer.AsSpan(0, n).SequenceEqual(Title);
    }
}
