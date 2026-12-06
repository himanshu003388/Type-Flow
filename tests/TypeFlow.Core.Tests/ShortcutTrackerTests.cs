using TypeFlow.Core.Models;
using TypeFlow.Core.Services;
using Xunit;

namespace TypeFlow.Core.Tests;

public sealed class ShortcutTrackerTests
{
    [Theory]
    [InlineData(0xA2)]
    [InlineData(0xA0)]
    [InlineData(0x4B)]
    public void ReleaseOfAnyRequiredKeyStopsOnce(int releasedKey)
    {
        var tracker = new ShortcutTracker();
        tracker.Configure(new([0x11, 0x10, 0x4B]), new([]));
        Assert.Equal(ShortcutAction.None, tracker.Process(0xA2, true).Action);
        Assert.Equal(ShortcutAction.None, tracker.Process(0xA0, true).Action);
        var start = tracker.Process(0x4B, true);
        Assert.Equal(ShortcutAction.StartHold, start.Action);
        Assert.True(start.Suppress);
        Assert.Equal(ShortcutAction.None, tracker.Process(0x4B, true).Action);
        Assert.Equal(ShortcutAction.None, tracker.Process(0x51, true).Action);
        Assert.Equal(ShortcutAction.None, tracker.Process(0x51, false).Action);
        var stop = tracker.Process(releasedKey, false);
        Assert.Equal(ShortcutAction.ReleaseHold, stop.Action);
        Assert.Equal(releasedKey == 0x4B, stop.Suppress);
        Assert.Equal(ShortcutAction.None, tracker.Process(releasedKey, false).Action);
    }

    [Fact]
    public void TapStopsImmediatelyAndCanRearm()
    {
        var tracker = new ShortcutTracker();
        tracker.Configure(new([0x77]), new([0x78]));
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(ShortcutAction.StartHold, tracker.Process(0x77, true).Action);
            Assert.Equal(ShortcutAction.ReleaseHold, tracker.Process(0x77, false).Action);
        }
        Assert.Equal(ShortcutAction.Toggle, tracker.Process(0x78, true).Action);
        Assert.Equal(ShortcutAction.None, tracker.Process(0x78, true).Action);
        Assert.Equal(ShortcutAction.None, tracker.Process(0x78, false).Action);
    }

    [Fact]
    public void CapturingDoesNotActivateAndConsumesMatchingReleaseAfterEditorCloses()
    {
        var tracker = new ShortcutTracker();
        tracker.Configure(new([0x4B, 0x50]), new([]));
        Assert.True(tracker.Process(0x4B, true, capturing: true).Suppress);
        var second = tracker.Process(0x50, true, capturing: true);
        Assert.True(second.Suppress);
        Assert.Equal(ShortcutAction.None, second.Action);
        Assert.True(tracker.Process(0x50, false, capturing: true).Suppress);
        Assert.True(tracker.Process(0x4B, false).Suppress);
        Assert.False(tracker.Process(0x50, true).Suppress);
        Assert.Equal(ShortcutAction.StartHold, tracker.Process(0x4B, true).Action);
    }

    [Fact]
    public void ModifierOnlyShortcutAcceptsEitherSideAndIgnoresUnrelatedModifiers()
    {
        var tracker = new ShortcutTracker();
        tracker.Process(0xA4, true); // Alt held before Ctrl + Win.
        tracker.Process(0xA3, true);
        Assert.Equal(ShortcutAction.None, tracker.Process(0x5C, true).Action);
        tracker.Process(0x5C, false);
        tracker.Process(0xA4, false);
        Assert.Equal(ShortcutAction.StartHold, tracker.Process(0x5B, true).Action);
        tracker.Process(0xA2, true);
        Assert.Equal(ShortcutAction.None, tracker.Process(0xA3, false).Action);
        Assert.Equal(ShortcutAction.ReleaseHold, tracker.Process(0xA2, false).Action);
    }

    [Fact]
    public void LegacyAndCustomShortcutsRoundTripWithoutEnablingTapToToggle()
    {
        var path = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(path.FullName);
            File.WriteAllText(paths.ConfigFilePath, """{"HoldHotkey":"RightCtrl","ToggleHotkey":"None","EnableTapForHandsFree":true}""");
            var store = new SettingsStore(paths);
            var settings = store.Load();
            Assert.True(settings.GetHoldShortcut().SameAs(new([0xA3])));
            Assert.False(settings.GetToggleShortcut().Enabled);
            var recorded = KeyboardShortcut.FromRecorded(new HashSet<int> { 0x4B, 0xA3, 0xA0 });
            settings.HoldKeys = [.. recorded.Keys];
            settings.ToggleKeys = [];
            store.Save(settings);
            var saved = store.Load();
            Assert.True(saved.GetHoldShortcut().SameAs(new([0x11, 0x10, 0x4B])));
            Assert.False(saved.GetToggleShortcut().Enabled);
        }
        finally { path.Delete(true); }
    }

    [Fact]
    public void PruneStaleKeys_ReleasesStuckHoldWhenPhysicalReleaseWasMissed()
    {
        var tracker = new ShortcutTracker();
        tracker.Configure(new([0x11, KeyboardShortcut.EitherWin]), new([]));

        Assert.Equal(ShortcutAction.None, tracker.Process(0xA2, true).Action);
        var start = tracker.Process(0x5B, true);
        Assert.Equal(ShortcutAction.StartHold, start.Action);

        // Simulate missed key-up while physical keys are already up
        Assert.True(tracker.PruneStaleKeys(_ => false));

        // Subsequent hold chord re-arms cleanly
        Assert.Equal(ShortcutAction.None, tracker.Process(0xA2, true).Action);
        Assert.Equal(ShortcutAction.StartHold, tracker.Process(0x5B, true).Action);
    }

    [Fact]
    public void HoldingCtrlWinWithKeyRepeatsDoesNotBlinkOrReleaseWhileSuppressed()
    {
        var tracker = new ShortcutTracker();
        tracker.Configure(new([0x11, KeyboardShortcut.EitherWin]), new([]));

        // Ctrl pressed (unsuppressed), then Win pressed (suppressed -> GetAsyncKeyState is false for 0x5B).
        Assert.Equal(ShortcutAction.None, tracker.Process(0xA2, true).Action);
        var start = tracker.Process(0x5B, true);
        Assert.Equal(ShortcutAction.StartHold, start.Action);
        Assert.True(start.Suppress);

        bool IsPhysicallyDown(int vk) => vk == 0xA2; // Suppressed 0x5B reports false in GetAsyncKeyState.

        // Repeated hardware WM_KEYDOWN ticks for both Ctrl and Win must never prune 0x5B or re-fire StartHold.
        for (int i = 0; i < 20; i++)
        {
            Assert.False(tracker.PruneStaleKeys(IsPhysicallyDown));
            var rCtrl = tracker.Process(0xA2, true);
            Assert.Equal(ShortcutAction.None, rCtrl.Action);
            var rWin = tracker.Process(0x5B, true);
            Assert.Equal(ShortcutAction.None, rWin.Action);
            Assert.True(rWin.Suppress);
        }

        // Only releasing a key ends the hold once.
        var release = tracker.Process(0x5B, false);
        Assert.Equal(ShortcutAction.ReleaseHold, release.Action);
        Assert.True(release.Suppress);
        Assert.Equal(ShortcutAction.None, tracker.Process(0xA2, false).Action);
    }
}
