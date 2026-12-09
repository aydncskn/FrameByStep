using OpenSteps.Capture;
using OpenSteps.Core.Localization;
using OpenSteps.Core.Models;
using OpenSteps.Core.Services;

namespace OpenSteps.Tests;

public sealed class RecordingInputTests
{
    [Fact]
    public void DistinctRapidClicks_AreEmittedInOrderIncludingFinalPendingClick()
    {
        using var hook = new GlobalMouseHook(SnapshotAt);
        var steps = new List<ClickCapturedEventArgs>();
        hook.ClickCaptured += (_, step) => steps.Add(step);

        hook.RecordButtonDown(10, 20, rightClick: false, timestamp: 1);
        hook.RecordButtonDown(80, 90, rightClick: false, timestamp: 5);
        Assert.Equal(10, Assert.Single(steps).X);

        hook.FlushPendingLeftClick();
        hook.FlushPendingLeftClick();
        Assert.Equal(new[] { 10, 80 }, steps.Select(step => step.X).ToArray());
    }

    [Fact]
    public void DoubleClick_KeepsTheFirstSnapshotAndDoesNotEmitAnExtraStep()
    {
        var first = SnapshotAt(10, 20);
        var snapshots = new Queue<PointerSnapshot>([first, SnapshotAt(10, 20)]);
        using var hook = new GlobalMouseHook((_, _) => snapshots.Dequeue());
        var steps = new List<ClickCapturedEventArgs>();
        hook.ClickCaptured += (_, step) => steps.Add(step);

        hook.RecordButtonDown(10, 20, rightClick: false, timestamp: 1);
        hook.RecordButtonDown(10, 20, rightClick: false, timestamp: 2);
        hook.FlushPendingLeftClick();

        var step = Assert.Single(steps);
        Assert.Equal(StepActionType.DoubleClick, step.ActionType);
        Assert.Same(first, step.Snapshot);
    }

    [Fact]
    public void RecordingStart_HasLocalizedTitle()
    {
        var step = new RecordedStep { ActionType = StepActionType.RecordingStart };
        Assert.Equal("Recording started", new StepTitleGenerator().Generate(step));
        Assert.Equal("Kayıt başlangıcı", new StepTitleGenerator(() => LocalizedText.Turkish).Generate(step));
    }

    [Fact]
    public void UnknownTarget_RecordsWithoutAnAutomationElement()
    {
        var target = new ClickTargetInfo { Classification = ClickClassification.Unknown };
        Assert.True(new CaptureTargetResolver().Resolve(target, null).ShouldRecord);
    }

    [Theory]
    [InlineData(0x41)]
    [InlineData(0x30)]
    [InlineData(0x20)]
    [InlineData(0xBA)]
    [InlineData(0xE7)]
    public void OrdinaryTyping_ProducesNoAction(int virtualKey)
    {
        Assert.Null(GlobalKeyboardHook.ClassifyKey(virtualKey, ctrl: false));
    }

    [Theory]
    [InlineData(0x25)]
    [InlineData(0x26)]
    [InlineData(0x27)]
    [InlineData(0x28)]
    public void ArrowKeys_ProduceNoAction(int virtualKey)
    {
        Assert.Null(GlobalKeyboardHook.ClassifyKey(virtualKey, ctrl: false));
        Assert.Null(GlobalKeyboardHook.ClassifyKey(virtualKey, ctrl: true));
    }

    [Theory]
    [InlineData(0x09, "Tab")]
    [InlineData(0x0D, "Enter")]
    public void SpecialKeys_ProduceActions(int virtualKey, string key)
    {
        var input = Assert.IsType<KeyboardInputEventArgs>(GlobalKeyboardHook.ClassifyKey(virtualKey, ctrl: false));
        Assert.Equal(KeyboardInputKind.SpecialKey, input.Kind);
        Assert.Equal(key, input.KeyName);
    }

    [Fact]
    public void ControlShortcut_ProducesAction()
    {
        var input = Assert.IsType<KeyboardInputEventArgs>(GlobalKeyboardHook.ClassifyKey(0x53, ctrl: true));
        Assert.Equal("Ctrl+S", input.ShortcutName);
    }

    private static PointerSnapshot SnapshotAt(int x, int y) =>
        new(new ClickTargetInfo { X = x, Y = y }, null, null);
}
