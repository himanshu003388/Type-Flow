using System.IO;

namespace TypeFlow.Core.Services;

public sealed class AppPaths
{
    public string DataDirectory { get; }
    public string ConfigFilePath { get; }
    public string HistoryFilePath { get; }
    public string ModelsDirectory { get; }

    public AppPaths(string? baseDirectory = null)
    {
        DataDirectory = string.IsNullOrWhiteSpace(baseDirectory)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Type Flow")
            : baseDirectory;

        ConfigFilePath = Path.Combine(DataDirectory, "config.json");
        HistoryFilePath = Path.Combine(DataDirectory, "history.json");
        ModelsDirectory = Path.Combine(DataDirectory, "models");
    }

    public void EnsureDirectoriesExist()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(ModelsDirectory);
    }

    public static string? BuildStartupRunCommand(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return null;
        }

        string trimmed = executablePath.Trim().Trim('"');
        string fileName = Path.GetFileName(trimmed);
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return $"\"{trimmed}\" --minimized";
    }
}
