using MicroSugar.Mxui.Animations;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Static, allocation-free selection of incoming WinUI-inspired navigation motion.
/// Source: microsoft-ui-xaml/dxaml/phone/lib/ThemeTransitions.cpp. Only the incoming phase is
/// used: no outgoing page, 150ms exit wait or screenshot is retained. The caller controls the
/// total duration; fade timings are normalized to it. Distances are DIP, never device pixels.</summary>
internal readonly record struct DrawingPageTransitionMotion(double OffsetX, double OffsetY, double Scale,
    IAnimationEasing MotionEasing, double FadeEnd)
{
    private static readonly IAnimationEasing Incoming = new CubicBezierEasing(.1, .9, .2, 1);
    private static readonly IAnimationEasing DrillBack = new CubicBezierEasing(.12, 0, 0, 1);
    internal static readonly IAnimationEasing FadeEasing = new CubicBezierEasing(.17, .17, 0, 1);

    internal static DrawingPageTransitionMotion Create(DrawingPageTransition transition,
        DrawingSlideNavigationTransitionEffect effect, bool reversed) => transition switch
    {
        DrawingPageTransition.Entrance when !reversed => new(0, 140, 1, Incoming, 1d / 3),
        DrawingPageTransition.Slide when effect == DrawingSlideNavigationTransitionEffect.FromBottom && !reversed =>
            new(0, 200, 1, Incoming, 1d / 3),
        DrawingPageTransition.Slide when effect != DrawingSlideNavigationTransitionEffect.FromBottom =>
            new((effect == DrawingSlideNavigationTransitionEffect.FromLeft ? -1 : 1) * (reversed ? -150 : 200), 0, 1, Incoming, 1d / 3),
        DrawingPageTransition.Drill => new(0, 0, reversed ? 1.06 : .94, reversed ? DrillBack : Incoming, reversed ? .9 : .4),
        _ => new(0, 0, 1, Incoming, 1)
    };
}
