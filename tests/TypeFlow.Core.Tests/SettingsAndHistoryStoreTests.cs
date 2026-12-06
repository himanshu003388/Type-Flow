using System.IO;
using TypeFlow.Core.Models;
using TypeFlow.Core.Services;
using Xunit;

namespace TypeFlow.Core.Tests;

public sealed class SettingsAndHistoryStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly AppPaths _paths;

    public SettingsAndHistoryStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "TypeFlowTests_" + Guid.NewGuid().ToString("N"));
        _paths = new AppPaths(_tempDir);
    }

    [Fact]
    public void SettingsStore_EncryptsApiKeysOnDiskAndDecryptsOnLoad()
    {
        var store = new SettingsStore(_paths);
        var settings = new AppSettings
        {
            EngineMode = SpeechEngineMode.Local,
            CloudSttApiKey = "gsk_super_secret_key_12345",
            CleanupApiKey = "sk_cleanup_secret_67890",
            LocalModelId = "ggml-base.en"
        };

        store.Save(settings);
        string rawFile = File.ReadAllText(_paths.ConfigFilePath);

        Assert.DoesNotContain("gsk_super_secret_key_12345", rawFile);
        Assert.DoesNotContain("sk_cleanup_secret_67890", rawFile);

        var loaded = store.Load();
        Assert.Equal(SpeechEngineMode.Local, loaded.EngineMode);
        Assert.Equal("gsk_super_secret_key_12345", loaded.CloudSttApiKey);
        Assert.Equal("sk_cleanup_secret_67890", loaded.CleanupApiKey);
        Assert.Equal("ggml-base.en", loaded.LocalModelId);
    }

    [Fact]
    public void Appearance_FollowsWindowsForExistingSettingsAndPersistsSelections()
    {
        _paths.EnsureDirectoriesExist();
        File.WriteAllText(_paths.ConfigFilePath, """{"Language":"fr"}""");
        var store = new SettingsStore(_paths);
        var settings = store.Load();
        Assert.Equal(ThemePreference.SystemDefault, settings.Appearance);
        foreach (var choice in new[] { ThemePreference.Dark, ThemePreference.Light, ThemePreference.SystemDefault })
        {
            settings.Appearance = choice;
            store.Save(settings);
            settings = store.Load();
            Assert.Equal(choice, settings.Appearance);
            Assert.Equal("fr", settings.Language);
        }
    }

    [Fact]
    public async Task DamagedDownload_PreservesExistingPackAndCleansTemporaryFile()
    {
        using var http = new HttpClient(new InvalidModelResponse());
        var manager = new WhisperModelManager(_paths, http);
        var spec = WhisperModelManager.FindSpec("ggml-tiny-q5_1");
        _paths.EnsureDirectoriesExist();
        string path = manager.GetModelFilePath(spec.Id);
        File.WriteAllText(path, "previous file");
        await Assert.ThrowsAsync<InvalidDataException>(() => manager.DownloadModelAsync(spec.Id));
        Assert.Equal("previous file", File.ReadAllText(path));
        Assert.False(manager.IsModelDownloaded(spec.Id));
        Assert.Single(Directory.GetFiles(_paths.ModelsDirectory));
    }

    private sealed class InvalidModelResponse : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[32]) });
    }

    [Fact]
    public void HistoryStore_AddsCapsSearchesAndDeletesRecords()
    {
        var history = new HistoryStore(_paths);

        history.Add(new TranscriptRecord { ProcessName = "code", FinalText = "Refactor audio capture" }, maxItems: 2);
        history.Add(new TranscriptRecord { ProcessName = "outlook", FinalText = "Send weekly update" }, maxItems: 2);
        history.Add(new TranscriptRecord { ProcessName = "slack", FinalText = "Lunch at noon" }, maxItems: 2);

        var all = history.GetAll();
        Assert.Equal(2, all.Count);
        Assert.Equal("Lunch at noon", all[0].FinalText);

        var filtered = history.GetAll("outlook");
        Assert.Single(filtered);
        Assert.Equal("Send weekly update", filtered[0].FinalText);

        history.Delete(filtered[0].Id);
        Assert.Single(history.GetAll());

        history.Clear();
        Assert.Empty(history.GetAll());
    }

    [Fact]
    public void StartupRunCommandAndPromptFlag_BehaveSafely()
    {
        Assert.Equal("\"C:\\Apps\\Type Flow.exe\" --minimized", AppPaths.BuildStartupRunCommand(@"C:\Apps\Type Flow.exe"));
        Assert.Null(AppPaths.BuildStartupRunCommand(@"C:\Program Files\dotnet\dotnet.exe"));
        Assert.Null(AppPaths.BuildStartupRunCommand("   "));

        var store = new SettingsStore(_paths);
        var s = new AppSettings();
        Assert.False(s.StartupPromptAsked);

        s.LaunchAtStartup = true;
        s.StartupPromptAsked = true;
        store.Save(s);

        var loaded = store.Load();
        Assert.True(loaded.LaunchAtStartup);
        Assert.True(loaded.StartupPromptAsked);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
