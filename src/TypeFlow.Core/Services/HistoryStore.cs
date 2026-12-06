using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using TypeFlow.Core.Models;

namespace TypeFlow.Core.Services;

public sealed class HistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly AppPaths _paths;
    private readonly Lock _gate = new();
    private List<TranscriptRecord> _items = [];
    private bool _loaded;

    public HistoryStore(AppPaths paths)
    {
        _paths = paths;
    }

    public IReadOnlyList<TranscriptRecord> GetAll(string? query = null)
    {
        lock (_gate)
        {
            EnsureLoaded();
            if (string.IsNullOrWhiteSpace(query))
            {
                return [.. _items];
            }

            string needle = query.Trim();
            return _items
                .Where(r =>
                    r.FinalText.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    r.ProcessName.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    r.WindowTitle.Contains(needle, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }

    public void Add(TranscriptRecord record, int maxItems = 300)
    {
        lock (_gate)
        {
            EnsureLoaded();
            _items.Insert(0, record);
            if (maxItems > 0 && _items.Count > maxItems)
            {
                _items.RemoveRange(maxItems, _items.Count - maxItems);
            }

            Persist();
        }
    }

    public void Delete(string id)
    {
        lock (_gate)
        {
            EnsureLoaded();
            if (_items.RemoveAll(r => r.Id == id) > 0)
            {
                Persist();
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _loaded = true;
            _items.Clear();
            Persist();
        }
    }

    private void EnsureLoaded()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        _paths.EnsureDirectoriesExist();

        if (!File.Exists(_paths.HistoryFilePath))
        {
            _items = [];
            return;
        }

        try
        {
            string json = File.ReadAllText(_paths.HistoryFilePath);
            _items = JsonSerializer.Deserialize<List<TranscriptRecord>>(json, JsonOptions) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            _items = [];
        }
    }

    private void Persist()
    {
        try
        {
            _paths.EnsureDirectoriesExist();
            string json = JsonSerializer.Serialize(_items, JsonOptions);
            string tempPath = _paths.HistoryFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, _paths.HistoryFilePath, overwrite: true);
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // History persistence is best-effort; never let a full disk or locked
            // file take down dictation or the UI thread.
        }
    }
}
