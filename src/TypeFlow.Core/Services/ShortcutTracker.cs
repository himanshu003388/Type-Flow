using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

public enum ShortcutAction { None, StartHold, ReleaseHold, Toggle }

public readonly record struct ShortcutKeyResult(ShortcutAction Action, bool Suppress, bool MaskMenu, bool Changed);

/// <summary>Tracks physical transitions, independently of key repeat and elapsed time.</summary>
public sealed class ShortcutTracker
{
    private readonly HashSet<int> _down = [];
    private readonly HashSet<int> _suppressed = [];
    private readonly HashSet<int> _menuKeys = [];
    private KeyboardShortcut _hold = KeyboardShortcut.FromPreset(HotkeyPreset.CtrlWin);
    private KeyboardShortcut _toggle = KeyboardShortcut.FromPreset(HotkeyPreset.CtrlShiftSpace);
    private bool _holding;
    private bool _toggleDown;

    public bool Configure(KeyboardShortcut hold, KeyboardShortcut toggle)
    {
        if (_hold.SameAs(hold) && _toggle.SameAs(toggle)) return false;
        _hold = hold;
        _toggle = toggle;
        return ResetActivation();
    }

    public bool ResetActivation()
    {
        bool release = _holding;
        _holding = _toggleDown = false;
        _down.Clear();
        _suppressed.Clear();
        _menuKeys.Clear();
        return release;
    }

    /// <summary>
    /// Removes keys whose physical release event was missed (e.g., UAC/elevated window or lock screen),
    /// returning true if an active hold session had to be released cleanly.
    /// </summary>
    public bool PruneStaleKeys(Func<int, bool> isPhysicallyDown)
    {
        if (_down.Count == 0) return false;
        List<int>? stale = null;
        foreach (int key in _down)
        {
            if (!isPhysicallyDown(key))
            {
                (stale ??= []).Add(key);
            }
        }

        if (stale is null) return false;
        foreach (int key in stale)
        {
            _down.Remove(key);
            _suppressed.Remove(key);
            _menuKeys.Remove(key);
        }

        bool release = _holding && !_hold.IsHeld(_down);
        if (release) _holding = false;
        if (_toggleDown && !_toggle.IsHeld(_down)) _toggleDown = false;
        return release;
    }

    public ShortcutKeyResult Process(int key, bool down, bool paused = false, bool capturing = false)
    {
        if (!down)
        {
            bool changed = _down.Remove(key);
            bool release = _holding && !_hold.IsHeld(_down);
            if (release) _holding = false;
            if (_toggleDown && !_toggle.IsHeld(_down)) _toggleDown = false;
            return new(release ? ShortcutAction.ReleaseHold : ShortcutAction.None,
                _suppressed.Remove(key), _menuKeys.Remove(key), changed);
        }

        if (!_down.Add(key)) return new(ShortcutAction.None, _suppressed.Contains(key), false, false);
        var action = ShortcutAction.None;
        if (!paused && !capturing && !_holding && !_toggleDown)
        {
            if (_hold.Matches(_down))
            {
                _holding = true;
                action = ShortcutAction.StartHold;
            }
            else if (_toggle.Matches(_down))
            {
                _toggleDown = true;
                action = ShortcutAction.Toggle;
            }
        }

        bool suppress = capturing || action != ShortcutAction.None;
        if (suppress) _suppressed.Add(key);
        bool maskNow = false;
        if (action != ShortcutAction.None)
        {
            // A Win/Alt prefix may already have reached the foreground window; mask it right away
            // and again when released so Start Menu / app menu bars never steal focus.
            foreach (int prefix in _down)
            {
                if ((prefix is 0x5B or 0x5C or 0xA4 or 0xA5) && !_suppressed.Contains(prefix))
                {
                    _menuKeys.Add(prefix);
                    maskNow = true;
                }
            }
        }
        return new(action, suppress, maskNow, true);
    }
}
