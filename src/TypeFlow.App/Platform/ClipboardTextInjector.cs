using System.Runtime.InteropServices;
using TypeFlow.Core.Models;
using TypeFlow.Core.Services;

namespace TypeFlow.App.Platform;

public sealed class ClipboardTextInjector : ITextInjector
{
    private readonly Control _staInvoker;

    public ClipboardTextInjector(Control staInvoker)
    {
        _staInvoker = staInvoker;
    }

    public Task<bool> InjectTextAsync(string text, AppSettings settings, CancellationToken cancellationToken = default)
        => InjectIntoWindowAsync(text, settings, Win32Native.GetForegroundWindow(), cancellationToken);

    public async Task<bool> InjectIntoWindowAsync(string text, AppSettings settings, nint window, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(text)) return true;
        if (window == 0 || !await WaitForModifierReleaseAsync(cancellationToken).ConfigureAwait(false))
            return false;

        cancellationToken.ThrowIfCancellationRequested();
        if (Win32Native.GetForegroundWindow() != window) return false;
        if (settings.PasteMode == PasteMode.UnicodeTyping) return await SendUnicodeTextAsync(text, window, cancellationToken).ConfigureAwait(false);

        DataObject? previousClipboard = null;
        bool preserveBinaryClipboard = false;
        uint ownedSequence = 0;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            bool copied = await InvokeOnStaAsync(() =>
            {
                if (Win32Native.GetForegroundWindow() != window) return false;
                try
                {
                    if (settings.RestoreClipboardAfterPaste &&
                        !TrySnapshotClipboard(out previousClipboard, out preserveBinaryClipboard))
                    {
                        return false;
                    }
                    Clipboard.SetDataObject(text, copy: true, retryTimes: 0, retryDelay: 0);
                    ownedSequence = Win32Native.GetClipboardSequenceNumber();
                    return true;
                }
                catch (ExternalException)
                {
                    return false;
                }
            }).ConfigureAwait(false);

            if (copied) break;
            if (preserveBinaryClipboard)
                return await SendUnicodeTextAsync(text, window, cancellationToken).ConfigureAwait(false);
            if (attempt == 4) return false;
            await Task.Delay(35, cancellationToken).ConfigureAwait(false);
        }

        bool pasted = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            pasted = Win32Native.GetForegroundWindow() == window &&
                     Win32Native.GetClipboardSequenceNumber() == ownedSequence && SendCtrlV();
            return pasted;
        }
        finally
        {
            if (settings.RestoreClipboardAfterPaste)
            {
                if (pasted) await Task.Delay(100).ConfigureAwait(false);
                await InvokeOnStaAsync(() =>
                {
                    if (Win32Native.GetClipboardSequenceNumber() != ownedSequence) return false;
                    try
                    {
                        if (previousClipboard is null) Clipboard.Clear();
                        else Clipboard.SetDataObject(previousClipboard, copy: true, retryTimes: 1, retryDelay: 15);
                        return true;
                    }
                    catch (ExternalException)
                    {
                        return false;
                    }
                }).ConfigureAwait(false);
            }
        }
    }

    private static bool TrySnapshotClipboard(out DataObject? snapshot, out bool isBinaryNonText)
    {
        snapshot = null;
        isBinaryNonText = false;

        var data = Clipboard.GetDataObject();
        var formats = data?.GetFormats(autoConvert: false) ?? [];
        if (formats.Length == 0 || data is null)
        {
            return true;
        }

        // Preserve non-text payloads (files, images, audio) untouched rather than serializing large blobs.
        foreach (string fmt in formats)
        {
            if (fmt is "FileDrop" or "Bitmap" or "System.Drawing.Bitmap" or "DeviceIndependentBitmap"
                or "PNG" or "EnhancedMetafile" or "MetaFilePict" or "WaveAudio" or "Tiff" or "Riff")
            {
                isBinaryNonText = true;
                return false;
            }
        }

        // Snapshot text & rich markup formats (HTML, RTF, VS Code/Chromium metadata) so Ctrl+V can
        // paste the dictated sentence instantaneously and then restore the original clipboard cleanly.
        var clone = new DataObject();
        bool anyCopied = false;
        foreach (string fmt in formats)
        {
            if (fmt is "Locale" or "OEMText") continue;
            try
            {
                object? val = data.GetData(fmt, autoConvert: false);
                if (val is string s)
                {
                    clone.SetData(fmt, s);
                    anyCopied = true;
                }
                else if (val is byte[] bytes)
                {
                    clone.SetData(fmt, (byte[])bytes.Clone());
                    anyCopied = true;
                }
                else if (val is MemoryStream ms)
                {
                    clone.SetData(fmt, new MemoryStream(ms.ToArray()));
                    anyCopied = true;
                }
            }
            catch
            {
                // Skip non-clonable delay-rendered format cleanly
            }
        }

        if (!anyCopied)
        {
            string plain = Clipboard.GetText();
            if (!string.IsNullOrEmpty(plain))
            {
                clone.SetText(plain);
                anyCopied = true;
            }
        }

        snapshot = anyCopied ? clone : null;
        return true;
    }

    private async Task<T> InvokeOnStaAsync<T>(Func<T> action)
    {
        if (!_staInvoker.InvokeRequired)
        {
            return action();
        }

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _staInvoker.BeginInvoke(() =>
        {
            try
            {
                tcs.TrySetResult(action());
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });

        return await tcs.Task.ConfigureAwait(false);
    }

    private static async Task<bool> WaitForModifierReleaseAsync(CancellationToken ct)
    {
        // Wait up to ~1.5s for the user to let go of the hotkey modifiers. Pasting while
        // Win is still down turns Ctrl+V into Win+V (clipboard history) on Windows.
        var deadline = DateTime.UtcNow.AddMilliseconds(1500);
        while (DateTime.UtcNow < deadline)
        {
            bool anyHeld =
                Win32Native.IsKeyDownAsync(Win32Native.VK_LWIN) ||
                Win32Native.IsKeyDownAsync(Win32Native.VK_RWIN) ||
                Win32Native.IsKeyDownAsync(Win32Native.VK_MENU) ||
                Win32Native.IsKeyDownAsync(Win32Native.VK_CONTROL) ||
                Win32Native.IsKeyDownAsync(Win32Native.VK_SHIFT);

            if (!anyHeld)
            {
                return true;
            }

            await Task.Delay(12, ct).ConfigureAwait(false);
        }

        return false;
    }

    private static bool SendCtrlV()
    {
        var inputs = new Win32Native.INPUT[4];

        inputs[0] = MakeVkInput(Win32Native.VK_LCONTROL, keyUp: false);
        inputs[1] = MakeVkInput(Win32Native.VK_V, keyUp: false);
        inputs[2] = MakeVkInput(Win32Native.VK_V, keyUp: true);
        inputs[3] = MakeVkInput(Win32Native.VK_LCONTROL, keyUp: true);

        uint sent = Win32Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32Native.INPUT>());
        return sent == inputs.Length;
    }

    private static async Task<bool> SendUnicodeTextAsync(string text, nint window, CancellationToken cancellationToken)
    {
        const int charsPerBatch = 48;
        int size = Marshal.SizeOf<Win32Native.INPUT>();
        var batch = new List<Win32Native.INPUT>(charsPerBatch * 2);

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            if (ch == '\n') ch = '\r';

            var down = MakeVkInput(0, keyUp: false);
            down.u.ki.dwFlags |= Win32Native.KEYEVENTF_UNICODE;
            down.u.ki.wScan = ch;

            var up = MakeVkInput(0, keyUp: true);
            up.u.ki.dwFlags |= Win32Native.KEYEVENTF_UNICODE;
            up.u.ki.wScan = ch;

            batch.Add(down);
            batch.Add(up);

            if (batch.Count >= charsPerBatch * 2 || i == text.Length - 1)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Win32Native.GetForegroundWindow() != window) return false;
                var arr = batch.ToArray();
                if (Win32Native.SendInput((uint)arr.Length, arr, size) != arr.Length) return false;
                batch.Clear();
                if (i < text.Length - 1)
                {
                    await Task.Delay(8, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        return true;
    }

    private static Win32Native.INPUT MakeVkInput(ushort vk, bool keyUp)
    {
        return new Win32Native.INPUT
        {
            type = Win32Native.INPUT_KEYBOARD,
            u = new Win32Native.INPUTUNION
            {
                ki = new Win32Native.KEYBDINPUT
                {
                    wVk = vk,
                    wScan = 0,
                    dwFlags = keyUp ? Win32Native.KEYEVENTF_KEYUP : 0
                }
            }
        };
    }
}
