namespace TypeFlow.Core.Models;

/// <summary>A simultaneous combination of Windows virtual keys. An empty combination is disabled.</summary>
public sealed class KeyboardShortcut
{
    // Windows has separate left/right Win keys but no generic Win virtual key.
    public const int EitherWin = 256;
    public IReadOnlyList<int> Keys { get; }
    public bool Enabled => Keys.Count != 0;

    public KeyboardShortcut(IEnumerable<int> keys)
    {
        Keys = Array.AsReadOnly(keys.Where(key => key is >= 8 and <= 254 or EitherWin)
            .Distinct().OrderBy(key => ModifierFamily(key) switch
            {
                0x11 => 0, 0x12 => 1, 0x10 => 2, EitherWin => 3, _ => 4
            }).ThenBy(key => key).ToArray());
    }

    public static KeyboardShortcut FromPreset(HotkeyPreset preset) => new(preset switch
    {
        HotkeyPreset.CtrlWin => [0x11, EitherWin],
        HotkeyPreset.RightAlt => [0xA5],
        HotkeyPreset.RightCtrl => [0xA3],
        HotkeyPreset.CtrlSpace => [0x11, 0x20],
        HotkeyPreset.F8 => [0x77],
        HotkeyPreset.F9 => [0x78],
        HotkeyPreset.CtrlShiftSpace => [0x11, 0x10, 0x20],
        HotkeyPreset.CtrlAltSpace => [0x11, 0x12, 0x20],
        _ => []
    });

    public static KeyboardShortcut FromRecorded(IReadOnlySet<int> physicalKeys)
    {
        // A single modifier can be side-specific. In chords, either side works
        // unless both sides were deliberately pressed together.
        if (physicalKeys.Count < 2) return new(physicalKeys);
        return new(physicalKeys.Select(key =>
        {
            int family = ModifierFamily(key);
            return family != key && physicalKeys.Count(k => ModifierFamily(k) == family) == 1 ? family : key;
        }));
    }

    public bool SameAs(KeyboardShortcut other) => Keys.SequenceEqual(other.Keys);

    private static int ModifierFamily(int key) => key switch
    {
        0xA0 or 0xA1 => 0x10,
        0xA2 or 0xA3 => 0x11,
        0xA4 or 0xA5 => 0x12,
        0x5B or 0x5C => EitherWin,
        _ => key
    };

    internal bool IsHeld(HashSet<int> down)
    {
        if (!Enabled) return false;
        foreach (int key in Keys)
        {
            bool held = key switch
            {
                0x10 => down.Contains(0xA0) || down.Contains(0xA1) || down.Contains(0x10),
                0x11 => down.Contains(0xA2) || down.Contains(0xA3) || down.Contains(0x11),
                0x12 => down.Contains(0xA4) || down.Contains(0xA5) || down.Contains(0x12),
                EitherWin => down.Contains(0x5B) || down.Contains(0x5C),
                _ => down.Contains(key)
            };
            if (!held) return false;
        }
        return true;
    }

    internal bool Matches(HashSet<int> down)
    {
        if (!IsHeld(down)) return false;
        foreach (int key in down)
            if (!Keys.Contains(key) && !Keys.Contains(ModifierFamily(key))) return false;
        return true;
    }
}
