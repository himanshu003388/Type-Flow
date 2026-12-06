using TypeFlow.Core.Services;
using TypeFlow.Core.Models;
using Whisper.net;
using Xunit;

namespace TypeFlow.Core.Tests;

public sealed class LocalWhisperTranscriberTests
{
    [Fact]
    public void QuantizedSmallPackIsSelectableForMultilingualRecordings()
    {
        var spec = WhisperModelManager.FindSpec("ggml-small-q5_1");
        Assert.Equal("ggml-small-q5_1.bin", spec.FileName);
        Assert.Contains(spec.Id, WhisperModelManager.MultilingualModelFallbackOrder);
        Assert.True(WhisperModelManager.IsHeavyCpuModel(spec.Id));
    }

    [Theory]
    [InlineData(-1.4f, -1.2f, true)]
    [InlineData(-1.5f, -0.2f, false)]
    [InlineData(-0.1f, -0.3f, false)]
    public void LocalDecodeUsesWordConfidenceIndependentlyOfTimestampConfidence(
        float firstLogProbability, float secondLogProbability, bool expectedLowConfidence)
    {
        WhisperToken[] tokens =
        [
            new() { Text = "[_BEG_]", ProbabilityLog = 0 },
            new() { Text = " kal", ProbabilityLog = firstLogProbability },
            new() { Text = " meeting", ProbabilityLog = secondLogProbability },
            new() { Text = "[_TT_125]", ProbabilityLog = 0 }
        ];
        var segment = new SegmentData("kal meeting", TimeSpan.Zero, TimeSpan.FromSeconds(2),
            0, 0, 0, 0, "hi", tokens);

        Assert.Equal(expectedLowConfidence, LocalWhisperTranscriber.IsLowConfidence(segment));
    }

    [Theory]
    [InlineData(" K", "alting", -2.68f, "kalting")]
    [InlineData(" K", "alting", -0.08f, "")]
    [InlineData(" Sam", "ajh", -2.68f, "")]
    [InlineData(" Ash", "vinder", -2.68f, "")]
    [InlineData(" HTTP", "SYS", -2.68f, "")]
    public void WordChecksRespectAcousticEvidenceAndVocabulary(string prefix, string suffix, float firstScore, string expected)
    {
        WhisperToken[] tokens =
        [
            new() { Text = prefix, ProbabilityLog = firstScore },
            new() { Text = suffix, ProbabilityLog = -0.05f },
            new() { Text = " please", ProbabilityLog = -0.07f }
        ];
        var dictionary = new DictionaryEntry { Trigger = "my colleague", Replacement = "Ashvinder Patel" };
        Assert.Equal(expected, LocalWhisperTranscriber.FindUncertainEnglishWords(tokens, [dictionary]));
    }

    [Fact]
    public void BilingualSelection_SwitchesFromDevanagariEnglishToRealEnglish()
    {
        var hiPass = new LocalWhisperTranscriber.LocalPassOutcome(
            "hi", "इफ आई टॉक इन इंग्लिश इट पुट्स रैंडम वर्ड्स", -0.26, false, false, "hi");
        var enPass = new LocalWhisperTranscriber.LocalPassOutcome(
            "en", "If I talk in English, it puts random words.", -0.19, false, false, "en");

        Assert.True(LocalWhisperTranscriber.ShouldTryAlternateHinglishPass(hiPass, "hi", 0.92f, []));
        var chosen = LocalWhisperTranscriber.SelectBetterHinglishPass(hiPass, enPass, "hi", [], out string? alt);

        Assert.Equal("en", chosen.Language);
        Assert.Equal("If I talk in English, it puts random words.", chosen.Text);
        Assert.Null(alt);
    }

    [Fact]
    public void BilingualSelection_RetainsMixedHindiAndSuppliesEnglishAlternate()
    {
        var hiPass = new LocalWhisperTranscriber.LocalPassOutcome(
            "hi", "कल मीटिंग है, प्लीज़ चेक द डिटेक्शन एल्गोरिदम", -0.20, false, false, "hi");
        var enPass = new LocalWhisperTranscriber.LocalPassOutcome(
            "en", "Call meeting high, please check the detection algorithm.", -0.24, false, false, "en");

        var chosen = LocalWhisperTranscriber.SelectBetterHinglishPass(hiPass, enPass, "hi", [], out string? alt);

        Assert.Equal("hi", chosen.Language);
        Assert.Equal(hiPass.Text, chosen.Text);
        Assert.Equal(enPass.Text, alt);
    }
}
