using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>How an expander's content enters when it expands (standard Expander.ContentTransition).</summary>
public enum ExpanderTransitionEffect { None, Fade, Slide }

// Content transition for Expander (standard ContentTransition, expressed like the Carousel / TabControl effects): when
// the expander opens, PART_ContentPresenter fades in, and with Slide also moves in from the side it expands toward.
// None (default) shows the content instantly, as before. Motion preferences (reduced motion) are honored.
public partial class DrawingExpander
{
    public static readonly BindableProperty<DrawingExpander, ExpanderTransitionEffect> TransitionEffectProperty =
        BindableProperty<DrawingExpander, ExpanderTransitionEffect>.Create(nameof(TransitionEffect), ExpanderTransitionEffect.None,
            validateValue: static (_, v) => v is ExpanderTransitionEffect.None or ExpanderTransitionEffect.Fade or ExpanderTransitionEffect.Slide);
    public static readonly BindableProperty<DrawingExpander, TimeSpan> TransitionDurationProperty =
        BindableProperty<DrawingExpander, TimeSpan>.Create(nameof(TransitionDuration), TimeSpan.FromMilliseconds(200), validateValue: static (_, v) => v >= TimeSpan.Zero);
    /// <summary>How the content enters when the expander opens (default None: instant).</summary>
    public ExpanderTransitionEffect TransitionEffect { get => GetValue(TransitionEffectProperty); set => SetValue(TransitionEffectProperty, value); }
    /// <summary>Duration of the content transition (default 200 ms; zero shows the content instantly).</summary>
    public TimeSpan TransitionDuration { get => GetValue(TransitionDurationProperty); set => SetValue(TransitionDurationProperty, value); }

    private DrawingAnimationHandle? _expansionFade;
    private DrawingValueAnimationHandle? _expansionSlide;

    private void AnimateExpansion()
    {
        StopExpansionTransition();
        if (TransitionEffect == ExpanderTransitionEffect.None || TransitionDuration == TimeSpan.Zero || !IsMotionEnabled || !IsVisible ||
            VisualRoot is not DrawingScene scene || TemplateNameScope?.Find<DrawingElement>("PART_ContentPresenter") is not { IsDisposed: false } content) return;
        if (content.GetValueSource(OpacityProperty) is not (ValueSource.Local or ValueSource.Binding))
            _expansionFade = scene.Animations.Start(content, OpacityProperty, new DrawingDoubleTimeline(0, content.Opacity, TransitionDuration));
        if (TransitionEffect == ExpanderTransitionEffect.Slide && content.GetValueSource(RenderTransformProperty) is not (ValueSource.Local or ValueSource.Binding))
        {
            // Enter from the header side: content below the header slides down into place, and so on.
            const double distance = 16;
            var (dx, dy) = ExpandDirection switch
            {
                ExpandDirection.Up => (0d, distance), ExpandDirection.Left => (distance, 0d), ExpandDirection.Right => (-distance, 0d), _ => (0d, -distance),
            };
            var from = DrawingTransform.Translation(dx, dy).Concat(content.RenderTransform);
            _expansionSlide = scene.Animations.StartTransform(content, RenderTransformProperty,
                new DrawingTransformTimeline(from, content.RenderTransform, TransitionDuration, easingFunction: new CubicBezierEasing(.645, .045, .355, 1)));
        }
    }

    private void StopExpansionTransition()
    {
        var fade = _expansionFade; _expansionFade = null; fade?.Dispose();
        var slide = _expansionSlide; _expansionSlide = null; slide?.Dispose();
    }
}
