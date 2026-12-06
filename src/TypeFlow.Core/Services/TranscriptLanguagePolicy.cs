using System.Runtime.InteropServices;
using System.Text;
using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

internal static partial class TranscriptLanguagePolicy
{
    internal static bool IsScriptCompatible(string? text, string? language)
    {
        bool mixed = AppSettings.IsHinglishMode(language);
        if ((!mixed && !string.Equals(language?.Trim(), "en", StringComparison.OrdinalIgnoreCase)) ||
            string.IsNullOrEmpty(text) || Ascii.IsValid(text))
            return true;

        // Check letters only. Digits, emoji, currency and combining accents can
        // appear in either language. Windows supplies the Unicode script data.
        var letters = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsLetter(rune)) letters.Append(rune);
        }

        // GetStringScripts sorts the four-letter script codes, each followed by
        // a semicolon. More than two scripts cannot match either mode.
        Span<char> scripts = stackalloc char[11];
        int length = GetStringScripts(0, letters.ToString(), letters.Length, scripts, scripts.Length);
        if (length == 0) return false;
        var codes = scripts[..(length - 1)];
        return codes is "" or "Latn;" || mixed && codes is "Deva;" or "Deva;Latn;";
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetStringScripts(uint flags, string text, int textLength, Span<char> scripts, int capacity);
}
