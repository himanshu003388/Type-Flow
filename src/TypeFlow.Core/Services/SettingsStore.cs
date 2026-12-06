using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly AppPaths _paths;

    public SettingsStore(AppPaths paths)
    {
        _paths = paths;
    }

    public AppSettings Load()
    {
        _paths.EnsureDirectoriesExist();

        if (!File.Exists(_paths.ConfigFilePath))
        {
            return new AppSettings();
        }

        try
        {
            string json = File.ReadAllText(_paths.ConfigFilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            settings.Language ??= "hinglish-en";
            if (!Enum.IsDefined(settings.Appearance)) settings.Appearance = ThemePreference.SystemDefault;
            settings.CloudSttApiKey = SecretProtector.Unprotect(settings.CloudSttApiKeyEncrypted);
            settings.CleanupApiKey = SecretProtector.Unprotect(settings.CleanupApiKeyEncrypted);
            settings.LocalModelId = WhisperModelManager.FindSpec(settings.LocalModelId).Id;
            settings.Dictionary ??= [];
            settings.Dictionary.RemoveAll(entry => entry is null || string.IsNullOrWhiteSpace(entry.Trigger));
            foreach (var entry in settings.Dictionary) entry.Replacement ??= string.Empty;
            return settings;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        _paths.EnsureDirectoriesExist();

        var toPersist = settings.Clone();
        toPersist.CloudSttApiKeyEncrypted = SecretProtector.Protect(toPersist.CloudSttApiKey);
        toPersist.CleanupApiKeyEncrypted = SecretProtector.Protect(toPersist.CleanupApiKey);

        string json = JsonSerializer.Serialize(toPersist, JsonOptions);

        // A shared ".tmp" name means two concurrent saves (dashboard + startup prompt)
        // can stomp each other and leave a half-written config. Use a unique temp file
        // and clean it up if the replace fails.
        string tempPath = _paths.ConfigFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _paths.ConfigFilePath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
