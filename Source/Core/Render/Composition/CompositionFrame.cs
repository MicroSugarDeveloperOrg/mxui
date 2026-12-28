namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Immutable structural/presentation snapshot. Resource payloads remain backend/generation bound.</summary>
public sealed class CompositionFrame
{
    public long Version { get; }
    public long Generation { get; }
    public IReadOnlyList<CompositionVisualSnapshot> Visuals { get; }
    public IReadOnlyList<CompositionAnimationSnapshot> Animations { get; }
    public bool IsPaused { get; }
    internal CompositionFrame(long version, long generation, CompositionVisualSnapshot[] visuals,
        CompositionAnimationSnapshot[] animations, bool paused)
    { Version = version; Generation = generation; Visuals = Array.AsReadOnly(visuals); Animations = Array.AsReadOnly(animations); IsPaused = paused; }
}

/// <summary>Typed immutable timeline metadata for a future eligible native animation consumer.
/// Shared fallback samples the same timeline on the UI clock; this descriptor is not a GPU claim.</summary>
public sealed class CompositionAnimationSnapshot
{
    public long AnimationId { get; }
    public long VisualId { get; }
    public CompositionProperty<double> Property { get; }
    public IReadOnlyList<KeyValuePair<double, double>> KeyFrames { get; }
    public TimeSpan Duration { get; }
    public TimeSpan Delay { get; }
    public TimeSpan Elapsed { get; }
    public int IterationCount { get; }
    public bool AutoReverse { get; }
    public bool HoldFinalValue { get; }
    public bool IsCompleted { get; }
    public CompositionEasing Easing { get; }
    public double BaseValue { get; }
    public bool IsPaused { get; }
    public double SpeedRatio { get; }
    public MicroSugar.Mxui.Animations.IAnimationEasing? EasingFunction { get; }
    public IReadOnlyList<MicroSugar.Mxui.Animations.IAnimationEasing?> SegmentEasing { get; }
    internal CompositionAnimationSnapshot(CompositionAnimationHandle handle)
    {
        IsPaused = handle.IsPaused; SpeedRatio = handle.SpeedRatio;
        EasingFunction = handle.Timeline.EasingFunction; SegmentEasing = handle.Timeline.SegmentEasing;
        AnimationId = handle.Id; VisualId = handle.Visual.Id; Property = handle.Property;
        KeyFrames = handle.Timeline.KeyFrames; Duration = handle.Timeline.Duration; Delay = handle.Timeline.Delay;
        Elapsed = TimeSpan.FromTicks(handle.Elapsed); IterationCount = handle.Timeline.Iterations;
        AutoReverse = handle.Timeline.AutoReverse; HoldFinalValue = handle.Timeline.Hold;
        Easing = handle.Timeline.Easing; IsCompleted = handle.IsCompleted; BaseValue = handle.BaseValue;
    }
}

public sealed class CompositionVisualSnapshot
{
    public long Id { get; }
    public long? ParentId { get; }
    public Rect Bounds { get; }
    public DrawingTransform Transform { get; }
    public double Opacity { get; }
    public Rect? Clip { get; }
    /// <summary>Stable content identity/version, independent of presentation-only frame changes.</summary>
    public long? DrawingSurfaceId { get; }
    public long DrawingContentVersion { get; }
    public bool IsLayer { get; }
    public CompositionCommandList? Content { get; }
    public IGpuSurfaceLease? GpuSurface { get; }
    public long GpuFrameVersion { get; }
    internal CompositionVisualSnapshot(CompositionVisual visual)
    {
        Id = visual.Id; ParentId = visual.Parent?.Id; Bounds = visual.Bounds;
        Transform = visual.Transform; Opacity = visual.Opacity; IsLayer = visual is CompositionLayerVisual;
        Clip = visual.Clip;
        var drawing = (visual as CompositionSurfaceVisual)?.Surface is { IsDisposed: false } live ? live : null;
        DrawingSurfaceId = drawing?.Id; DrawingContentVersion = drawing?.ContentVersion ?? 0;
        Content = drawing?.Content;
        GpuSurface = (visual as CompositionGpuSurfaceVisual)?.Surface;
        GpuFrameVersion = GpuSurface?.FrameVersion ?? 0;
    }
}
