using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Shared snapshot-specific transform geometry proof; matrix analysis remains mathematical.
/// Includes underlying cancel/fill values, all moving snapshot pixels, DPI alignment, clipping,
/// stacking and allocation budget. No target, painter or timeline delegate is retained.</summary>
internal sealed class DrawingTransformSnapshotPlan
{
    private IndependentDoubleAnimation[] _requests = Array.Empty<IndependentDoubleAnimation>();
    private IndependentCompositionBaseline[] _baselines = Array.Empty<IndependentCompositionBaseline>();
    public bool IsEligible { get; private set; }
    public string Reason { get; private set; } = "TransformPublicationRequired";
    public IReadOnlyList<IndependentDoubleAnimation> Requests => Array.AsReadOnly(IsEligible ? _requests : Array.Empty<IndependentDoubleAnimation>());
    public IReadOnlyList<IndependentCompositionBaseline> Baselines => Array.AsReadOnly(IsEligible ? _baselines : Array.Empty<IndependentCompositionBaseline>());
    public Rect LocalBounds { get; private set; }
    public Rect SurfaceBounds { get; private set; }
    public Rect MovementBounds { get; private set; }
    internal DrawingTransform BaselineTransform { get; private set; }
    internal DrawingTransform From { get; private set; }
    internal DrawingTransform To { get; private set; }
    internal bool IncludesScale { get; private set; }
    internal bool LiveInput { get; private set; }
    internal DrawingAnimationRasterization Rasterization { get; private set; }
    private Point _origin;
    private RelativePoint _relativeOrigin;
    private Size _size;
    internal DrawingCompositionPublication Publication => DrawingCompositionPublication.ForSubtree(SurfaceBounds, LocalBounds, liveTransform: LiveInput).WithTransform(this);

    internal static DrawingTransformSnapshotPlan Analyze(DrawingScene scene, DrawingElement target,
        IReadOnlyList<DrawingStyleAnimation> declarations, bool allowScale)
    {
        if (scene is null) throw new ArgumentNullException(nameof(scene));
        if (target is null) throw new ArgumentNullException(nameof(target));
        var plan = new DrawingTransformSnapshotPlan { Rasterization = DrawingComposition.GetRasterization(target) };
        plan.LiveInput = scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>() is
            IIndependentCompositionPresentedInputCapabilities { SupportsPresentedTransforms: true } and
            IIndependentCompositionContentCapabilitiesProvider { SupportsContentUpdates: true };
        var original = DrawingAnimationOffloadPlan.Analyze(declarations, target, CompositionContentRequirements.None,
            DrawingAnimationControlRequirements.PauseResume, plan.LiveInput);
        var index = -1; DrawingTransformAnimationAnalysis? projection = null;
        for (var i = 0; i < declarations.Count; i++)
        {
            var entry = original.Entries[i];
            if (entry.Reason == DrawingAnimationOffloadReason.TransformPublicationRequired &&
                entry.TransformAnalysis is { IsScalarCompatible: true } transform &&
                (allowScale || transform.Kind is DrawingTransformAnimationKind.Translation or DrawingTransformAnimationKind.Projection))
            {
                if (index >= 0) { plan.Reason = "TransformPublicationRequired: a group publishes one transform or projection declaration."; return plan; }
                index = i; plan.From = transform.From; plan.To = transform.To;
                plan.IncludesScale = transform.Kind == DrawingTransformAnimationKind.AxisAlignedScale;
                if (transform.Kind == DrawingTransformAnimationKind.Projection) projection = transform;
            }
            else if (entry.Reason != DrawingAnimationOffloadReason.Convertible)
            { plan.Reason = entry.Explanation; return plan; }
        }
        if (index < 0) { plan.Reason = "TransformPublicationRequired: the complete group has no compatible transform."; return plan; }
        if (projection is not null) { plan.AnalyzeProjection(scene, target, declarations, index, projection); return plan; }
        plan.BaselineTransform = (DrawingTransform)target.GetValueWithoutAnimation(DrawingElement.RenderTransformProperty)!;
        if (plan.Rasterization == DrawingAnimationRasterization.CachedPixels &&
            new[] { plan.From, plan.To, plan.BaselineTransform }.Any(value => value.M11 < .5 || value.M11 > 2 || value.M22 < .5 || value.M22 > 2))
        { plan.Reason = "Cached-pixel scale must remain within 0.5..2 of the capture DPI; use shared rerasterization outside this quality envelope."; return plan; }
        plan.IncludesScale |= allowScale && !Translation(plan.BaselineTransform);
        plan._relativeOrigin = target.RenderTransformOrigin;
        plan._size = new Size(target.LayoutRect.Width, target.LayoutRect.Height);
        plan._origin = plan._relativeOrigin.ToPixels(plan._size);
        if (!(allowScale ? AxisAligned(plan.BaselineTransform) : Translation(plan.BaselineTransform)) || target.RenderTransformSource is not null ||
            !((IDrawingPresentationState)target).PresentationTransform.IsIdentity)
        { plan.Reason = "TransformPublicationRequired: baseline/live/presentation transform is not fixed and compatible."; return plan; }
        try
        {
            // Resolve aligned ink BEFORE computing layer-local top-left compensation.
            // Publication qualification uses the same movement proof for scale and translation.
            var analysis = DrawingSubtreeSnapshot.Analyze(scene, target, plan);
            if (!analysis.IsEligible) { plan.Reason = analysis.Reason; return plan; }
            plan.LocalBounds = analysis.LocalBounds; plan.SurfaceBounds = analysis.SurfaceBounds;
            var requests = new List<IndependentDoubleAnimation>(); var baselines = new List<IndependentCompositionBaseline>();
            for (var i = 0; i < declarations.Count; i++)
            {
                if (i == index)
                {
                    var from = plan.LayerOffset(plan.From); var to = plan.LayerOffset(plan.To); var baseline = plan.LayerOffset(plan.BaselineTransform);
                    requests.Add(Curve(declarations[i], CompositionVisual.OffsetXProperty, from.X, to.X));
                    requests.Add(Curve(declarations[i], CompositionVisual.OffsetYProperty, from.Y, to.Y));
                    baselines.Add(new(CompositionVisual.OffsetXProperty, baseline.X));
                    baselines.Add(new(CompositionVisual.OffsetYProperty, baseline.Y));
                    if (plan.IncludesScale)
                    {
                        requests.Add(Curve(declarations[i], CompositionVisual.ScaleXProperty, plan.From.M11, plan.To.M11));
                        requests.Add(Curve(declarations[i], CompositionVisual.ScaleYProperty, plan.From.M22, plan.To.M22));
                        baselines.Add(new(CompositionVisual.ScaleXProperty, plan.BaselineTransform.M11));
                        baselines.Add(new(CompositionVisual.ScaleYProperty, plan.BaselineTransform.M22));
                    }
                }
                else
                {
                    var scalar = DrawingAnimationOffloadPlan.Analyze(new[] { declarations[i] }, target, CompositionContentRequirements.None);
                    requests.Add(scalar.Requests.Single()); baselines.Add(scalar.Baselines.Single());
                }
            }
            // Snapshot painting excludes root opacity. Preserve it even without an opacity declaration.
            if (!requests.Any(request => ReferenceEquals(request.Property, CompositionVisual.OpacityProperty)))
            {
                var opacity = (double)target.GetValueWithoutAnimation(DrawingElement.OpacityProperty)!;
                requests.Add(Curve(declarations[index], CompositionVisual.OpacityProperty, opacity, opacity));
                baselines.Add(new(CompositionVisual.OpacityProperty, opacity));
            }
            plan._requests = requests.ToArray(); plan._baselines = baselines.ToArray();
            if (!plan.TryGetMovementBounds(plan.SurfaceBounds, scene.SurfaceInfo!, out var movement))
            { plan.Reason = "Complete transform movement bounds are not representable."; return plan; }
            plan.MovementBounds = movement;
            var info = IndependentDoubleAnimation.ValidateBounds(plan.SurfaceBounds, scene.SurfaceInfo!);
            if (checked((long)info.PixelWidth * info.PixelHeight * 8) > scene.LayerBudgetBytes)
            { plan.Reason = "Transform snapshot allocation budget exceeded."; return plan; }
            plan.IsEligible = true;
            plan.Reason = plan.Rasterization == DrawingAnimationRasterization.CachedPixels
                ? "Fixed transform geometry and 0.5..2 cached-pixel quality envelope verified; synchronized texture transforms are required."
                : "Complete fixed transform snapshot geometry proof; a synchronized pixel-equivalent backend is still required.";
        }
        catch (ArgumentException error) { plan.Reason = error.Message; }
        catch (OverflowException) { plan.Reason = "Transform snapshot numeric/allocation budget overflow."; }
        return plan;
    }

    internal bool MatchesTarget(DrawingElement target) => IsProjection ? MatchesProjection(target) : target.RenderTransformSource is null &&
        DrawingComposition.GetRasterization(target) == Rasterization &&
        ((DrawingTransform)target.GetValueWithoutAnimation(DrawingElement.RenderTransformProperty)!).Equals(BaselineTransform) &&
        (!IncludesScale || target.RenderTransformOrigin.Equals(_relativeOrigin) &&
            target.LayoutRect.Width == _size.Width && target.LayoutRect.Height == _size.Height) &&
        ((IDrawingPresentationState)target).PresentationTransform.IsIdentity;
    private Point LayerOffset(DrawingTransform transform) => new(
        transform.OffsetX + (transform.M11 - 1) * (LocalBounds.X - _origin.X),
        transform.OffsetY + (transform.M22 - 1) * (LocalBounds.Y - _origin.Y));
    internal bool TryGetMovementBounds(Rect capture, RenderSurfaceInfo info, out Rect movement)
    {
        if (IsProjection) return TryGetProjectionMovement(capture, info, out movement);
        movement = default;
        var result = capture; // Creation/hidden state is bounded as well as animation/fill/cancel states.
        foreach (var transform in new[] { From, To, BaselineTransform })
        {
            // During initial qualification LocalBounds is not assigned yet: derive it
            // from aligned capture and the target's layout origin stored below.
            var localX = capture.X - _layoutOrigin.X; var localY = capture.Y - _layoutOrigin.Y;
            var moved = new Rect(capture.X + transform.OffsetX + (transform.M11 - 1) * (localX - _origin.X),
                capture.Y + transform.OffsetY + (transform.M22 - 1) * (localY - _origin.Y),
                capture.Width * transform.M11, capture.Height * transform.M22);
            if (!Valid(moved)) return false;
            result = DrawingEffectBounds.Union(result, moved);
        }
        result = DrawingSubtreeSnapshot.AlignPixels(result, info);
        if (!Valid(result)) return false;
        movement = result; return true;
    }
    public IndependentCompositionSelection SelectBackend(IRenderSurfaceIndependentCompositionFeature? independent,
        IRenderSurfaceNativeCompositionFeature? native = null)
        => !IsEligible ? IndependentCompositionSelection.Shared(Reason) :
            IsProjection ? IndependentCompositionSelection.SelectExactProjectionGroup(independent, native, Requests) :
            Rasterization == DrawingAnimationRasterization.CachedPixels ?
            IndependentCompositionSelection.SelectTextureTransformGroup(independent, native, Requests) : IncludesScale ?
            IndependentCompositionSelection.SelectExactTransformGroup(independent, native, Requests) :
            IndependentCompositionSelection.SelectExactTranslationGroup(independent, native, Requests);

    private Point _layoutOrigin;
    internal void SetLayoutOrigin(double x, double y) => _layoutOrigin = new Point(x, y);

    // ---- 3D projection: one fixed AngleX / AngleY flip of a single Rotate3DTransform about RenderTransformOrigin ----
    internal bool IsProjection { get; private set; }
    private Rotate3DTransform? _projection;
    private BindableProperty<Rotate3DTransform, double>? _angle;
    private double _fromAngle, _toAngle, _baseAngle, _fixedAngle, _depth;
    private string? _projectionFailure;
    // Perspective magnification 1 / w stays within the cached-pixel quality envelope (2x); w <= 0 is behind the viewer.
    private const double ProjectionMinimumW = .5;
    private bool AnimatesX => ReferenceEquals(_angle, Rotate3DTransform.AngleXProperty);

    private void AnalyzeProjection(DrawingScene scene, DrawingElement target, IReadOnlyList<DrawingStyleAnimation> declarations,
        int index, DrawingTransformAnimationAnalysis analysis)
    {
        // Interactive content needs the presented homography for input; otherwise only non-interactive content qualifies.
        IsProjection = true;
        LiveInput = scene.GetRenderFeature<IRenderSurfaceIndependentCompositionFeature>() is
            IIndependentCompositionPresentedProjectionCapabilities { SupportsPresentedProjections: true } and
            IIndependentCompositionContentCapabilitiesProvider { SupportsContentUpdates: true };
        if (target.RenderTransformSource is not Rotate3DTransform projection)
        { Reason = "ProjectiveTransform: the RenderTransformSource must be a single Rotate3DTransform."; return; }
        var angle = analysis.ProjectionAngle!;
        var other = ReferenceEquals(angle, Rotate3DTransform.AngleXProperty) ? Rotate3DTransform.AngleYProperty : Rotate3DTransform.AngleXProperty;
        foreach (var fixedProperty in new[] { other, Rotate3DTransform.AngleZProperty, Rotate3DTransform.CenterXProperty,
            Rotate3DTransform.CenterYProperty, Rotate3DTransform.CenterZProperty, Rotate3DTransform.DepthProperty })
            if (projection.GetValueSourceWithoutAnimation(fixedProperty) == ValueSource.Binding || projection.GetValueSource(fixedProperty) == ValueSource.Animation)
            { Reason = "ProjectionNotFixed: " + fixedProperty.Name + " is bound or animated during the flip."; return; }
        if (projection.AngleZ != 0 || projection.CenterX != 0 || projection.CenterY != 0 || projection.CenterZ != 0)
        { Reason = "ProjectionNotFixed: AngleZ, CenterX, CenterY and CenterZ must be 0 (rotation about RenderTransformOrigin)."; return; }
        _projection = projection; _angle = angle; _fromAngle = analysis.FromAngle; _toAngle = analysis.ToAngle;
        _baseAngle = (double)projection.GetValueWithoutAnimation(angle)!; _fixedAngle = projection.GetValue(other); _depth = projection.Depth;
        BaselineTransform = (DrawingTransform)target.GetValueWithoutAnimation(DrawingElement.RenderTransformProperty)!;
        From = To = BaselineTransform;
        if (!Translation(BaselineTransform) || !((IDrawingPresentationState)target).PresentationTransform.IsIdentity)
        { Reason = "TransformPublicationRequired: the baseline RenderTransform must be a fixed translation and the presentation transform identity."; return; }
        _relativeOrigin = target.RenderTransformOrigin;
        _size = new Size(target.LayoutRect.Width, target.LayoutRect.Height);
        _origin = _relativeOrigin.ToPixels(_size);
        try
        {
            // The snapshot is the flat (unprojected) subtree; the layer applies the projection.
            var snapshot = DrawingSubtreeSnapshot.Analyze(scene, target, this);
            if (!snapshot.IsEligible) { Reason = _projectionFailure ?? snapshot.Reason; return; }
            LocalBounds = snapshot.LocalBounds; SurfaceBounds = snapshot.SurfaceBounds;
            var declaration = declarations[index];
            var requests = new List<IndependentDoubleAnimation>(); var baselines = new List<IndependentCompositionBaseline>();
            var animated = AnimatesX ? CompositionVisual.RotationAngleXProperty : CompositionVisual.RotationAngleYProperty;
            requests.Add(Curve(declaration, animated, _fromAngle, _toAngle)); baselines.Add(new(animated, _baseAngle));
            // Fixed layer parameters travel as constant curves of the same group (common time origin and restore).
            void Fixed(CompositionProperty<double> property, double value)
            { requests.Add(Curve(declaration, property, value, value)); baselines.Add(new(property, value)); }
            Fixed(AnimatesX ? CompositionVisual.RotationAngleYProperty : CompositionVisual.RotationAngleXProperty, _fixedAngle);
            Fixed(CompositionVisual.PerspectiveDepthProperty, _depth);
            Fixed(CompositionVisual.CenterPointXProperty, _origin.X - LocalBounds.X);
            Fixed(CompositionVisual.CenterPointYProperty, _origin.Y - LocalBounds.Y);
            Fixed(CompositionVisual.OffsetXProperty, BaselineTransform.OffsetX);
            Fixed(CompositionVisual.OffsetYProperty, BaselineTransform.OffsetY);
            for (var i = 0; i < declarations.Count; i++)
            {
                if (i == index) continue;
                var scalar = DrawingAnimationOffloadPlan.Analyze(new[] { declarations[i] }, target, CompositionContentRequirements.None);
                requests.Add(scalar.Requests.Single()); baselines.Add(scalar.Baselines.Single());
            }
            // Snapshot painting excludes root opacity. Preserve it even without an opacity declaration.
            if (!requests.Any(request => ReferenceEquals(request.Property, CompositionVisual.OpacityProperty)))
                Fixed(CompositionVisual.OpacityProperty, (double)target.GetValueWithoutAnimation(DrawingElement.OpacityProperty)!);
            _requests = requests.ToArray(); _baselines = baselines.ToArray();
            if (!TryGetMovementBounds(SurfaceBounds, scene.SurfaceInfo!, out var movement))
            { Reason = _projectionFailure ?? "Complete projection sweep bounds are not representable."; return; }
            MovementBounds = movement;
            var info = IndependentDoubleAnimation.ValidateBounds(SurfaceBounds, scene.SurfaceInfo!);
            if (checked((long)info.PixelWidth * info.PixelHeight * 8) > scene.LayerBudgetBytes)
            { Reason = "Projection snapshot allocation budget exceeded."; return; }
            IsEligible = true;
            Reason = "Fixed 3D projection sweep verified (viewer side, 2x magnification envelope, swept clip); an exact synchronized projection backend is still required.";
        }
        catch (ArgumentException error) { Reason = error.Message; }
        catch (OverflowException) { Reason = "Projection snapshot numeric/allocation budget overflow."; }
    }

    private bool MatchesProjection(DrawingElement target)
        => target.RenderTransformSource is Rotate3DTransform projection && ReferenceEquals(projection, _projection) && _angle is { } angle &&
           (double)projection.GetValueWithoutAnimation(angle)! == _baseAngle &&
           projection.GetValue(AnimatesX ? Rotate3DTransform.AngleYProperty : Rotate3DTransform.AngleXProperty) == _fixedAngle &&
           projection.Depth == _depth && projection.AngleZ == 0 && projection.CenterX == 0 && projection.CenterY == 0 && projection.CenterZ == 0 &&
           DrawingComposition.GetRasterization(target) == Rasterization &&
           ((DrawingTransform)target.GetValueWithoutAnimation(DrawingElement.RenderTransformProperty)!).Equals(BaselineTransform) &&
           target.RenderTransformOrigin.Equals(_relativeOrigin) && target.LayoutRect.Width == _size.Width && target.LayoutRect.Height == _size.Height &&
           ((IDrawingPresentationState)target).PresentationTransform.IsIdentity;

    /// <summary>Union of the projected layer over the whole angle range (keyframes, baseline / cancel and held values),
    /// sampled at most 1° apart and widened by the largest corner step between samples. Fails behind the viewer or
    /// beyond the 2x magnification envelope.</summary>
    private bool TryGetProjectionMovement(Rect capture, RenderSurfaceInfo info, out Rect movement)
    {
        movement = default; _projectionFailure = null;
        // During qualification LocalBounds is not assigned yet: derive the layer origin from the capture.
        var center = new Point(_origin.X - (capture.X - _layoutOrigin.X), _origin.Y - (capture.Y - _layoutOrigin.Y));
        var low = Math.Min(Math.Min(_fromAngle, _toAngle), _baseAngle); var high = Math.Max(Math.Max(_fromAngle, _toAngle), _baseAngle);
        var steps = Math.Max(1, (int)Math.Ceiling(high - low));
        if (steps > 4096) { _projectionFailure = "ProjectionNotFixed: the angle sweep exceeds the sampling budget."; return false; }
        var corners = new[] { new Point(0, 0), new Point(capture.Width, 0), new Point(0, capture.Height), new Point(capture.Width, capture.Height) };
        var previous = new Point[4]; double step = 0;
        var left = capture.Left; var top = capture.Top; var right = capture.Right; var bottom = capture.Bottom;
        var minimumW = double.PositiveInfinity;
        for (var i = 0; i <= steps; i++)
        {
            var angle = i == steps ? high : low + (high - low) * i / steps;
            var homography = IndependentCompositionProjection.Compute(AnimatesX ? angle : _fixedAngle, AnimatesX ? _fixedAngle : angle, _depth, center);
            for (var c = 0; c < 4; c++)
            {
                var w = homography.W(corners[c]);
                minimumW = Math.Min(minimumW, double.IsNaN(w) ? double.NegativeInfinity : w);
                if (!(w >= ProjectionMinimumW) || !homography.TryTransformPoint(corners[c], out var mapped)) continue;
                var point = new Point(capture.X + BaselineTransform.OffsetX + mapped.X, capture.Y + BaselineTransform.OffsetY + mapped.Y);
                if (i > 0) step = Math.Max(step, Math.Max(Math.Abs(point.X - previous[c].X), Math.Abs(point.Y - previous[c].Y)));
                previous[c] = point;
                left = Math.Min(left, point.X); top = Math.Min(top, point.Y); right = Math.Max(right, point.X); bottom = Math.Max(bottom, point.Y);
            }
        }
        // Report the stronger failure: any sample behind the viewer, else any beyond the magnification envelope.
        if (!(minimumW >= ProjectionMinimumW))
        {
            _projectionFailure = !(minimumW > 0) ? "ProjectionBehindViewer: part of the layer passes behind the viewer during the flip."
                : "ProjectionMagnification: perspective magnifies the snapshot beyond 2x; keep the flip shared.";
            return false;
        }
        var result = new Rect(left - step, top - step, right - left + 2 * step, bottom - top + 2 * step);
        if (!Valid(result)) return false;
        result = DrawingSubtreeSnapshot.AlignPixels(result, info);
        if (!Valid(result)) return false;
        movement = result; return true;
    }

    private static IndependentDoubleAnimation Curve(DrawingStyleAnimation declaration, CompositionProperty<double> property, double from, double to)
    {
        var timing = declaration.TransformTimeline?.Timing ?? declaration.IndependentTimeline!.Timing;
        var iterations = timing.RepeatCount; var reverse = timing.AutoReverse;
        if (timing.IterationsPerLeg && reverse)
        { if (iterations == 1) reverse = false; else iterations /= 2; }
        var easing = timing.Easing switch { DrawingEasing.EaseIn => CompositionEasing.EaseIn,
            DrawingEasing.EaseOut => CompositionEasing.EaseOut, DrawingEasing.EaseInOut => CompositionEasing.EaseInOut, _ => CompositionEasing.Linear };
        if (timing.ReverseDirection)
        { (from, to) = (to, from); easing = easing switch { CompositionEasing.EaseIn => CompositionEasing.EaseOut, CompositionEasing.EaseOut => CompositionEasing.EaseIn, _ => easing }; }
        return new(property, from, to, timing.Duration, easing, timing.Delay, iterations, reverse,
            (declaration.FillMode & DrawingAnimationFillMode.Forward) != 0);
    }
    private static bool Translation(DrawingTransform value) => value.M11 == 1 && value.M22 == 1 && value.M12 == 0 && value.M21 == 0;
    private static bool AxisAligned(DrawingTransform value) => value.M11 > 0 && value.M22 > 0 && value.M12 == 0 && value.M21 == 0;
    private static bool Valid(Rect value) => Finite(value.X) && Finite(value.Y) && Finite(value.Right) && Finite(value.Bottom) && Finite(value.Width) && Finite(value.Height);
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
