namespace TypeFlow.Core.Models;

public enum EntryKind
{
    Vocabulary = 0,
    Snippet = 1
}

public sealed class DictionaryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public EntryKind Kind { get; set; } = EntryKind.Vocabulary;
    public string Trigger { get; set; } = string.Empty;
    public string Replacement { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
}
