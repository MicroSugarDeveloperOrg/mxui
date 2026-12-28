using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls;

/// <summary>How a carousel moves between slides.</summary>
public enum CarouselEffect { Scroll, Fade }
/// <summary>
/// Slide-switching motion around a carousel presenter (PART_Presenter as its Child): Scroll translates the track by the
/// selection delta, Fade cross-fades the outgoing and incoming slides. Any theme can host it; the carousel supplies
/// Effect and Duration (TransitionEffect / TransitionDuration). Honors motion preferences.
/// </summary>
public sealed class DrawingCarouselViewport : DrawingBorder
{
    public static readonly BindableProperty<DrawingCarouselViewport, CarouselEffect> EffectProperty = BindableProperty<DrawingCarouselViewport, CarouselEffect>.Create(nameof(Effect), CarouselEffect.Scroll, propertyChanged: static (v, _, _) => v.Stop());
    public static readonly BindableProperty<DrawingCarouselViewport, TimeSpan> DurationProperty = BindableProperty<DrawingCarouselViewport, TimeSpan>.Create(nameof(Duration), TimeSpan.FromMilliseconds(500), validateValue: static (_, v) => v >= TimeSpan.Zero && v <= TimeSpan.FromMinutes(1));
    public CarouselEffect Effect { get => GetValue(EffectProperty); set => SetValue(EffectProperty, value); }
    public TimeSpan Duration { get => GetValue(DurationProperty); set => SetValue(DurationProperty, value); }
    private IDrawingCarouselPresenter? _presenter;
    private DrawingValueAnimationHandle? _translation;
    private DrawingAnimationHandle? _fade;
    private DrawingValueAnimationHandle? _outgoingTransform;
    private DrawingAnimationHandle? _outgoingFade;
    private IDrawingElement? _previous;
    private Size _lastSize;
    private bool _unloaded;
    public bool IsAnimating => _translation is { IsDisposed: false, IsCompleted: false } || _fade is { IsDisposed: false, IsCompleted: false };
    public DrawingCarouselViewport()
    { Loaded += (_, _) => { _unloaded = false; Connect(); }; Unloaded += (_, _) => { _unloaded = true; Disconnect(); }; }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    protected override Size MeasureOverride(Size constraint) { Connect(); return base.MeasureOverride(constraint); }
    protected override void ArrangeOverride(Size size)
    { if (!_lastSize.Equals(size)) { Stop(); _previous = null; } _lastSize = size; base.ArrangeOverride(size); }
    private void Connect()
    {
        var presenter = !_unloaded && VisualRoot is not null ? Child as IDrawingCarouselPresenter : null;
        if (ReferenceEquals(presenter, _presenter)) return;
        Disconnect(); _presenter = presenter;
        if (presenter is not null) { _previous = presenter.CurrentSlide; presenter.PresentationChanged += Changed; }
    }
    private void Changed(object? sender, EventArgs e)
    {
        var previous = _previous; var interrupted = (_presenter as DrawingElement)?.RenderTransform;
        _previous = _presenter?.CurrentSlide; Stop();
        if (previous is null || _previous is null || ReferenceEquals(previous, _previous) || _presenter is not DrawingElement track || !IsMotionEnabled || !IsVisible || Duration == TimeSpan.Zero || VisualRoot is not DrawingScene scene) return;
        if (Effect == CarouselEffect.Scroll && _presenter.SelectionDelta != 0 && track.GetValueSource(RenderTransformProperty) is not (ValueSource.Local or ValueSource.Binding))
        {
            var owner = DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as IDrawingCarousel;
            var delta = _presenter.SelectionDelta;
            var horizontal = owner?.Orientation != Orientation.Vertical;
            var fraction = (owner as DrawingCarousel)?.ViewportFraction ?? 1;
            var rtl = horizontal && DrawingFlowLayout.IsRightToLeft(track);
            var from = DrawingTransform.Translation(horizontal ? delta * track.LayoutRect.Width * fraction * (rtl ? -1 : 1) : 0, horizontal ? 0 : delta * track.LayoutRect.Height * fraction).Concat(interrupted ?? track.RenderTransform);
            _translation = scene.Animations.StartTransform(track, RenderTransformProperty, new DrawingTransformTimeline(from, track.RenderTransform, Duration, easingFunction: new CubicBezierEasing(.645, .045, .355, 1)));
            _translation.Completed += Completed;
        }
        else if (_previous is DrawingElement slide && slide.GetValueSource(OpacityProperty) is not (ValueSource.Local or ValueSource.Binding))
        {
            if (previous is DrawingElement outgoing && !outgoing.IsDisposed && ReferenceEquals(outgoing.VisualParent, track) && outgoing.GetValueSource(RenderTransformProperty) is not (ValueSource.Local or ValueSource.Binding) && outgoing.GetValueSource(OpacityProperty) is not (ValueSource.Local or ValueSource.Binding))
            {
                var position = DrawingTransform.Translation(-outgoing.LayoutRect.X, -outgoing.LayoutRect.Y).Concat(outgoing.RenderTransform);
                _outgoingTransform = scene.Animations.StartTransform(outgoing, RenderTransformProperty, new DrawingTransformTimeline(position, position, Duration));
                _outgoingFade = scene.Animations.Start(outgoing, OpacityProperty, new DrawingDoubleTimeline(outgoing.Opacity, 0, Duration));
            }
            _fade = scene.Animations.Start(slide, OpacityProperty, new DrawingDoubleTimeline(0, slide.Opacity, Duration));
            _fade.Completed += Completed;
        }
    }
    private void Completed(object? sender, EventArgs e) => Stop();
    private void Stop()
    {
        var translation = _translation; _translation = null; if (translation is not null) { translation.Completed -= Completed; translation.Dispose(); }
        var fade = _fade; _fade = null; if (fade is not null) { fade.Completed -= Completed; fade.Dispose(); }
        var outgoingTransform = _outgoingTransform; _outgoingTransform = null; outgoingTransform?.Dispose();
        var outgoingFade = _outgoingFade; _outgoingFade = null; outgoingFade?.Dispose();
    }
    private void Disconnect() { if (_presenter is not null) _presenter.PresentationChanged -= Changed; _presenter = null; _previous = null; Stop(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if ((property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty) && !IsMotionEnabled || property == IsVisibleProperty && !IsVisible) Stop(); }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
