using System.Runtime.InteropServices;
using HotMap.Core;
using K = HotMap.Core.Keys;

namespace HotMap;

/// <summary>
/// Watches keyboard and mouse buttons on its own thread, asks the engine what to do with
/// each press, and sends the mapped key. Input that HotMap sent itself carries a marker
/// and is always let through untouched.
/// </summary>
internal sealed class InputHooks : IDisposable
{
    private static readonly UIntPtr Marker = 0x484D4150; // "HMAP"

    private readonly RemapEngine _engine;
    private readonly object _gate = new();
    private readonly Native.HookProc _keyboardProc, _mouseProc; // fields keep the delegates alive
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private uint _threadId;
    private IntPtr _keyboardHook, _mouseHook;
    private volatile bool _lastPaused;

    /// <summary>Raised on the hook thread when the open key is pressed in the game.</summary>
    public event Action? OpenRequested;
    /// <summary>Raised on the hook thread when remaps become paused or active.</summary>
    public event Action? PausedChanged;

    public bool HooksInstalled { get; private set; }

    public InputHooks(RemapEngine engine)
    {
        _engine = engine;
        _keyboardProc = KeyboardProc;
        _mouseProc = MouseProc;
        _thread = new Thread(Run) { IsBackground = true, Name = "HotMap input", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        _ready.Wait();
    }

    public bool Paused { get { lock (_gate) return _engine.Paused; } }

    /// <summary>Runs an engine change from another thread and sends any key releases it asks for.</summary>
    public void Apply(Func<RemapEngine, IReadOnlyList<Output>> change)
    {
        IReadOnlyList<Output> outputs;
        lock (_gate)
        {
            outputs = change(_engine);
            _lastPaused = _engine.Paused;
        }
        Send(outputs);
    }

    private void Run()
    {
        _threadId = Native.GetCurrentThreadId();
        IntPtr module = Native.GetModuleHandle(null);
        _keyboardHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyboardProc, module, 0);
        _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, module, 0);
        HooksInstalled = _keyboardHook != IntPtr.Zero && _mouseHook != IntPtr.Zero;
        _ready.Set();

        while (Native.GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }

        if (_keyboardHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_keyboardHook);
        if (_mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_mouseHook);
    }

    private IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode == 0)
        {
            var k = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            if (k.dwExtraInfo != Marker && k.vkCode is > 0 and < 256)
            {
                int msg = (int)wParam;
                bool down = msg is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN;
                if (Handle((int)k.vkCode, down)) return 1;
            }
        }
        return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    private IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        int msg = (int)wParam;
        if (nCode == 0 && msg is >= Native.WM_LBUTTONDOWN and <= Native.WM_XBUTTONUP)
        {
            var m = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
            if (m.dwExtraInfo != Marker)
            {
                int x = (int)(m.mouseData >> 16) == 2 ? K.Mouse5 : K.Mouse4;
                (int code, bool down) = msg switch
                {
                    Native.WM_LBUTTONDOWN => (K.LeftClick, true),
                    Native.WM_LBUTTONUP => (K.LeftClick, false),
                    Native.WM_RBUTTONDOWN => (K.RightClick, true),
                    Native.WM_RBUTTONUP => (K.RightClick, false),
                    Native.WM_MBUTTONDOWN => (K.MiddleClick, true),
                    Native.WM_MBUTTONUP => (K.MiddleClick, false),
                    Native.WM_XBUTTONDOWN => (x, true),
                    Native.WM_XBUTTONUP => (x, false),
                    _ => (0, false), // double-click messages never reach this hook
                };
                if (code != 0 && Handle(code, down)) return 1;
            }
        }
        return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    /// <summary>Returns true when the game must not see this event.</summary>
    private bool Handle(int code, bool down)
    {
        try
        {
            bool focused = GameWindow.IsFocused();
            Decision decision;
            bool paused, changed;
            lock (_gate)
            {
                decision = _engine.OnInput(code, down, focused);
                paused = _engine.Paused;
                changed = paused != _lastPaused;
                _lastPaused = paused;
            }
            if (decision.Outputs is { Count: > 0 } outputs) Send(outputs);
            if (decision.Action == EngineAction.OpenWindow) OpenRequested?.Invoke();
            if (changed) PausedChanged?.Invoke();
            return decision.Swallow;
        }
        catch (Exception e)
        {
            ErrorLog.Write(e);
            return false; // never block the user's input because of a fault here
        }
    }

    public static void Send(IReadOnlyList<Output> outputs)
    {
        if (outputs.Count == 0) return;
        var inputs = new Native.INPUT[outputs.Count];
        for (int i = 0; i < inputs.Length; i++)
            inputs[i] = K.IsMouse(outputs[i].Code) ? MouseInput(outputs[i]) : KeyInput(outputs[i]);
        Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Native.INPUT>());
    }

    private static Native.INPUT KeyInput(Output o)
    {
        const uint ExtendedKey = 1, KeyUp = 2;
        uint flags = o.Down ? 0 : KeyUp;
        // Keys that share a scan code with a numpad or left-hand twin need the "extended" flag.
        if (o.Code is (>= 33 and <= 40) or 44 or 45 or 46 or 91 or 92 or 93 or 111 or 144 or K.RCtrl or K.RAlt) flags |= ExtendedKey;
        return new Native.INPUT
        {
            type = 1,
            u = { ki = new Native.KEYBDINPUT
            {
                wVk = (ushort)o.Code,
                wScan = (ushort)Native.MapVirtualKey((uint)o.Code, 0),
                dwFlags = flags,
                dwExtraInfo = Marker,
            } },
        };
    }

    private static Native.INPUT MouseInput(Output o)
    {
        (uint flags, uint data) = (o.Code, o.Down) switch
        {
            (K.LeftClick, true) => (0x2u, 0u),
            (K.LeftClick, false) => (0x4u, 0u),
            (K.RightClick, true) => (0x8u, 0u),
            (K.RightClick, false) => (0x10u, 0u),
            (K.MiddleClick, true) => (0x20u, 0u),
            (K.MiddleClick, false) => (0x40u, 0u),
            (K.Mouse4, true) => (0x80u, 1u),
            (K.Mouse4, false) => (0x100u, 1u),
            (_, true) => (0x80u, 2u),
            (_, false) => (0x100u, 2u),
        };
        return new Native.INPUT
        {
            type = 0,
            u = { mi = new Native.MOUSEINPUT { dwFlags = flags, mouseData = data, dwExtraInfo = Marker } },
        };
    }

    /// <summary>
    /// Windows only lets a background program take focus if it produced the last input.
    /// A press of an unassigned key code, which no program acts on, satisfies that.
    /// </summary>
    public static void BringToFront(IntPtr hwnd)
    {
        if (Native.SetForegroundWindow(hwnd) && Native.GetForegroundWindow() == hwnd) return;
        const int Unassigned = 0xE8;
        Send(new[] { new Output(Unassigned, true), new Output(Unassigned, false) });
        Native.SetForegroundWindow(hwnd);
    }

    public void Dispose()
    {
        Apply(e => e.ReleaseAll());
        if (_threadId != 0) Native.PostThreadMessage(_threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(1000);
        _ready.Dispose();
    }
}
