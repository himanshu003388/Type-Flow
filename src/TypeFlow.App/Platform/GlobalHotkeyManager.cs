using System.Diagnostics;
using System.Runtime.InteropServices;
using TypeFlow.Core.Models;
using TypeFlow.Core.Services;

namespace TypeFlow.App.Platform;

public sealed class GlobalHotkeyManager : IDisposable
{
    private readonly SynchronizationContext _uiContext;
    private readonly Win32Native.LowLevelKeyboardProc _hookProc;
    private readonly ShortcutTracker _tracker = new();
    private readonly HashSet<int> _recordedKeys = [];
    private readonly Lock _trackerLock = new();

    private Thread? _hookThread;
    private uint _hookThreadId;
    private nint _hookHandle;
    private nint _captureWindow;
    private Action<KeyboardShortcut, bool>? _captureCallback;
    private bool _captureComplete;
    private volatile bool _isPaused;
    private volatile bool _disposed;

    public event Action? HoldStarted;
    public event Action? HoldReleased;
    public event Action? ToggleTriggered;

    public bool IsPaused
    {
        get => _isPaused;
        set
        {
            _isPaused = value;
            if (value)
            {
                bool release;
                lock (_trackerLock)
                {
                    release = _tracker.ResetActivation();
                }
                if (release) Post(ShortcutAction.ReleaseHold);
            }
        }
    }

    public GlobalHotkeyManager(SynchronizationContext uiContext)
    {
        _uiContext = uiContext;
        _hookProc = HookCallback;
    }

    public void UpdateHotkeys(KeyboardShortcut hold, KeyboardShortcut toggle)
    {
        bool release;
        lock (_trackerLock)
        {
            release = _tracker.Configure(hold, toggle);
        }
        if (release) Post(ShortcutAction.ReleaseHold);
    }

    public void BeginCapture(nint window, Action<KeyboardShortcut, bool> callback)
    {
        bool release;
        lock (_trackerLock)
        {
            release = _tracker.ResetActivation();
            _recordedKeys.Clear();
            _captureComplete = false;
            _captureWindow = window;
            _captureCallback = callback;
        }
        if (release) Post(ShortcutAction.ReleaseHold);
    }

    public void EndCapture()
    {
        lock (_trackerLock)
        {
            _captureCallback = null;
            _captureWindow = 0;
            _recordedKeys.Clear();
        }
    }

    /// <summary>
    /// Installs the low-level keyboard hook on a dedicated message-loop thread so UI painting
    /// or clipboard operations never trigger Windows' 300ms LowLevelHooksTimeout and stick keys.
    /// </summary>
    public bool Install()
    {
        if (_disposed) return false;
        if (_hookHandle != 0) return true;

        using var ready = new ManualResetEventSlim(false);
        bool installed = false;

        var thread = new Thread(() =>
        {
            Win32Native.PeekMessage(out _, 0, 0, 0, 0);
            _hookThreadId = Win32Native.GetCurrentThreadId();

            using var curProcess = Process.GetCurrentProcess();
            using var curModule = curProcess.MainModule;
            nint modHandle = Win32Native.GetModuleHandle(curModule?.ModuleName);
            _hookHandle = Win32Native.SetWindowsHookEx(Win32Native.WH_KEYBOARD_LL, _hookProc, modHandle, 0);
            installed = _hookHandle != 0;
            ready.Set();

            if (!installed)
            {
                _hookThreadId = 0;
                return;
            }

            try
            {
                while (Win32Native.GetMessage(out var msg, 0, 0, 0) > 0)
                {
                    Win32Native.TranslateMessage(ref msg);
                    Win32Native.DispatchMessage(ref msg);
                }
            }
            finally
            {
                if (_hookHandle != 0)
                {
                    Win32Native.UnhookWindowsHookEx(_hookHandle);
                    _hookHandle = 0;
                }
                _hookThreadId = 0;
            }
        })
        {
            IsBackground = true,
            Name = "TypeFlow.HotkeyHook",
            Priority = ThreadPriority.AboveNormal
        };

        _hookThread = thread;
        thread.Start();
        ready.Wait();
        return installed;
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
                ShortcutKeyResult result;
                bool prunedRelease = false;
                bool capturing;

                lock (_trackerLock)
                {
                    if (down && !_tracker.IsKeyDown(key))
                    {
                        prunedRelease = _tracker.PruneStaleKeys(vk => Win32Native.IsKeyDownAsync(vk));
                    }

                    capturing = _captureCallback != null && Win32Native.GetForegroundWindow() == _captureWindow;
                    result = _tracker.Process(key, down, _isPaused, capturing);
                    if (capturing && result.Changed && !_captureComplete)
                    {
                        RecordTransitionLocked(key, down);
                    }
                }

                if (prunedRelease) Post(ShortcutAction.ReleaseHold);
                if (result.Action != ShortcutAction.None) Post(result.Action);
                if (result.MaskMenu) InjectMenuMaskTap();
                if (result.Suppress) return 1;
            }
        }
        return Win32Native.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private void RecordTransitionLocked(int key, bool down)
    {
        if (down) _recordedKeys.Add(key);
        else if (!_recordedKeys.Contains(key)) return; // Ignore release of the key that opened the editor.
        _captureComplete = !down;
        var shortcut = KeyboardShortcut.FromRecorded(_recordedKeys);
        var callback = _captureCallback;
        _uiContext.Post(_ =>
        {
            lock (_trackerLock)
            {
                if (_captureCallback != callback) return;
            }
            callback?.Invoke(shortcut, !down);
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
        _disposed = true;
        EndCapture();
        uint threadId = _hookThreadId;
        if (threadId != 0)
        {
            _ = Win32Native.PostThreadMessage(threadId, Win32Native.WM_QUIT, 0, 0);
            _hookThread?.Join(500);
        }
    }
}
