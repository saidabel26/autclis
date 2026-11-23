using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Autclis;

internal static class NativeAutomation
{
    internal const int WmHotkey = 0x0312;
    internal const int WhKeyboardLl = 13;
    internal const int WhMouseLl = 14;
    internal const uint WmKeyDown = 0x0100;
    internal const uint WmKeyUp = 0x0101;
    internal const uint WmSysKeyDown = 0x0104;
    internal const uint WmSysKeyUp = 0x0105;
    internal const uint WmMouseMove = 0x0200;
    internal const uint WmLButtonDown = 0x0201;
    internal const uint WmLButtonUp = 0x0202;
    internal const uint WmRButtonDown = 0x0204;
    internal const uint WmRButtonUp = 0x0205;
    internal const uint WmMButtonDown = 0x0207;
    internal const uint WmMButtonUp = 0x0208;
    internal const uint WmMouseWheel = 0x020A;
    internal const uint LlkhfInjected = 0x10;
    internal const uint LlmhfInjected = 0x01;
    internal const uint InputMouse = 0;
    internal const uint InputKeyboard = 1;
    internal const uint MouseeventfMove = 0x0001;
    internal const uint MouseeventfLeftdown = 0x0002;
    internal const uint MouseeventfLeftup = 0x0004;
    internal const uint MouseeventfRightdown = 0x0008;
    internal const uint MouseeventfRightup = 0x0010;
    internal const uint MouseeventfMiddledown = 0x0020;
    internal const uint MouseeventfMiddleup = 0x0040;
    internal const uint MouseeventfWheel = 0x0800;
    internal const uint MouseeventfAbsolute = 0x8000;
    internal const uint MouseeventfVirtualdesk = 0x4000;
    internal const uint KeyeventfKeyup = 0x0002;
    internal const int SmXvirtualscreen = 76;
    internal const int SmYvirtualscreen = 77;
    internal const int SmCxvirtualscreen = 78;
    internal const int SmCyvirtualscreen = 79;
    internal const uint AutclisExtraInfo = 0x41555443; // "AUTC"

    internal static volatile bool IsPlaying;
    private static readonly HashSet<int> HeldKeys = [];
    private static readonly HashSet<int> HeldMouseButtons = [];

    internal delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [Flags]
    internal enum HotkeyModifiers : uint { Alt = 1, Control = 2, Shift = 4, Win = 8, NoRepeat = 0x4000 }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MsllHookStruct { public Point Pt; public uint MouseData; public uint Flags; public uint Time; public IntPtr DwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KbdllHookStruct { public uint VkCode; public uint ScanCode; public uint Flags; public uint Time; public IntPtr DwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputUnion Union; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyboardInput Keyboard; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int Dx; public int Dy; public uint MouseData; public uint DwFlags; public uint Time; public IntPtr DwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { public ushort WVk; public ushort WScan; public uint DwFlags; public uint Time; public IntPtr DwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)] internal static extern bool RegisterHotKey(IntPtr hWnd, int id, HotkeyModifiers fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll", SetLastError = true)] internal static extern IntPtr SetWindowsHookEx(int idHook, HookProc callback, IntPtr module, uint threadId);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] internal static extern IntPtr GetMessageExtraInfo();
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint period);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, string? name, uint flags, uint access);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetWaitableTimer(IntPtr timer, ref long dueTime, int period, IntPtr completionRoutine, IntPtr argument, bool resume);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
    private const uint CreateWaitableTimerHighResolution = 0x00000002;
    private const uint TimerAllAccess = 0x1F0003;

    [ThreadStatic] private static IntPtr _precisionTimer;

    private static readonly uint CurrentProcessId = (uint)Environment.ProcessId;

    internal static bool IsKeyPhysicallyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    /// <summary>True when the screen point is over a window that belongs to autclis itself.</summary>
    internal static bool IsOwnWindowAt(Point point)
    {
        var window = WindowFromPoint(point);
        if (window == IntPtr.Zero) return false;
        GetWindowThreadProcessId(window, out var processId);
        return processId == CurrentProcessId;
    }

    /// <summary>
    /// Enables precise waits on the current thread while the returned scope is alive. Plain sleeps and
    /// delays are rounded to the ~15.6 ms Windows timer tick, which distorts fast clicks and short
    /// pauses. A high-resolution waitable timer (Windows 10 1803+) avoids that; on older systems it
    /// falls back to raising the global timer resolution to 1 ms.
    /// </summary>
    internal static IDisposable HighResolutionTimer()
    {
        var timer = CreateWaitableTimerExW(IntPtr.Zero, null, CreateWaitableTimerHighResolution, TimerAllAccess);
        var raisedPeriod = timer == IntPtr.Zero;
        if (raisedPeriod) timeBeginPeriod(1);
        _precisionTimer = timer;
        return new TimerScope(timer, raisedPeriod);
    }

    private sealed class TimerScope(IntPtr timer, bool raisedPeriod) : IDisposable
    {
        private int _disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            if (_precisionTimer == timer) _precisionTimer = IntPtr.Zero;
            if (timer != IntPtr.Zero) CloseHandle(timer);
            if (raisedPeriod) timeEndPeriod(1);
        }
    }

    /// <summary>
    /// Blocks the current (dedicated) thread until the stopwatch reaches the target time. Waits in
    /// short slices so cancellation stays responsive, and spins for the last moment for accuracy.
    /// </summary>
    internal static void WaitUntil(Stopwatch clock, double targetMs, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var remaining = targetMs - clock.Elapsed.TotalMilliseconds;
            if (remaining <= 0) return;
            if (remaining > 1.5) PreciseSleep(Math.Min(remaining - 1, 20));
            else Thread.SpinWait(50);
        }
    }

    private static void PreciseSleep(double milliseconds)
    {
        var timer = _precisionTimer;
        if (timer != IntPtr.Zero)
        {
            long dueTime = -(long)(milliseconds * 10_000); // negative = relative, in 100 ns units
            if (SetWaitableTimer(timer, ref dueTime, 0, IntPtr.Zero, IntPtr.Zero, false))
            {
                WaitForSingleObject(timer, 1000);
                return;
            }
        }
        Thread.Sleep((int)milliseconds);
    }

    internal static void Click(bool rightButton)
    {
        SendMouse(rightButton ? MouseeventfRightdown : MouseeventfLeftdown);
        SendMouse(rightButton ? MouseeventfRightup : MouseeventfLeftup);
    }

    internal static void Play(MacroEvent item)
    {
        switch (item.Type)
        {
            case "Move": Move(item.X, item.Y); break;
            case "MouseDown":
                lock (HeldMouseButtons) HeldMouseButtons.Add(item.Data);
                SendMouse(ButtonFlag(item.Data, true));
                break;
            case "MouseUp":
                lock (HeldMouseButtons) HeldMouseButtons.Remove(item.Data);
                SendMouse(ButtonFlag(item.Data, false));
                break;
            case "Wheel": SendMouse(MouseeventfWheel, unchecked((uint)item.Data)); break;
            case "KeyDown":
                lock (HeldKeys) HeldKeys.Add(item.Data);
                SendKey(item.Data, false);
                break;
            case "KeyUp":
                lock (HeldKeys) HeldKeys.Remove(item.Data);
                SendKey(item.Data, true);
                break;
        }
    }

    internal static void ReleaseAllHeldInputs()
    {
        int[] keys;
        lock (HeldKeys)
        {
            keys = [.. HeldKeys];
            HeldKeys.Clear();
        }
        foreach (var key in keys) SendKey(key, true);

        int[] buttons;
        lock (HeldMouseButtons)
        {
            buttons = [.. HeldMouseButtons];
            HeldMouseButtons.Clear();
        }
        foreach (var button in buttons) SendMouse(ButtonFlag(button, false));
    }

    private static uint ButtonFlag(int button, bool down) => button switch
    {
        1 => down ? MouseeventfLeftdown : MouseeventfLeftup,
        2 => down ? MouseeventfRightdown : MouseeventfRightup,
        3 => down ? MouseeventfMiddledown : MouseeventfMiddleup,
        _ => 0
    };

    private static void Move(int x, int y)
    {
        int left = GetSystemMetrics(SmXvirtualscreen), top = GetSystemMetrics(SmYvirtualscreen);
        int width = Math.Max(1, GetSystemMetrics(SmCxvirtualscreen) - 1), height = Math.Max(1, GetSystemMetrics(SmCyvirtualscreen) - 1);
        var input = new Input { Type = InputMouse, Union = new InputUnion { Mouse = new MouseInput { Dx = (int)Math.Round((x - left) * 65535d / width), Dy = (int)Math.Round((y - top) * 65535d / height), DwFlags = MouseeventfMove | MouseeventfAbsolute | MouseeventfVirtualdesk, DwExtraInfo = (IntPtr)AutclisExtraInfo } } };
        SendInput(1, [input], Marshal.SizeOf<Input>());
    }

    private static void SendMouse(uint flags, uint data = 0)
    {
        if (flags == 0) return;
        var input = new Input { Type = InputMouse, Union = new InputUnion { Mouse = new MouseInput { DwFlags = flags, MouseData = data, DwExtraInfo = (IntPtr)AutclisExtraInfo } } };
        SendInput(1, [input], Marshal.SizeOf<Input>());
    }

    private static void SendKey(int virtualKey, bool up)
    {
        var input = new Input { Type = InputKeyboard, Union = new InputUnion { Keyboard = new KeyboardInput { WVk = (ushort)virtualKey, DwFlags = up ? KeyeventfKeyup : 0, DwExtraInfo = (IntPtr)AutclisExtraInfo } } };
        SendInput(1, [input], Marshal.SizeOf<Input>());
    }
}

internal sealed class MacroRecorder : IDisposable
{
    private readonly List<MacroEvent> _events = [];
    private readonly NativeAutomation.HookProc _keyboardHookProc;
    private readonly NativeAutomation.HookProc _mouseHookProc;
    private IntPtr _keyboardHook, _mouseHook;
    private Stopwatch? _clock;
    private long _lastMoveTimestamp;
    private int _lastX = int.MinValue, _lastY = int.MinValue;

    internal bool IsRecording => _clock?.IsRunning == true;

    internal MacroRecorder()
    {
        _keyboardHookProc = KeyboardHook;
        _mouseHookProc = MouseHook;
    }

    internal void Start()
    {
        Stop();
        _events.Clear();
        _lastX = _lastY = int.MinValue;
        _lastMoveTimestamp = 0;
        StopTimestampMs = 0;
        _keyboardHook = NativeAutomation.SetWindowsHookEx(NativeAutomation.WhKeyboardLl, _keyboardHookProc, IntPtr.Zero, 0);
        _mouseHook = NativeAutomation.SetWindowsHookEx(NativeAutomation.WhMouseLl, _mouseHookProc, IntPtr.Zero, 0);
        if (_keyboardHook == IntPtr.Zero || _mouseHook == IntPtr.Zero)
        {
            Stop();
            throw new InvalidOperationException("Windows could not start the recording hooks.");
        }
        _clock = Stopwatch.StartNew();
    }

    /// <summary>Recording time at which the last <see cref="Stop"/> happened.</summary>
    internal long StopTimestampMs { get; private set; }

    internal List<MacroEvent> Stop()
    {
        if (_clock is not null) StopTimestampMs = _clock.ElapsedMilliseconds;
        _clock?.Stop();
        if (_keyboardHook != IntPtr.Zero) NativeAutomation.UnhookWindowsHookEx(_keyboardHook);
        if (_mouseHook != IntPtr.Zero) NativeAutomation.UnhookWindowsHookEx(_mouseHook);
        _keyboardHook = _mouseHook = IntPtr.Zero;
        return [.. _events];
    }

    private long Timestamp => _clock?.ElapsedMilliseconds ?? 0;

    /// <summary>Current recording time, in milliseconds.</summary>
    internal long ElapsedMs => Timestamp;

    private IntPtr KeyboardHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && IsRecording)
        {
            var data = Marshal.PtrToStructure<NativeAutomation.KbdllHookStruct>(lParam);
            if ((data.Flags & NativeAutomation.LlkhfInjected) == 0)
            {
                uint message = unchecked((uint)wParam.ToInt64());
                if (message is NativeAutomation.WmKeyDown or NativeAutomation.WmSysKeyDown) _events.Add(new MacroEvent { Type = "KeyDown", TimestampMs = Timestamp, Data = (int)data.VkCode });
                if (message is NativeAutomation.WmKeyUp or NativeAutomation.WmSysKeyUp) _events.Add(new MacroEvent { Type = "KeyUp", TimestampMs = Timestamp, Data = (int)data.VkCode });
            }
        }
        return NativeAutomation.CallNextHookEx(_keyboardHook, code, wParam, lParam);
    }

    private IntPtr MouseHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && IsRecording)
        {
            var data = Marshal.PtrToStructure<NativeAutomation.MsllHookStruct>(lParam);
            // Skip injected input and anything aimed at autclis itself (e.g. clicking its Stop button),
            // so the behavior never replays clicks on the app's own controls.
            if ((data.Flags & NativeAutomation.LlmhfInjected) == 0 && !NativeAutomation.IsOwnWindowAt(data.Pt))
            {
                uint message = unchecked((uint)wParam.ToInt64());
                long timestamp = Timestamp;
                if (message == NativeAutomation.WmMouseMove && (data.Pt.X != _lastX || data.Pt.Y != _lastY) && timestamp - _lastMoveTimestamp >= 10)
                {
                    _events.Add(new MacroEvent { Type = "Move", TimestampMs = timestamp, X = data.Pt.X, Y = data.Pt.Y });
                    _lastX = data.Pt.X; _lastY = data.Pt.Y; _lastMoveTimestamp = timestamp;
                }
                int button = message is NativeAutomation.WmLButtonDown or NativeAutomation.WmLButtonUp ? 1 : message is NativeAutomation.WmRButtonDown or NativeAutomation.WmRButtonUp ? 2 : 3;
                if (message is NativeAutomation.WmLButtonDown or NativeAutomation.WmRButtonDown or NativeAutomation.WmMButtonDown) _events.Add(new MacroEvent { Type = "MouseDown", TimestampMs = timestamp, Data = button });
                if (message is NativeAutomation.WmLButtonUp or NativeAutomation.WmRButtonUp or NativeAutomation.WmMButtonUp) _events.Add(new MacroEvent { Type = "MouseUp", TimestampMs = timestamp, Data = button });
                if (message == NativeAutomation.WmMouseWheel) _events.Add(new MacroEvent { Type = "Wheel", TimestampMs = timestamp, Data = unchecked((short)(data.MouseData >> 16)) });
            }
        }
        return NativeAutomation.CallNextHookEx(_mouseHook, code, wParam, lParam);
    }

    public void Dispose() => Stop();
}
