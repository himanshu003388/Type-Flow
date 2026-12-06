using TypeFlow.Core.Models;
using TypeFlow.Core.Services;
using Xunit;

namespace TypeFlow.Core.Tests;

public sealed class TextPostProcessorTests
{
    [Fact]
    public void Process_ReplacesWholeUtteranceSnippetIgnoringTrailingPunctuation()
    {
        var dict = new List<DictionaryEntry>
        {
            new() { Kind = EntryKind.Snippet, Trigger = "my email", Replacement = "alex@example.com" }
        };

        string result = TextPostProcessor.Process("My email.", dict, removeFillers: false);

        Assert.Equal("alex@example.com", result);
    }

    [Fact]
    public void Process_PreservesLowercaseForLeadingEmailSnippetExpansion()
    {
        var dict = new List<DictionaryEntry>
        {
            new() { Kind = EntryKind.Snippet, Trigger = "my email", Replacement = "alex@example.com" }
        };

        string result = TextPostProcessor.Process("my email is ready", dict, removeFillers: false);

        Assert.Equal("alex@example.com is ready", result);
    }

    [Fact]
    public void Process_NormalizesVocabularyOnWordBoundariesOnly()
    {
        var dict = new List<DictionaryEntry>
        {
            new() { Kind = EntryKind.Vocabulary, Trigger = "type flow", Replacement = "Type Flow" },
            new() { Kind = EntryKind.Vocabulary, Trigger = "api", Replacement = "API" }
        };

        string result = TextPostProcessor.Process("testing type flow api and rapid", dict, removeFillers: false);

        Assert.Equal("Testing Type Flow API and rapid", result);
    }

    [Fact]
    public void Process_RemovesFillerWordsWhenEnabled()
    {
        string result = TextPostProcessor.Process("um, please uh send the file erm today.", [], removeFillers: true);

        Assert.Equal("Please send the file today.", result);
    }

    [Fact]
    public void Process_PreservesExactLeadingVocabularyCasing()
    {
        var entry = new DictionaryEntry { Trigger = "grpc", Replacement = "gRPC" };
        Assert.Equal("gRPC is ready", TextPostProcessor.Process("grpc is ready", [entry], false));
    }

    [Fact]
    public void BuildWhisperPromptHint_RespectsEnabledAndLengthLimit()
    {
        var dict = new List<DictionaryEntry>
        {
            new() { Kind = EntryKind.Vocabulary, Trigger = "k8s", Replacement = "Kubernetes", Enabled = true },
            new() { Kind = EntryKind.Vocabulary, Trigger = "disabled", Replacement = "SkipMe", Enabled = false },
            new() { Kind = EntryKind.Snippet, Trigger = "sig", Replacement = "Cheers", Enabled = true },
            new() { Kind = EntryKind.Vocabulary, Trigger = "grpc", Replacement = "gRPC", Enabled = true }
        };

        string hint = TextPostProcessor.BuildWhisperPromptHint(dict, maxLength: 50);

        Assert.Equal("Kubernetes, gRPC", hint);
    }

    [Theory]
    [InlineData(11, "Type Flow")]
    [InlineData(4, "gRPC")]
    [InlineData(0, "")]
    public void BuildWhisperPromptHint_OnlyIncludesCompleteTerms(int limit, string expected)
    {
        DictionaryEntry[] terms = [new() { Trigger = "Type Flow" }, new() { Trigger = "gRPC" }];
        Assert.Equal(expected, TextPostProcessor.BuildWhisperPromptHint(terms, limit));
    }
}
