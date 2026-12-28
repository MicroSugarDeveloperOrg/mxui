using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>How a tab control's content enters when the selected tab changes (standard TabControl.PageTransition).</summary>
public enum TabTransitionEffect { None, Fade, Slide }

[DrawingTemplatePart("PART_SelectedContentHost", typeof(DrawingContentPresenter), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingTabControl { }

// Page transition for TabControl. The template shows one content presenter (PART_SelectedContentHost), so the new
// content animates in: Fade raises its opacity, Slide also moves it in from the side of the newly selected tab (in
// the strip direction). None (default) switches instantly, as before. Motion preferences (reduced motion) are honored.
public partial class DrawingTabControl
{
    public static readonly BindableProperty<DrawingTabControl, TabTransitionEffect> TransitionEffectProperty =
        BindableProperty<DrawingTabControl, TabTransitionEffect>.Create(nameof(TransitionEffect), TabTransitionEffect.None,
            validateValue: static (_, v) => v is TabTransitionEffect.None or TabTransitionEffect.Fade or TabTransitionEffect.Slide);
    public static readonly BindableProperty<DrawingTabControl, TimeSpan> TransitionDurationProperty =
        BindableProperty<DrawingTabControl, TimeSpan>.Create(nameof(TransitionDuration), TimeSpan.FromMilliseconds(250), validateValue: static (_, v) => v >= TimeSpan.Zero);
    /// <summary>How the content of a newly selected tab enters (default None: instant).</summary>
    public TabTransitionEffect TransitionEffect { get => GetValue(TransitionEffectProperty); set => SetValue(TransitionEffectProperty, value); }
    /// <summary>Duration of the content transition (default 250 ms; zero switches instantly).</summary>
    public TimeSpan TransitionDuration { get => GetValue(TransitionDurationProperty); set => SetValue(TransitionDurationProperty, value); }

    private int _transitionIndex = -1;
    private DrawingAnimationHandle? _contentFade;
    private DrawingValueAnimationHandle? _contentSlide;

    private void AnimateSelectedContent()
    {
        var previous = _transitionIndex; _transitionIndex = SelectedIndex;
        StopContentTransition();
        if (TransitionEffect == TabTransitionEffect.None || TransitionDuration == TimeSpan.Zero || previous < 0 || previous == SelectedIndex ||
            !IsMotionEnabled || !IsVisible || VisualRoot is not DrawingScene scene ||
            TemplateNameScope?.Find<DrawingElement>("PART_SelectedContentHost") is not { IsDisposed: false } host) return;
        if (host.GetValueSource(OpacityProperty) is not (ValueSource.Local or ValueSource.Binding))
            _contentFade = scene.Animations.Start(host, OpacityProperty, new DrawingDoubleTimeline(0, host.Opacity, TransitionDuration));
        if (TransitionEffect == TabTransitionEffect.Slide && host.GetValueSource(RenderTransformProperty) is not (ValueSource.Local or ValueSource.Binding))
        {
            var direction = SelectedIndex > previous ? 1 : -1;
            var horizontal = TabStripPlacement is Dock.Top or Dock.Bottom;
            var rtl = horizontal && DrawingFlowLayout.IsRightToLeft(this);
            var distance = Math.Min(48, (horizontal ? host.LayoutRect.Width : host.LayoutRect.Height) / 4) * direction * (rtl ? -1 : 1);
            var from = DrawingTransform.Translation(horizontal ? distance : 0, horizontal ? 0 : distance).Concat(host.RenderTransform);
            _contentSlide = scene.Animations.StartTransform(host, RenderTransformProperty,
                new DrawingTransformTimeline(from, host.RenderTransform, TransitionDuration, easingFunction: new CubicBezierEasing(.645, .045, .355, 1)));
        }
    }

    private void StopContentTransition()
    {
        var fade = _contentFade; _contentFade = null; fade?.Dispose();
        var slide = _contentSlide; _contentSlide = null; slide?.Dispose();
    }
}
