namespace MicroSugar.Mxui.Rendering.Composition;

public enum IndependentCompositionExecution { PlatformClock, DedicatedGpuThread, UiThread }

[Flags]
public enum IndependentCompositionProperties
{
    None = 0, Opacity = 1, OffsetX = 2, OffsetY = 4, ScaleX = 8, ScaleY = 16, RotationAngle = 32,
    /// <summary>The two-dimensional set. 3D projection flags are deliberately excluded: a backend must opt in to them.</summary>
    All = Opacity | OffsetX | OffsetY | ScaleX | ScaleY | RotationAngle,
    RotationAngleX = 64, RotationAngleY = 128, PerspectiveDepth = 256, CenterPoint = 512,
    /// <summary>3D projection about CenterPoint: X / Y angle curves plus fixed perspective depth and center.</summary>
    Projection = RotationAngleX | RotationAngleY | PerspectiveDepth | CenterPoint
}

[Flags]
public enum IndependentCompositionAnimationFeatures
{
    None = 0, Delay = 1, Repeat = 2, AutoReverse = 4, HoldFinalValue = 8, PauseResume = 16,
    /// <summary>Everything except key frames, which a backend must opt in to.</summary>
    All = Delay | Repeat | AutoReverse | HoldFinalValue | PauseResume,
    KeyFrames = 32
}

[Flags]
public enum IndependentCompositionEasings { None = 0, Linear = 1, EaseIn = 2, EaseOut = 4, EaseInOut = 8, All = 15 }

/// <summary>Requirements which decorative native layers cannot satisfy. None means an explicitly
/// noninteractive, immutable pixel publication, not permission to automatically offload a control.</summary>
[Flags]
public enum CompositionContentRequirements { None = 0, Input = 1, Semantics = 2, Layout = 4, PerFramePainting = 8, All = 15 }

/// <summary>Optional declaration implemented by a composition FEATURE, not by the scene compositor.
/// Existing third-party features remain usable directly; absent declarations are not guessed.</summary>
public interface IIndependentCompositionCapabilitiesProvider
{
    IndependentCompositionCapabilities IndependentCapabilities { get; }
}

/// <summary>Immutable supported operation set. Not a readiness, free-memory or GPU-promotion promise.
/// Bounds/budgets and current surface generation are still checked atomically by the backend.</summary>
public sealed class IndependentCompositionCapabilities
{
    public static IndependentCompositionCapabilities PlatformClock { get; } = new(IndependentCompositionExecution.PlatformClock);
    public static IndependentCompositionCapabilities DedicatedGpuThread { get; } = new(IndependentCompositionExecution.DedicatedGpuThread,
        IndependentCompositionProperties.All, IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames, IndependentCompositionEasings.All, IndependentCompositionEasings.All);
    public static IndependentCompositionCapabilities UiThread { get; } = new(IndependentCompositionExecution.UiThread);
    public IndependentCompositionExecution Execution { get; }
    public IndependentCompositionProperties Properties { get; }
    public IndependentCompositionAnimationFeatures AnimationFeatures { get; }
    public IndependentCompositionEasings Easings { get; }
    /// <summary>Curves preserving shared CompositionEasing semantics, rather than sampled or Bezier approximations.
    /// Normal native numeric precision still applies. Undeclared nonlinear equivalence is never assumed.</summary>
    public IndependentCompositionEasings ExactEasings { get; }
    public IndependentCompositionCapabilities(IndependentCompositionExecution execution,
        IndependentCompositionProperties properties = IndependentCompositionProperties.All,
        IndependentCompositionAnimationFeatures animationFeatures = IndependentCompositionAnimationFeatures.All,
        IndependentCompositionEasings easings = IndependentCompositionEasings.All)
        : this(execution, properties, animationFeatures, easings, easings & IndependentCompositionEasings.Linear) { }

    public IndependentCompositionCapabilities(IndependentCompositionExecution execution, IndependentCompositionProperties properties,
        IndependentCompositionAnimationFeatures animationFeatures, IndependentCompositionEasings easings,
        IndependentCompositionEasings exactEasings)
    {
        if (execution < IndependentCompositionExecution.PlatformClock || execution > IndependentCompositionExecution.UiThread)
            throw new ArgumentOutOfRangeException(nameof(execution));
        if ((properties & ~(IndependentCompositionProperties.All | IndependentCompositionProperties.Projection)) != 0) throw new ArgumentOutOfRangeException(nameof(properties));
        if ((animationFeatures & ~(IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames)) != 0) throw new ArgumentOutOfRangeException(nameof(animationFeatures));
        if ((easings & ~IndependentCompositionEasings.All) != 0) throw new ArgumentOutOfRangeException(nameof(easings));
        if ((exactEasings & ~easings) != 0) throw new ArgumentOutOfRangeException(nameof(exactEasings));
        Execution = execution; Properties = properties; AnimationFeatures = animationFeatures; Easings = easings; ExactEasings = exactEasings;
    }
    public bool SupportsExact(IndependentDoubleAnimation animation)
        => Supports(animation) && (ExactEasings & EasingFlag(animation.Easing)) != 0;

    private static IndependentCompositionEasings EasingFlag(CompositionEasing easing) => easing switch
    {
        CompositionEasing.Linear => IndependentCompositionEasings.Linear,
        CompositionEasing.EaseIn => IndependentCompositionEasings.EaseIn,
        CompositionEasing.EaseOut => IndependentCompositionEasings.EaseOut,
        CompositionEasing.EaseInOut => IndependentCompositionEasings.EaseInOut,
        _ => IndependentCompositionEasings.None
    };
    public bool Supports(IndependentDoubleAnimation animation)
    {
        if (animation is null) throw new ArgumentNullException(nameof(animation));
        var property = animation.Property;
        var flag = ReferenceEquals(property, CompositionVisual.OpacityProperty) ? IndependentCompositionProperties.Opacity :
            ReferenceEquals(property, CompositionVisual.OffsetXProperty) ? IndependentCompositionProperties.OffsetX :
            ReferenceEquals(property, CompositionVisual.OffsetYProperty) ? IndependentCompositionProperties.OffsetY :
            ReferenceEquals(property, CompositionVisual.ScaleXProperty) ? IndependentCompositionProperties.ScaleX :
            ReferenceEquals(property, CompositionVisual.ScaleYProperty) ? IndependentCompositionProperties.ScaleY :
            ReferenceEquals(property, CompositionVisual.RotationAngleProperty) ? IndependentCompositionProperties.RotationAngle :
            ReferenceEquals(property, CompositionVisual.RotationAngleXProperty) ? IndependentCompositionProperties.RotationAngleX :
            ReferenceEquals(property, CompositionVisual.RotationAngleYProperty) ? IndependentCompositionProperties.RotationAngleY :
            ReferenceEquals(property, CompositionVisual.PerspectiveDepthProperty) ? IndependentCompositionProperties.PerspectiveDepth :
            ReferenceEquals(property, CompositionVisual.CenterPointXProperty) || ReferenceEquals(property, CompositionVisual.CenterPointYProperty) ? IndependentCompositionProperties.CenterPoint :
            IndependentCompositionProperties.None;
        var required = IndependentCompositionAnimationFeatures.None;
        if (animation.Delay > TimeSpan.Zero) required |= IndependentCompositionAnimationFeatures.Delay;
        if (animation.IterationCount > 1) required |= IndependentCompositionAnimationFeatures.Repeat;
        if (animation.AutoReverse) required |= IndependentCompositionAnimationFeatures.AutoReverse;
        if (animation.HoldFinalValue) required |= IndependentCompositionAnimationFeatures.HoldFinalValue;
        if (animation.KeyFrames.Count > 0) required |= IndependentCompositionAnimationFeatures.KeyFrames;
        var easing = EasingFlag(animation.Easing);
        return flag != 0 && easing != 0 && (Properties & flag) == flag && (AnimationFeatures & required) == required && (Easings & easing) == easing;
    }
}
