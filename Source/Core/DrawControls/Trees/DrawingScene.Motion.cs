using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    public static readonly BindableProperty<DrawingScene, bool> AnimationsEnabledProperty =
        BindableProperty<DrawingScene, bool>.Create(nameof(AnimationsEnabled), true,
            propertyChanged: static (scene, _, _) => scene.RefreshMotionGate());
    public bool AnimationsEnabled { get => GetValue(AnimationsEnabledProperty); set => SetValue(AnimationsEnabledProperty, value); }
    private bool _applicationAnimationsEnabled = true;
    internal void SetApplicationAnimationsEnabled(bool enabled) { _applicationAnimationsEnabled = enabled; RefreshMotionGate(); }
    private void RefreshMotionGate() => SetValue(AreAnimationsEnabledKey, AnimationsEnabled && _applicationAnimationsEnabled);
    internal void MotionPolicyChanged(DrawingElement target)
    {
        if (ReferenceEquals(target, this) && _compositor is { IsDisposed: false }) _compositor.AnimationsEnabled = IsMotionEnabled;
        if (target.IsMotionEnabled) return;
        Animations?.MotionPolicyChanged(target); _decorations?.MotionPolicyChanged(target);
    }
}
