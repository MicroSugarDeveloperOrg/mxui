using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>How the carousel switches slides; a template passes these to a DrawingCarouselViewport.</summary>
public partial class DrawingCarousel
{
    public static readonly BindableProperty<DrawingCarousel, CarouselEffect> TransitionEffectProperty =
        BindableProperty<DrawingCarousel, CarouselEffect>.Create(nameof(TransitionEffect), CarouselEffect.Scroll);
    public static readonly BindableProperty<DrawingCarousel, TimeSpan> TransitionDurationProperty =
        BindableProperty<DrawingCarousel, TimeSpan>.Create(nameof(TransitionDuration), TimeSpan.FromMilliseconds(500), validateValue: static (_, v) => v >= TimeSpan.Zero);
    /// <summary>Scroll (default) or Fade.</summary>
    public CarouselEffect TransitionEffect { get => GetValue(TransitionEffectProperty); set => SetValue(TransitionEffectProperty, value); }
    /// <summary>Slide switch duration (default 500 ms; zero switches immediately).</summary>
    public TimeSpan TransitionDuration { get => GetValue(TransitionDurationProperty); set => SetValue(TransitionDurationProperty, value); }
}
