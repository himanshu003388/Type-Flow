using System.IO;
using TypeFlow.Core.Services;
using Microsoft.Win32;

namespace TypeFlow.App.Platform;

public static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Type Flow";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = enabled ? Registry.CurrentUser.CreateSubKey(RunKeyPath)
                : Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                return;
            }

            if (enabled)
            {
                string? command = BuildRunCommand(ResolveExecutablePath());
                if (!string.IsNullOrWhiteSpace(command))
                {
                    key.SetValue(ValueName, command);
                }
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
        }
    }

    public static string? BuildRunCommand(string? executablePath)
        => AppPaths.BuildStartupRunCommand(executablePath);

    private static string? ResolveExecutablePath()
    {
        string? procPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(procPath) &&
            !Path.GetFileName(procPath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(procPath))
        {
            return procPath;
        }

        string siblingExe = Path.Combine(AppContext.BaseDirectory, "Type Flow.exe");
        return File.Exists(siblingExe) ? siblingExe : procPath;
    }
}
