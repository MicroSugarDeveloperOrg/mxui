namespace MicroSugar.Mxui.macOS;

public sealed class SystemUiPreferencesProvider : SystemUiPreferencesProviderBase
{
    NSObject? _workspaceObserver, _activeObserver;
    public override SystemUiPreferenceCapabilities Capabilities => SystemUiPreferenceCapabilities.Contrast | SystemUiPreferenceCapabilities.ReducedMotion;
    protected override SystemUiPreferencesSnapshot ReadCurrent()
    {
        var workspace = NSWorkspace.SharedWorkspace;
        return new(workspace.AccessibilityDisplayShouldIncreaseContrast ? SystemContrastPreference.More : SystemContrastPreference.NoPreference,
            workspace.AccessibilityDisplayShouldReduceMotion);
    }
    protected override void StartCore(long version)
    {
        _workspaceObserver = NSWorkspace.SharedWorkspace.NotificationCenter.AddObserver(
            NSWorkspace.DisplayOptionsDidChangeNotification, _ => Notify(version));
        _activeObserver = NSNotificationCenter.DefaultCenter.AddObserver(NSApplication.DidBecomeActiveNotification, _ => Notify(version));
    }
    protected override void StopCore()
    {
        var workspace = _workspaceObserver; var active = _activeObserver; _workspaceObserver = _activeObserver = null;
        try { if (workspace is not null) try { NSWorkspace.SharedWorkspace.NotificationCenter.RemoveObserver(workspace); } finally { workspace.Dispose(); } }
        finally { if (active is not null) try { NSNotificationCenter.DefaultCenter.RemoveObserver(active); } finally { active.Dispose(); } }
    }
}
