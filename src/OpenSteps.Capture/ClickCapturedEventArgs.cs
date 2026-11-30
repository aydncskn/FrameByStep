using OpenSteps.Core.Models;

namespace OpenSteps.Capture;

public sealed class ClickCapturedEventArgs(
    PointerSnapshot snapshot,
    StepActionType actionType = StepActionType.Click,
    string mouseButton = "Left",
    int clickCount = 1,
    string? doubleClickDetectionReason = null) : EventArgs
{
    public PointerSnapshot Snapshot { get; } = snapshot;

    public int X => Snapshot.Target.X;

    public int Y => Snapshot.Target.Y;

    public StepActionType ActionType { get; } = actionType;

    public string MouseButton { get; } = mouseButton;

    public int ClickCount { get; } = clickCount;

    public string? DoubleClickDetectionReason { get; } = doubleClickDetectionReason;
}

public sealed record PointerSnapshot(ClickTargetInfo Target, ScreenshotService.Frame? Frame, string? Error);
