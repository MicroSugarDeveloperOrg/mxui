using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

public enum DrawingTransformAnimationKind { None, Translation, AxisAlignedScale, Projection }

/// <summary>Pure mathematical analysis, NOT permission to start a native layer. Even compatible
/// scalar interpolation still needs synchronized clocks, origin, swept clipping and raster proofs.
/// No application easing/interpolation delegate is evaluated and no target is retained.</summary>
public sealed class DrawingTransformAnimationAnalysis
{
    public DrawingTransformAnimationKind Kind { get; }
    public DrawingAnimationOffloadReason Reason { get; }
    public string Explanation { get; }
    /// <summary>Two endpoint matrix paths can be expressed with one common scalar progress.
    /// This does not mean separately started native scalar animations are equivalent.</summary>
    public bool IsScalarCompatible => Reason == DrawingAnimationOffloadReason.TransformPublicationRequired;
    /// <summary>Scaling fixed pixels needs a separate equivalence proof against shared rerasterization.</summary>
    public bool RequiresRasterizationProof => Kind == DrawingTransformAnimationKind.AxisAlignedScale;
    public DrawingTransform From { get; }
    public DrawingTransform To { get; }
    /// <summary>Projection only: the animated Rotate3DTransform angle and its two keyframe values (degrees).</summary>
    public BindableProperty<Rotate3DTransform, double>? ProjectionAngle { get; }
    public double FromAngle { get; }
    public double ToAngle { get; }
    private DrawingTransformAnimationAnalysis(DrawingAnimationOffloadReason reason,
        DrawingTransformAnimationKind kind = DrawingTransformAnimationKind.None,
        DrawingTransform from = default, DrawingTransform to = default, string subject = "RenderTransform")
    {
        Reason = reason; Kind = kind; From = from; To = to;
        Explanation = IsScalarCompatible
            ? kind + ": exact common-progress " + (kind == DrawingTransformAnimationKind.Projection ? "angle" : "matrix") +
                " path; native publication/synchronization" + (RequiresRasterizationProof ? "/rasterization" : "") + " proof is still required."
            : subject + ": " + reason;
    }
    private DrawingTransformAnimationAnalysis(BindableProperty<Rotate3DTransform, double> angle, double from, double to)
        : this(DrawingAnimationOffloadReason.TransformPublicationRequired, DrawingTransformAnimationKind.Projection)
    { ProjectionAngle = angle; FromAngle = from; ToAngle = to; }

    /// <summary>A <see cref="DrawingStyleAnimation.ForProjection"/> declaration: one fixed two-keyframe AngleX or AngleY
    /// curve with a natively representable timing. Geometry (sweep, viewer side, magnification) is proven separately.</summary>
    public static DrawingTransformAnimationAnalysis AnalyzeProjection(DrawingStyleAnimation declaration)
    {
        if (declaration is null) throw new ArgumentNullException(nameof(declaration));
        DrawingTransformAnimationAnalysis Fail(DrawingAnimationOffloadReason reason) => new(reason, subject: "RenderTransformSource");
        if (declaration.ProjectionAngle is not { } angle) return Fail(DrawingAnimationOffloadReason.UnmappedProperty);
        if (!ReferenceEquals(angle, Rotate3DTransform.AngleXProperty) && !ReferenceEquals(angle, Rotate3DTransform.AngleYProperty))
            return Fail(DrawingAnimationOffloadReason.UnmappedProperty);
        var timeline = declaration.IndependentTimeline;
        if (timeline is null) return Fail(DrawingAnimationOffloadReason.UnsupportedTimeline);
        if (timeline.Keyframes.Count != 2) return Fail(DrawingAnimationOffloadReason.MultipleKeyframes);
        var timing = timeline.Timing;
        if (timing.IsInfinite) return Fail(DrawingAnimationOffloadReason.InfiniteTimeline);
        if (timing.EasingFunction is not null || timeline.Keyframes[1].Easing is not null) return Fail(DrawingAnimationOffloadReason.CustomEasing);
        if (declaration.StartsPaused) return Fail(DrawingAnimationOffloadReason.InitiallyPaused);
        if (timing.Delay > TimeSpan.Zero && (declaration.FillMode & DrawingAnimationFillMode.Backward) == 0)
            return Fail(DrawingAnimationOffloadReason.DelayWithoutBackwardFill);
        if (timing.IterationsPerLeg && timing.AutoReverse && timing.RepeatCount > 1 && timing.RepeatCount % 2 != 0)
            return Fail(DrawingAnimationOffloadReason.PartialAlternateCycle);
        var from = timeline.Keyframes[0].Value; var to = timeline.Keyframes[1].Value;
        if (!Finite(from) || !Finite(to) || Math.Abs(from) > 1e6 || Math.Abs(to) > 1e6) return Fail(DrawingAnimationOffloadReason.InvalidNativeValue);
        return new(angle, from, to);
    }

    public static DrawingTransformAnimationAnalysis Analyze(DrawingStyleAnimation declaration)
    {
        if (declaration is null) throw new ArgumentNullException(nameof(declaration));
        if (!ReferenceEquals(declaration.Property, DrawingElement.RenderTransformProperty))
            return new(DrawingAnimationOffloadReason.UnmappedProperty);
        var timeline = declaration.TransformTimeline;
        if (timeline is null) return new(DrawingAnimationOffloadReason.UnsupportedTimeline);
        if (timeline.Keyframes.Count != 2) return new(DrawingAnimationOffloadReason.MultipleKeyframes);
        var timing = timeline.Timing;
        if (timing.IsInfinite) return new(DrawingAnimationOffloadReason.InfiniteTimeline);
        if (timing.EasingFunction is not null || timeline.Keyframes[1].Easing is not null)
            return new(DrawingAnimationOffloadReason.CustomEasing);
        if (declaration.StartsPaused) return new(DrawingAnimationOffloadReason.InitiallyPaused);
        if (timing.Delay > TimeSpan.Zero && (declaration.FillMode & DrawingAnimationFillMode.Backward) == 0)
            return new(DrawingAnimationOffloadReason.DelayWithoutBackwardFill);
        if (timing.IterationsPerLeg && timing.AutoReverse && timing.RepeatCount > 1 && timing.RepeatCount % 2 != 0)
            return new(DrawingAnimationOffloadReason.PartialAlternateCycle);
        var from = timeline.Keyframes[0].Value; var to = timeline.Keyframes[1].Value;
        // Exact comparisons: even tiny shear/rotation terms must not silently disappear.
        if (from.M12 != 0 || from.M21 != 0 || to.M12 != 0 || to.M21 != 0)
            return new(DrawingAnimationOffloadReason.NonAxisAlignedTransform);
        if (from.M11 <= 0 || from.M22 <= 0 || to.M11 <= 0 || to.M22 <= 0)
            return new(DrawingAnimationOffloadReason.ReflectedTransform);
        try
        {
            foreach (var endpoint in new[] { from, to })
            {
                IndependentDoubleAnimation.ValidateValue(CompositionVisual.ScaleXProperty, endpoint.M11);
                IndependentDoubleAnimation.ValidateValue(CompositionVisual.ScaleYProperty, endpoint.M22);
                IndependentDoubleAnimation.ValidateValue(CompositionVisual.OffsetXProperty, endpoint.OffsetX);
                IndependentDoubleAnimation.ValidateValue(CompositionVisual.OffsetYProperty, endpoint.OffsetY);
            }
        }
        catch (ArgumentException) { return new(DrawingAnimationOffloadReason.InvalidNativeValue); }
        // Endpoints remain in declaration order; reverse changes timing, not the swept region.
        return new(DrawingAnimationOffloadReason.TransformPublicationRequired,
            from.M11 == 1 && from.M22 == 1 && to.M11 == 1 && to.M22 == 1
                ? DrawingTransformAnimationKind.Translation : DrawingTransformAnimationKind.AxisAlignedScale, from, to);
    }

    /// <summary>Conservative union of all animated local ink for a FIXED logical-coordinate origin.
    /// Does not include baseline/fill states, live transform sources, effects, ancestor clips or DPI
    /// alignment. Callers must prove those separately; false leaves bounds empty.</summary>
    public bool TryGetSweptBounds(Rect ink, Point origin, out Rect bounds)
    {
        bounds = default;
        if (!IsScalarCompatible || !Finite(ink.X) || !Finite(ink.Y) || !Finite(ink.Width) || !Finite(ink.Height) ||
            ink.Width < 0 || ink.Height < 0 || !Finite(ink.Right) || !Finite(ink.Bottom) ||
            !Finite(origin.X) || !Finite(origin.Y)) return false;
        var left = double.PositiveInfinity; var top = double.PositiveInfinity;
        var right = double.NegativeInfinity; var bottom = double.NegativeInfinity;
        foreach (var endpoint in new[] { From, To })
        {
            // Same origin compensation as IDrawingResolvedTransform, without evaluating the timeline.
            var offsetX = endpoint.OffsetX + origin.X - endpoint.M11 * origin.X;
            var offsetY = endpoint.OffsetY + origin.Y - endpoint.M22 * origin.Y;
            var x1 = endpoint.M11 * ink.Left + offsetX; var x2 = endpoint.M11 * ink.Right + offsetX;
            var y1 = endpoint.M22 * ink.Top + offsetY; var y2 = endpoint.M22 * ink.Bottom + offsetY;
            if (!Finite(x1) || !Finite(x2) || !Finite(y1) || !Finite(y2)) return false;
            left = Math.Min(left, x1); right = Math.Max(right, x2);
            top = Math.Min(top, y1); bottom = Math.Max(bottom, y2);
        }
        if (!Finite(right - left) || !Finite(bottom - top)) return false;
        bounds = new(left, top, right - left, bottom - top); return true;
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
