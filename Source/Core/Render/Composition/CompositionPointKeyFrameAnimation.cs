using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Reusable two-axis builder; shares timestamp, playback controls and cancellation.</summary>
public sealed class CompositionPointKeyFrameAnimation : CompositionObject
{
    internal CompositionDoubleKeyFrameAnimation X { get; }
    internal CompositionDoubleKeyFrameAnimation Y { get; }
    internal CompositionPointKeyFrameAnimation(MxuiCompositor compositor) : base(compositor)
    { X = compositor.CreateDoubleKeyFrameAnimation(); Y = compositor.CreateDoubleKeyFrameAnimation(); }
    public TimeSpan Duration { get { CheckAccess(); return X.Duration; } set { CheckAccess(); X.Duration = Y.Duration = value; } }
    public TimeSpan Delay { get { CheckAccess(); return X.Delay; } set { CheckAccess(); X.Delay = Y.Delay = value; } }
    public int IterationCount { get { CheckAccess(); return X.IterationCount; } set { CheckAccess(); X.IterationCount = Y.IterationCount = value; } }
    public bool AutoReverse { get { CheckAccess(); return X.AutoReverse; } set { CheckAccess(); X.AutoReverse = Y.AutoReverse = value; } }
    public bool HoldFinalValue { get { CheckAccess(); return X.HoldFinalValue; } set { CheckAccess(); X.HoldFinalValue = Y.HoldFinalValue = value; } }
    public CompositionEasing Easing { get { CheckAccess(); return X.Easing; } set { CheckAccess(); X.Easing = Y.Easing = value; } }
    public IAnimationEasing? EasingFunction { get { CheckAccess(); return X.EasingFunction; } set { CheckAccess(); X.EasingFunction = Y.EasingFunction = value; } }
    public void InsertKeyFrame(double progress, Point value, IAnimationEasing? easing = null)
    { CheckAccess(); CompositionVisual.Finite(value.X); CompositionVisual.Finite(value.Y); X.InsertKeyFrame(progress, value.X, easing); Y.InsertKeyFrame(progress, value.Y, easing); }
    protected override void DisposeCore() { X.Dispose(); Y.Dispose(); }
}
