using TypeFlow.Core.Models;
using TypeFlow.Core.Services;
using Xunit;

namespace TypeFlow.Core.Tests;

public sealed class LocalFluencyEngineTests
{
    private static AppSettings DefaultSettings => new()
    {
        CleanupLevel = CleanupLevel.Light,
        EnableLocalFillerRemoval = true,
        EnableBacktrackingAndLists = true,
        EnableGrammarAndPunctuation = true,
        EnableAppAwareFormatting = true
    };

    [Fact]
    public void Process_BacktracksSelfCorrectionsAccurately()
    {
        string r1 = LocalFluencyEngine.Process(
            "let's meet at 2, actually 3",
            DefaultSettings,
            ActiveWindowContext.Empty);

        string r2 = LocalFluencyEngine.Process(
            "send it on Tuesday, wait no, Wednesday",
            DefaultSettings,
            ActiveWindowContext.Empty);

        string r3 = LocalFluencyEngine.Process(
            "call John, no wait, call Sarah",
            DefaultSettings,
            ActiveWindowContext.Empty);

        string r4 = LocalFluencyEngine.Process(
            "I actually really liked that presentation",
            DefaultSettings,
            ActiveWindowContext.Empty);

        Assert.Equal("Let's meet at 3.", r1);
        Assert.Equal("Send it on Wednesday.", r2);
        Assert.Equal("Call Sarah.", r3);
        Assert.Equal("I actually really liked that presentation.", r4);
    }

    [Fact]
    public void Process_HandlesScratchThatCancellation()
    {
        string result = LocalFluencyEngine.Process(
            "First sentence is fine. Forget that part scratch that Send the updated build.",
            DefaultSettings,
            ActiveWindowContext.Empty);

        Assert.Equal("First sentence is fine. Send the updated build.", result);
    }

    [Fact]
    public void Process_RemovesFillersAndStuttersAndFixesGrammar()
    {
        string result = LocalFluencyEngine.Process(
            "um i i dont think we cant ship this today",
            DefaultSettings,
            ActiveWindowContext.Empty);

        Assert.Equal("I don't think we can't ship this today.", result);
    }

    [Fact]
    public void Process_FormatsSpokenListsAndOrdinalSequences()
    {
        string numbered = LocalFluencyEngine.Process(
            "1. Apples 2. Bananas 3. Oranges",
            DefaultSettings,
            ActiveWindowContext.Empty);

        string ordinal = LocalFluencyEngine.Process(
            "here is the plan first check logs second fix the bug third deploy",
            DefaultSettings,
            ActiveWindowContext.Empty);

        Assert.Contains("1. Apples", numbered);
        Assert.Contains("\n2. Bananas", numbered);
        Assert.Contains("Here is the plan:", ordinal);
        Assert.Contains("1. Check logs", ordinal);
        Assert.Contains("2. Fix the bug", ordinal);
        Assert.Contains("3. Deploy", ordinal);
    }

    [Fact]
    public void Process_AppliesSpokenPunctuationAndPreservesCodingTokens()
    {
        string spoken = LocalFluencyEngine.Process(
            "are you free tomorrow question mark new line let me know period",
            DefaultSettings,
            ActiveWindowContext.Empty);

        string coding = LocalFluencyEngine.Process(
            "run my_script/dont_touch.py",
            DefaultSettings,
            new ActiveWindowContext("Code", "terminal", AppCategory.Coding));

        Assert.Equal("Are you free tomorrow?\r\nLet me know.", spoken);
        Assert.Equal("Run my_script/dont_touch.py", coding);
    }

    [Fact]
    public void Process_RespectsCleanupLevelNone()
    {
        var rawSettings = DefaultSettings;
        rawSettings.CleanupLevel = CleanupLevel.None;

        string result = LocalFluencyEngine.Process(
            "um i dont know, actually wait",
            rawSettings,
            ActiveWindowContext.Empty);

        Assert.Equal("um i dont know, actually wait", result);
    }

    [Theory]
    [InlineData("en", "Please confrim you recieved the mesage.", "Please confirm you received the message.")]
    [InlineData("hinglish-en", "Mujhe mesage bhej dena. Please confrim.", "Mujhe message bhej dena. Please confirm.")]
    [InlineData("hinglish-en", "Send 100 kr to Rhi and IM the ER.", "Send 100 kr to Rhi and IM the ER.")]
    [InlineData("auto", "Tum ghar ja rhe ho. Pay 100 kr today.", "Tum ghar ja rahe ho. Pay 100 kr today.")]
    [InlineData("auto", "Yehi kaam baar baar karna.", "Yehi kaam baar baar karna.")]
    [InlineData("en", "This is very very important.", "This is very very important.")]
    [InlineData("hinglish-en", "Tum help@rhe.kr aur https://host/mesage?rhe=1 dekho.", "Tum help@rhe.kr aur https://host/mesage?rhe=1 dekho.")]
    [InlineData("hinglish-en", "Use Python, MATLAB or R.", "Use Python, MATLAB or R.")]
    [InlineData("en", "Use Python, matlab or R.", "Use Python, matlab or R.")]
    public void Process_CorrectsKnownSpellingsAndPreservesLegitimateTokens(string language, string input, string expected)
    {
        var settings = new AppSettings { Language = language };
        Assert.Equal(expected, LocalFluencyEngine.Process(input, settings, ActiveWindowContext.Empty));
    }

    [Fact]
    public void Process_RespectsDictionaryAndCodingContextDuringSpellCorrection()
    {
        var settings = new AppSettings
        {
            Dictionary = [new() { Trigger = "rhe labs", Replacement = "RHE Labs" }]
        };
        Assert.Equal("Tum RHE Labs mein ho.", LocalFluencyEngine.Process("Tum rhe labs mein ho.", settings, ActiveWindowContext.Empty));
        var terminal = new ActiveWindowContext("Code", "terminal", AppCategory.Coding);
        Assert.Equal("Run mesage now", LocalFluencyEngine.Process("Run mesage now", settings, terminal));
    }

    [Theory]
    [InlineData("फ़ाइल और फ़ाइल", "file aur file")]
    [InlineData("प्रोजेक्\u200Dट१२", "project12")]
    [InlineData("शक्\u200Cति", "shakti")]
    [InlineData("सख्त मित्र", "sakht mitra")]
    [InlineData("चमकते बोलती सीखना नाचकर बना", "chamakte bolti seekhna naachkar bana")]
    public void Transliteration_HandlesEquivalentLettersAndConjuncts(string input, string expected)
    {
        Assert.Equal(expected, HinglishTransliterator.ToRomanHinglish(input));
    }

    [Theory]
    [InlineData("en", "Sometimes it deteks a spelling error wurd.", "Sometimes it detects a spelling error word.")]
    [InlineData("hinglish-en", "ive got to go, dont wait, youre right", "I've got to go, don't wait, you're right.")]
    [InlineData("hinglish-en", "Kya tum zun pa rhe ho, nhi bhot probelm ho rhi h.", "Kya tum sun pa rahe ho, nahi bahut problem ho rahi hai.")]
    public void Process_RepairsRealWordsAndContractionsAccurately(string language, string input, string expected)
    {
        var settings = new AppSettings { Language = language };
        Assert.Equal(expected, LocalFluencyEngine.Process(input, settings, ActiveWindowContext.Empty));
    }
}
