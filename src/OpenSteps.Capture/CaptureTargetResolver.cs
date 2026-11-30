namespace OpenSteps.Capture;

public sealed class CaptureTargetResolver
{
    public CaptureTargetResolution Resolve(ClickTargetInfo immediateTarget, ClickTargetInfo? foregroundAfterDelay)
    {
        if (immediateTarget.Classification == ClickClassification.OpenStepsWindow)
        {
            return Skip("SkippedOpenSteps", immediateTarget.SkipReason ?? "Skipped FrameByStep UI click");
        }

        if (immediateTarget.Classification == ClickClassification.NotificationArea)
        {
            return Skip("SkippedNotificationArea", immediateTarget.SkipReason ?? "Skipped notification area click");
        }

        if (immediateTarget.Classification == ClickClassification.TaskbarOrShell)
        {
            return new CaptureTargetResolution { ShouldRecord = true, ResolutionSource = "Taskbar" };
        }

        if (immediateTarget.Classification == ClickClassification.RecordableAppWindow
            && immediateTarget.RootHwnd != IntPtr.Zero)
        {
            return new CaptureTargetResolution
            {
                TargetHwnd = immediateTarget.RootHwnd,
                ProcessName = immediateTarget.ProcessName,
                ResolutionSource = "ClickedWindowRoot",
                ShouldRecord = true
            };
        }

        if (foregroundAfterDelay?.Classification == ClickClassification.RecordableAppWindow
            && foregroundAfterDelay.RootHwnd != IntPtr.Zero)
        {
            return new CaptureTargetResolution
            {
                TargetHwnd = foregroundAfterDelay.RootHwnd,
                ProcessName = foregroundAfterDelay.ProcessName,
                ResolutionSource = "ForegroundAfterDelay",
                ShouldRecord = true
            };
        }

        return new CaptureTargetResolution { ShouldRecord = true, ResolutionSource = "ScreenPoint" };
    }

    private static CaptureTargetResolution Skip(string source, string reason)
    {
        return new CaptureTargetResolution
        {
            ResolutionSource = source,
            ShouldRecord = false,
            SkipReason = reason
        };
    }
}
