using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

public interface IAppContextDetector
{
    ActiveWindowContext CaptureForegroundContext();
}

public sealed partial class WindowsAppContextDetector : IAppContextDetector
{
    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowText(nint hWnd, StringBuilder lpString, int nMaxCount);

    public ActiveWindowContext CaptureForegroundContext()
    {
        try
        {
            nint hwnd = GetForegroundWindow();
            if (hwnd == 0)
            {
                return ActiveWindowContext.Empty;
            }

            var sb = new StringBuilder(256);
            _ = GetWindowText(hwnd, sb, sb.Capacity);
            string title = sb.ToString();

            _ = GetWindowThreadProcessId(hwnd, out uint pid);
            string processName = string.Empty;
            if (pid != 0)
            {
                try
                {
                    using var proc = Process.GetProcessById((int)pid);
                    processName = proc.ProcessName;
                }
                catch
                {
                    processName = string.Empty;
                }
            }

            return new ActiveWindowContext(
                processName,
                title,
                ActiveWindowContext.Classify(processName, title)) { WindowHandle = hwnd };
        }
        catch
        {
            return ActiveWindowContext.Empty;
        }
    }
}
