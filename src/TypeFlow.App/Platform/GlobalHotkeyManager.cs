using System.Diagnostics;
using TypeFlow.Core.Services;
using System.Runtime.InteropServices;
using TypeFlow.Core.Models;

namespace TypeFlow.App.Platform;

public sealed class GlobalHotkeyManager : IDisposable
{
    private readonly SynchronizationContext _uiContext;
    private readonly Win32Native.LowLevelKeyboardProc _hookProc;
    private readonly ShortcutTracker _tracker = new();
    private readonly HashSet<int> _recordedKeys = [];
    private nint _hookHandle;
    private nint _captureWindow;
    private Action<KeyboardShortcut, bool>? _captureCallback;
    private bool _captureComplete;
    private bool _isPaused;

    public event Action? HoldStarted;
    public event Action? HoldReleased;
    public event Action? ToggleTriggered;

    public bool IsPaused
    {
        get => _isPaused;
        set
        {
            _isPaused = value;
            if (value && _tracker.ResetActivation()) Post(ShortcutAction.ReleaseHold);
        }
    }

    public GlobalHotkeyManager(SynchronizationContext uiContext)
    {
        _uiContext = uiContext;
        _hookProc = HookCallback;
    }

    public void UpdateHotkeys(KeyboardShortcut hold, KeyboardShortcut toggle)
    {
        if (_tracker.Configure(hold, toggle)) Post(ShortcutAction.ReleaseHold);
    }

    public void BeginCapture(nint window, Action<KeyboardShortcut, bool> callback)
    {
        if (_tracker.ResetActivation()) Post(ShortcutAction.ReleaseHold);
        _recordedKeys.Clear();
        _captureComplete = false;
        _captureWindow = window;
        _captureCallback = callback;
    }

    public void EndCapture()
    {
        _captureCallback = null;
        _captureWindow = 0;
        _recordedKeys.Clear();
    }

    /// <summary>
    /// Installs the low-level keyboard hook. Returns false when the hook could not be
    /// created, so the app can tell the user instead of silently losing all hotkeys.
    /// </summary>
    public bool Install()
    {
        if (_hookHandle != 0)
        {
            return true;
        }

        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        nint modHandle = Win32Native.GetModuleHandle(curModule?.ModuleName);
        _hookHandle = Win32Native.SetWindowsHookEx(Win32Native.WH_KEYBOARD_LL, _hookProc, modHandle, 0);
        return _hookHandle != 0;
    }

    public bool IsInstalled => _hookHandle != 0;

    private nint HookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var kb = Marshal.PtrToStructure<Win32Native.KBDLLHOOKSTRUCT>(lParam);
            const uint injected = 0x10;
            int msg = (int)wParam;
            bool down = msg is Win32Native.WM_KEYDOWN or Win32Native.WM_SYSKEYDOWN;
            if ((kb.flags & injected) == 0 && (down || msg is Win32Native.WM_KEYUP or Win32Native.WM_SYSKEYUP))
            {
                int key = (int)kb.vkCode;
                bool capturing = _captureCallback != null && Win32Native.GetForegroundWindow() == _captureWindow;
                var result = _tracker.Process(key, down, _isPaused, capturing);
                if (capturing && result.Changed && !_captureComplete)
                    RecordTransition(key, down);
                if (result.Action != ShortcutAction.None) Post(result.Action);
                if (result.MaskMenu) InjectMenuMaskTap();
                if (result.Suppress) return 1;
            }
        }
        return Win32Native.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private void RecordTransition(int key, bool down)
    {
        if (down) _recordedKeys.Add(key);
        else if (!_recordedKeys.Contains(key)) return; // Ignore release of the key that opened the editor.
        _captureComplete = !down;
        var shortcut = KeyboardShortcut.FromRecorded(_recordedKeys);
        var callback = _captureCallback;
        _uiContext.Post(_ =>
        {
            if (_captureCallback == callback) callback?.Invoke(shortcut, !down);
        }, null);
    }

    private void Post(ShortcutAction action) => _uiContext.Post(_ =>
    {
        switch (action)
        {
            case ShortcutAction.StartHold: HoldStarted?.Invoke(); break;
            case ShortcutAction.ReleaseHold: HoldReleased?.Invoke(); break;
            case ShortcutAction.Toggle: ToggleTriggered?.Invoke(); break;
        }
    }, null);

    private static void InjectMenuMaskTap()
    {
        var inputs = new Win32Native.INPUT[2];
        inputs[0].type = Win32Native.INPUT_KEYBOARD;
        inputs[0].u.ki = new Win32Native.KEYBDINPUT { wVk = Win32Native.VK_MENU_MASK };
        inputs[1].type = Win32Native.INPUT_KEYBOARD;
        inputs[1].u.ki = new Win32Native.KEYBDINPUT { wVk = Win32Native.VK_MENU_MASK, dwFlags = Win32Native.KEYEVENTF_KEYUP };
        _ = Win32Native.SendInput(2, inputs, Marshal.SizeOf<Win32Native.INPUT>());
    }

    public void Dispose()
    {
        EndCapture();
        if (_hookHandle != 0)
        {
            Win32Native.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = 0;
        }
    }
}
