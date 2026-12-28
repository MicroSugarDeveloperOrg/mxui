using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Rendering.Composition;
using Visual = MicroSugar.Mxui.Rendering.Composition.CompositionVisual;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Page transitions on the shared composition tree. An optional outgoing template layer
/// retains the previous projection until exit completes, with input disabled. Borrowed pages remain application-owned.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_OutgoingPresenter", typeof(IDrawingTransitionLayer), DrawingTemplatePartRequirement.Optional)]
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Content))]
public class DrawingTransitionContentControl : DrawingContentControl, IDrawingTransitionContentControl
{
    public static readonly BindableProperty<DrawingTransitionContentControl, DrawingPageTransition> PageTransitionProperty =
        BindableProperty<DrawingTransitionContentControl, DrawingPageTransition>.Create(nameof(PageTransition), DrawingPageTransition.Entrance,
            validateValue: static (_, value) => value >= DrawingPageTransition.None && value <= DrawingPageTransition.FlipVertical);
    public static readonly BindableProperty<DrawingTransitionContentControl, TimeSpan> TransitionDurationProperty =
        BindableProperty<DrawingTransitionContentControl, TimeSpan>.Create(nameof(TransitionDuration), TimeSpan.FromMilliseconds(320),
            validateValue: static (_, value) => value >= TimeSpan.Zero && value <= TimeSpan.FromMinutes(1));
    public static readonly BindableProperty<DrawingTransitionContentControl, bool> IsTransitionReversedProperty =
        BindableProperty<DrawingTransitionContentControl, bool>.Create(nameof(IsTransitionReversed), false);
    public static readonly BindableProperty<DrawingTransitionContentControl, DrawingSlideNavigationTransitionEffect> SlideEffectProperty =
        BindableProperty<DrawingTransitionContentControl, DrawingSlideNavigationTransitionEffect>.Create(nameof(SlideEffect), DrawingSlideNavigationTransitionEffect.FromRight,
            validateValue: static (_, value) => value >= DrawingSlideNavigationTransitionEffect.FromRight && value <= DrawingSlideNavigationTransitionEffect.FromBottom);
    public DrawingPageTransition PageTransition { get => GetValue(PageTransitionProperty); set => SetValue(PageTransitionProperty, value); }
    public TimeSpan TransitionDuration { get => GetValue(TransitionDurationProperty); set => SetValue(TransitionDurationProperty, value); }
    public bool IsTransitionReversed { get => GetValue(IsTransitionReversedProperty); set => SetValue(IsTransitionReversedProperty, value); }
    public DrawingSlideNavigationTransitionEffect SlideEffect { get => GetValue(SlideEffectProperty); set => SetValue(SlideEffectProperty, value); }
    public bool IsTransitioning => _animations.Count != 0;
    public bool IsTransitionPaused => IsTransitioning && _animations.All(animation => animation.IsPaused);
    /// <summary>Raised after normal completion, explicit completion or a resize settles a running transition.
    /// Replacement, policy changes and teardown cancel silently.
    /// The current Content is authoritative; this is not a navigation/history event.</summary>
    public event EventHandler? TransitionCompleted;
    private readonly List<CompositionAnimationHandle> _animations = new();
    private CompositionVisual? _visual;
    private IDrawingCompositionHost? _scene;
    private Point _center;
    private Point _appliedCenter;
    private bool _ownsCenter;
    private EventHandler? _completed;
    private CompositionAnimationHandle? _completion;
    private Size _lastSize;
    private bool _pending;
    private bool _hasPresentedContent;
    private long _revision;
    private IDrawingTransitionLayer? _outgoingLayer;
    private DrawingRetainedPresentation? _retained;
    private Visual? _outgoingVisual;
    private Point _outgoingCenter, _outgoingAppliedCenter;
    private bool _ownsOutgoingCenter;
    private int _contentChanges;

    public DrawingTransitionContentControl()
    {
        ClipToBounds = true;
        Unloaded += (_, _) => { _hasPresentedContent = false; Finish(false); };
        AncestryChanged += (_, _) => { if (_visual is not null &&
            (ContentPresenter is not { } presenter || DrawingComposition.TryGetElementVisual(presenter) != _visual)) Finish(false); };
    }

    protected override bool CanAcceptContent(object? candidate) => base.CanAcceptContent(candidate) ||
        candidate is IDrawingElement { IsDisposed: false } element && ReferenceEquals(element, _retained?.Element) && ReferenceEquals(element.VisualParent, _outgoingLayer);
    protected override void ChangeContent(object? oldContent, object? newContent)
    {
        _contentChanges++;
        try { base.ChangeContent(oldContent, newContent); }
        catch { Finish(false); throw; }
        finally { _contentChanges--; }
    }
    protected override void OnContentChanging(object? oldContent, object? newContent)
    {
        Finish(false);
        if (_outgoingLayer is { IsDisposed: false } && _hasPresentedContent && oldContent is not null && newContent is not null &&
            IsVisible && IsMotionEnabled && PageTransition != DrawingPageTransition.None && TransitionDuration > TimeSpan.Zero)
        {
            var revision = _revision; var retained = ContentPresenter?.TakePresentation();
            if (!IsDisposed && revision == _revision) _retained = retained; else retained?.Dispose();
        }
        base.OnContentChanging(oldContent, newContent);
    }
    protected override void OnContentChanged(object? oldContent, object? newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        // Initial presentation does not animate. Only subsequent actual replacements do.
        _pending = IsVisible && _hasPresentedContent && oldContent is not null && newContent is not null && !ReferenceEquals(oldContent, newContent) && ReferenceEquals(Content, newContent);
        if (_pending && _retained is { } retained && _outgoingLayer is { IsDisposed: false } layer)
            layer.Present(retained.Element, retained.Bounds, retained.DataContext);
        else if (!_pending) Finish(false);
        if (newContent is null) _hasPresentedContent = false;
        InvalidateArrange();
    }
    protected override void ArrangeOverride(Size size)
    {
        if (_visual is not null && !_lastSize.Equals(size)) Finish(true);
        base.ArrangeOverride(size);
        _lastSize = size;
        _hasPresentedContent = ContentPresenter?.PresentedContent is { IsDisposed: false };
        if (!_pending || IsDisposed) return;
        _pending = false;
        var presenter = ContentPresenter;
        if (!IsVisible || !IsMotionEnabled || Content is null || PageTransition == DrawingPageTransition.None || TransitionDuration == TimeSpan.Zero ||
            presenter?.PresentedContent is not { IsDisposed: false } || presenter.LayoutRect.IsEmpty) { Finish(false); return; }
        var visual = DrawingComposition.TryGetElementVisual(presenter);
        if (visual is null) { Finish(false); return; } // Unhosted content switches immediately.
        _visual = visual; _center = visual.CenterPoint;
        _outgoingVisual = _retained?.Element is { IsDisposed: false } && _outgoingLayer is not null ? DrawingComposition.TryGetElementVisual(_outgoingLayer) : null;
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
            if (node is IDrawingCompositionHost scene) { _scene = scene; scene.CompositionSurfaceChanging += SurfaceChanging; break; }
        var revision = ++_revision;
        using var update = visual.Compositor.BeginUpdate();
        try
        {
            var motion = DrawingPageTransitionMotion.Create(PageTransition, SlideEffect, IsTransitionReversed);
            var pairedSlide = _outgoingVisual is not null && PageTransition == DrawingPageTransition.Slide;
            if (pairedSlide)
            {
                var direction = (SlideEffect == DrawingSlideNavigationTransitionEffect.FromLeft ? -1 : 1) * (IsTransitionReversed ? -1 : 1);
                motion = motion with { OffsetX = SlideEffect == DrawingSlideNavigationTransitionEffect.FromBottom ? 0 : direction * presenter.LayoutRect.Width,
                    OffsetY = SlideEffect == DrawingSlideNavigationTransitionEffect.FromBottom ? direction * presenter.LayoutRect.Height : 0, FadeEnd = 1 };
            }
            void Animate(Visual target, CompositionProperty<double> property, double from, double to, IAnimationEasing easing, double end = 1)
            {
                using var animation = visual.Compositor.CreateDoubleKeyFrameAnimation();
                animation.Duration = TransitionDuration; animation.EasingFunction = easing; animation.HoldFinalValue = true;
                animation.InsertKeyFrame(0, from); animation.InsertKeyFrame(end, to);
                // Keep the opacity track alive until motion settles. Completion of the early
                // fade must not release the transform track or snap the page to its final slot.
                if (end < 1) animation.InsertKeyFrame(1, to);
                var handle = target.StartAnimation(property, animation);
                if (IsDisposed || _revision != revision) { handle.Dispose(); return; }
                _animations.Add(handle);
            }
            // Standard Rotate3DTransition as a flip: the old page folds to its centre line during the first half, the new page
            // unfolds during the second (a scale on the turning axis; composition visuals have no perspective).
            if (PageTransition is DrawingPageTransition.Flip or DrawingPageTransition.FlipVertical)
            {
                var axis = PageTransition == DrawingPageTransition.Flip ? Visual.ScaleXProperty : Visual.ScaleYProperty;
                const double Folded = .001; // edge-on (a zero scale is a singular transform)
                void Fold(Visual target, double from, double to, bool secondHalf)
                {
                    using var animation = visual.Compositor.CreateDoubleKeyFrameAnimation();
                    animation.Duration = TransitionDuration; animation.EasingFunction = DrawingPageTransitionMotion.FadeEasing; animation.HoldFinalValue = true;
                    animation.InsertKeyFrame(0, from); animation.InsertKeyFrame(.5, secondHalf ? from : to); animation.InsertKeyFrame(1, to);
                    var handle = target.StartAnimation(axis, animation);
                    if (IsDisposed || _revision != revision) { handle.Dispose(); return; }
                    _animations.Add(handle);
                }
                var middle = new Point(presenter.LayoutRect.Width / 2, presenter.LayoutRect.Height / 2);
                if (_outgoingVisual is { } folding)
                {
                    _outgoingCenter = folding.CenterPoint; _ownsOutgoingCenter = true; _outgoingAppliedCenter = middle; folding.CenterPoint = middle;
                    var scale = PageTransition == DrawingPageTransition.Flip ? folding.ScaleX : folding.ScaleY;
                    Fold(folding, scale, scale * Folded, secondHalf: false);
                }
                _ownsCenter = true; _appliedCenter = middle; visual.CenterPoint = middle;
                var target = PageTransition == DrawingPageTransition.Flip ? visual.ScaleX : visual.ScaleY;
                Fold(visual, target * Folded, target, secondHalf: true);
                if (IsDisposed || _revision != revision) return;
                _completion = _animations[_animations.Count - 1];
                _completed = (_, _) => { if (_revision == revision && !IsDisposed) Finish(true); };
                _completion.Completed += _completed;
                return;
            }
            if (_outgoingVisual is { } outgoing)
            {
                if (motion.OffsetX != 0) Animate(outgoing, Visual.OffsetXProperty, outgoing.OffsetX, outgoing.OffsetX - motion.OffsetX, motion.MotionEasing);
                if (motion.OffsetY != 0) Animate(outgoing, Visual.OffsetYProperty, outgoing.OffsetY, outgoing.OffsetY - motion.OffsetY, motion.MotionEasing);
                if (motion.Scale != 1)
                {
                    _outgoingCenter = outgoing.CenterPoint; _ownsOutgoingCenter = true;
                    _outgoingAppliedCenter = new Point(presenter.LayoutRect.Width / 2, presenter.LayoutRect.Height / 2); outgoing.CenterPoint = _outgoingAppliedCenter;
                    Animate(outgoing, Visual.ScaleXProperty, outgoing.ScaleX, outgoing.ScaleX * (2 - motion.Scale), motion.MotionEasing);
                    Animate(outgoing, Visual.ScaleYProperty, outgoing.ScaleY, outgoing.ScaleY * (2 - motion.Scale), motion.MotionEasing);
                }
                Animate(outgoing, Visual.OpacityProperty, outgoing.Opacity, pairedSlide ? outgoing.Opacity : 0, DrawingPageTransitionMotion.FadeEasing);
            }
            if (motion.OffsetX != 0) Animate(visual, Visual.OffsetXProperty, visual.OffsetX + motion.OffsetX, visual.OffsetX, motion.MotionEasing);
            if (motion.OffsetY != 0) Animate(visual, Visual.OffsetYProperty, visual.OffsetY + motion.OffsetY, visual.OffsetY, motion.MotionEasing);
            if (motion.Scale != 1)
            {
                _ownsCenter = true;
                _appliedCenter = new Point(presenter.LayoutRect.Width / 2, presenter.LayoutRect.Height / 2);
                visual.CenterPoint = _appliedCenter;
                Animate(visual, Visual.ScaleXProperty, visual.ScaleX * motion.Scale, visual.ScaleX, motion.MotionEasing);
                Animate(visual, Visual.ScaleYProperty, visual.ScaleY * motion.Scale, visual.ScaleY, motion.MotionEasing);
            }
            if (IsDisposed || _revision != revision) return;
            Animate(visual, Visual.OpacityProperty, pairedSlide ? visual.Opacity : 0, visual.Opacity, DrawingPageTransitionMotion.FadeEasing, motion.FadeEnd);
            if (IsDisposed || _revision != revision) return;
            _completion = _animations[_animations.Count - 1];
            _completed = (_, _) => { if (_revision == revision && !IsDisposed) Finish(true); };
            _completion.Completed += _completed;
        }
        catch { Finish(false); throw; }
    }
    public void PauseTransition()
    { foreach (var animation in _animations.ToArray()) if (!animation.IsCanceled && !animation.IsCompleted) animation.Pause(); }
    public void ResumeTransition()
    { foreach (var animation in _animations.ToArray()) if (!animation.IsCanceled && !animation.IsCompleted) animation.Resume(); }
    public void CompleteTransition() => Finish(true);
    /// <summary>Navigation owners can retire an evicted page after its active exit, without treating borrowed pages as owned.</summary>
    protected bool DeferOutgoingDisposal(IDrawingElement page)
    { if (_retained is not { } retained || !ReferenceEquals(page, retained.Element)) return false; retained.RetireOwnedRoot(); return true; }
    private void SurfaceChanging(object? sender, EventArgs e) => Finish(false);
    internal override void PresentationChanging() { if (_contentChanges == 0) Finish(false); }
    private void Finish(bool notify)
    {
        _pending = false; ++_revision;
        var hadAnimation = _animations.Count != 0;
        var completion = _completion; var completed = _completed;
        _completion = null; _completed = null;
        if (completion is not null && completed is not null) completion.Completed -= completed;
        var animations = _animations.ToArray(); _animations.Clear();
        var visual = _visual; _visual = null;
        var outgoingVisual = _outgoingVisual; _outgoingVisual = null;
        var ownsOutgoingCenter = _ownsOutgoingCenter; _ownsOutgoingCenter = false;
        var outgoingCenter = _outgoingCenter; var outgoingAppliedCenter = _outgoingAppliedCenter;
        var outgoingLayer = _outgoingLayer; var outgoingContent = outgoingLayer?.PresentedContent;
        var retained = _retained; _retained = null;
        var ownsCenter = _ownsCenter; _ownsCenter = false; var center = _center; var appliedCenter = _appliedCenter;
        var scene = _scene; _scene = null;
        if (scene is not null) scene.CompositionSurfaceChanging -= SurfaceChanging;
        var cleanup = new DrawingNotificationBatch();
        // Expired tracks hold their endpoints until this teardown. Publish the
        // removal and restored baselines together, even to compositor observers.
        IDisposable? sceneUpdate = null, compositionUpdate = null;
        if (hadAnimation || outgoingContent is not null)
            cleanup.Run(() => sceneUpdate = DrawingUpdates.Begin(this));
        if (visual?.Compositor is { IsDisposed: false } compositor)
            cleanup.Run(() => compositionUpdate = compositor.BeginUpdate());
        foreach (var animation in animations) cleanup.Dispose(animation);
        if (ownsCenter && visual is { IsDisposed: false } && visual.CenterPoint.Equals(appliedCenter)) cleanup.Run(() => visual.CenterPoint = center);
        if (ownsOutgoingCenter && outgoingVisual is { IsDisposed: false } && outgoingVisual.CenterPoint.Equals(outgoingAppliedCenter)) cleanup.Run(() => outgoingVisual.CenterPoint = outgoingCenter);
        cleanup.Dispose(retained);
        if (outgoingLayer is { IsDisposed: false } && ReferenceEquals(outgoingLayer.PresentedContent, outgoingContent)) cleanup.Run(outgoingLayer.Clear);
        cleanup.Dispose(compositionUpdate);
        cleanup.Dispose(sceneUpdate);
        if (notify && hadAnimation && !IsDisposed) cleanup.Run(() => TransitionCompleted?.Invoke(this, EventArgs.Empty));
        cleanup.ThrowIfAny();
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    { base.OnApplyTemplate(e); _outgoingLayer = e.NameScope.Find<IDrawingTransitionLayer>("PART_OutgoingPresenter"); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { Finish(false); _outgoingLayer = null; base.OnTemplateRemoving(e); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == PageTransitionProperty || property == TransitionDurationProperty || property == IsTransitionReversedProperty || property == SlideEffectProperty ||
            property == ContentTemplateProperty || property == IsVisibleProperty && newValue is false ||
            (property == IsReducedMotionPreferredProperty || property == AreAnimationsEnabledProperty) && !IsMotionEnabled) Finish(false);
    }
    protected override void OnDispose()
    { Finish(false); TransitionCompleted = null; base.OnDispose(); }
}
