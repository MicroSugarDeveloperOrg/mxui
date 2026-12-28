using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
public static class CarouselAssist
{
    public static readonly BindableProperty<DrawingCarousel, CarouselEffect> EffectProperty = DrawingCarousel.TransitionEffectProperty;
    public static CarouselEffect GetEffect(DrawingCarousel owner) => owner.GetValue(EffectProperty);
    public static void SetEffect(DrawingCarousel owner, CarouselEffect value) => owner.SetValue(EffectProperty, value);
    public static readonly BindableProperty<DrawingCarousel, TimeSpan> DurationProperty = DrawingCarousel.TransitionDurationProperty;
    public static TimeSpan GetDuration(DrawingCarousel owner) => owner.GetValue(DurationProperty);
    public static void SetDuration(DrawingCarousel owner, TimeSpan value) => owner.SetValue(DurationProperty, value);
    public static readonly BindableProperty<DrawingElement, bool> ShowProgressProperty = BindableProperty<DrawingElement, bool>.CreateAttached("CarouselShowProgress", false);
    public static bool GetShowProgress(DrawingElement owner) => owner.GetValue(ShowProgressProperty);
    public static void SetShowProgress(DrawingElement owner, bool value) => owner.SetValue(ShowProgressProperty, value);
}
