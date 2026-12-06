using Microsoft.Win32;
using TypeFlow.Core.Models;

namespace TypeFlow.App.UI;

internal static partial class StudioTheme
{
    public static bool IsDark { get; private set; }

    // Keep a reverse lookup for colors assigned to existing WinForms controls.
    // This lets open pages keep their focus, text, selection, and scroll position.
    private static readonly Dictionary<int, Color> ToDark = [];
    private static readonly Dictionary<int, Color> ToLight = [];

    private readonly record struct Tone(Color Light, Color Dark)
    {
        public Color Current => IsDark ? Dark : Light;
    }

    private static Tone Pair(int lightRgb, int darkRgb)
    {
        var light = Color.FromArgb(unchecked((int)0xff000000) | lightRgb);
        var dark = Color.FromArgb(unchecked((int)0xff000000) | darkRgb);
        ToDark.Add(light.ToArgb(), dark);
        ToLight.Add(dark.ToArgb(), light);
        return new Tone(light, dark);
    }

    private static readonly Tone BgTone = Pair(0xF4F7FC, 0x070B12);
    private static readonly Tone SidebarBgTone = Pair(0xEAF0F9, 0x0B101B);
    private static readonly Tone CardBgTone = Pair(0xFFFFFF, 0x111827);
    private static readonly Tone CardTopTone = Pair(0xF0F5FE, 0x162033);
    private static readonly Tone CardSelectedBgTone = Pair(0xE2ECFF, 0x182B4B);
    private static readonly Tone SubtleSurfaceTone = Pair(0xE3EAF6, 0x1B2436);
    private static readonly Tone InputBgTone = Pair(0xF8FAFE, 0x0B111C);
    private static readonly Tone InkTone = Pair(0x0F172A, 0xF3F7FF);
    private static readonly Tone Ink2Tone = Pair(0x3E4F69, 0xB8C5DB);
    private static readonly Tone Ink3Tone = Pair(0x5E708B, 0x8394B0);
    private static readonly Tone AccentTone = Pair(0x1D63F0, 0x589BFF);
    private static readonly Tone AccentDeepTone = Pair(0x164EC4, 0x3B82F6);
    private static readonly Tone AccentHoverTone = Pair(0x2F74FF, 0x78B0FF);
    private static readonly Tone AccentSoftTone = Pair(0xDBE7FF, 0x142646);
    private static readonly Tone AccentCyanTone = Pair(0x0284C7, 0x38BDF8);
    private static readonly Tone LineTone = Pair(0xD4DFEE, 0x222E44);
    private static readonly Tone LineHoverTone = Pair(0x8AA4CC, 0x3B527A);
    private static readonly Tone TrackOffTone = Pair(0xCBD6E6, 0x2B374E);
    private static readonly Tone MeterTrackTone = Pair(0xDAE3F0, 0x1E293D);
    private static readonly Tone WarnTone = Pair(0x9A5B13, 0xF4C57A);
    private static readonly Tone DangerTone = Pair(0xC2333D, 0xF88D93);
    private static readonly Tone DangerSoftTone = Pair(0xFDECEE, 0x3A1E24);

    public static Color Bg => BgTone.Current;
    public static Color SidebarBg => SidebarBgTone.Current;
    public static Color CardBg => CardBgTone.Current;
    public static Color CardTop => CardTopTone.Current;
    public static Color CardSelectedBg => CardSelectedBgTone.Current;
    public static Color SubtleSurface => SubtleSurfaceTone.Current;
    public static Color InputBg => InputBgTone.Current;
    public static Color Ink => InkTone.Current;
    public static Color Ink2 => Ink2Tone.Current;
    public static Color Ink3 => Ink3Tone.Current;
    public static Color Accent => AccentTone.Current;
    public static Color AccentDeep => AccentDeepTone.Current;
    public static Color AccentHover => AccentHoverTone.Current;
    public static Color AccentSoft => AccentSoftTone.Current;
    public static Color AccentCyan => AccentCyanTone.Current;
    public static Color Line => LineTone.Current;
    public static Color LineHover => LineHoverTone.Current;
    public static Color TrackOff => TrackOffTone.Current;
    public static Color MeterTrack => MeterTrackTone.Current;
    public static Color Warn => WarnTone.Current;
    public static Color Danger => DangerTone.Current;
    public static Color DangerSoft => DangerSoftTone.Current;

    public static Color OnAccent => IsDark ? Color.FromArgb(6, 10, 18) : Color.White;
    public static Color Success => AccentCyan;
    public static Color ElectricGlow => IsDark ? Color.FromArgb(56, 189, 248) : Color.FromArgb(37, 99, 235);

    private static readonly Tone BannerTone = Pair(0x0D1B36, 0x0D1424);
    public static Color PillBg => BannerTone.Current;
    public static Color PillText => IsDark ? Ink : Color.FromArgb(248, 250, 255);
    public static Color WaveAccent => IsDark ? Color.FromArgb(79, 172, 254) : Color.FromArgb(116, 178, 255);
    public static Color KeycapFill => IsDark ? SubtleSurface : Color.FromArgb(26, 48, 84);
    public static Color KeycapBorder => IsDark ? LineHover : Color.FromArgb(79, 118, 178);
    public static Color BannerHint => IsDark ? Ink2 : Color.FromArgb(209, 224, 247);

    public static bool ApplyPreference(ThemePreference preference)
    {
        bool dark = preference switch
        {
            ThemePreference.Light => false,
            ThemePreference.Dark => true,
            _ => WindowsUsesDarkApps()
        };
        if (dark == IsDark) return false;
        IsDark = dark;
        InvalidateBackdropCache();
        return true;
    }

    private static bool WindowsUsesDarkApps()
    {
        try
        {
            return Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return false;
        }
    }

    public static void RefreshColors(Control control)
    {
        var colors = IsDark ? ToDark : ToLight;
        if (colors.TryGetValue(control.BackColor.ToArgb(), out var background)) control.BackColor = background;
        if (colors.TryGetValue(control.ForeColor.ToArgb(), out var foreground)) control.ForeColor = foreground;
        if (control is StudioCard card)
        {
            if (colors.TryGetValue(card.FillColor.ToArgb(), out var fill)) card.FillColor = fill;
            if (colors.TryGetValue(card.BorderColor.ToArgb(), out var border)) card.BorderColor = border;
        }
        if (control is StudioDropdown dropdown) dropdown.RefreshMenuColors();
        if (control is Form form) ApplyWindowChrome(form);
        if (control.IsHandleCreated && control is TextBox or ListView or StudioScrollPanel) ApplyScrollbars(control);
        foreach (Control child in control.Controls) RefreshColors(child);
        control.Invalidate(control is ListView);
    }
}
