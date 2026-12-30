using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

internal static class TransitionMath
{
    internal static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
    internal static double Mix(double a, double b, double p) => p <= 0 ? a : p >= 1 ? b : a * (1 - p) + b * p;
    internal static Color Mix(Color a, Color b, double p)
    {
        if (p <= 0) return a;
        if (p >= 1) return b;
        if (a.A == 255 && b.A == 255)
        {
            byte OpaqueChannel(byte x, byte y) => (byte)Math.Round(Mix((double)x, y, p), MidpointRounding.AwayFromZero);
            return Color.FromArgb(255, OpaqueChannel(a.R, b.R), OpaqueChannel(a.G, b.G), OpaqueChannel(a.B, b.B));
        }
        var a1 = a.A / 255.0;
        var a2 = b.A / 255.0;
        var alpha = a1 + (a2 - a1) * p;
        if (alpha <= 0) return Color.FromArgb(0, b.R, b.G, b.B);
        byte ClampByte(double v) => (byte)(v <= 0 ? 0 : v >= 255 ? 255 : Math.Round(v, MidpointRounding.AwayFromZero));
        byte PremulChannel(byte x, byte y) => ClampByte((x * a1 * (1 - p) + y * a2 * p) / alpha);
        return Color.FromArgb(
            ClampByte(alpha * 255.0),
            PremulChannel(a.R, b.R),
            PremulChannel(a.G, b.G),
            PremulChannel(a.B, b.B));
    }
}
public class DoubleTransition : Transition<double>
{
    protected override bool CanInterpolate(double a, double b) => TransitionMath.Finite(a) && TransitionMath.Finite(b);
    protected override double Interpolate(double p, double a, double b) => TransitionMath.Mix(a, b, p);
}
/// <summary>Physical scalar transition. Duration is the bounded settling deadline; target
/// changes preserve velocity. Shared scheduling, with the existing strict-mode rejection.</summary>
public class SpringTransition : Transition<double>
{
    private double _frequency = 3, _damping = .75, _positionTolerance = .01, _velocityTolerance = .01;
    public SpringTransition() => Duration = TimeSpan.FromSeconds(10);
    public double Frequency { get => _frequency; set { Check(value, .001, 1000); if (_frequency != value) { _frequency = value; NotifyChanged(); } } }
    public double DampingRatio { get => _damping; set { Check(value, 0, 1000); if (_damping != value) { _damping = value; NotifyChanged(); } } }
    public double PositionTolerance { get => _positionTolerance; set { Check(value, 1e-12, 1e6); if (_positionTolerance != value) { _positionTolerance = value; NotifyChanged(); } } }
    public double VelocityTolerance { get => _velocityTolerance; set { Check(value, 1e-12, 1e6); if (_velocityTolerance != value) { _velocityTolerance = value; NotifyChanged(); } } }
    private static void Check(double value, double min, double max)
    { if (!TransitionMath.Finite(value) || value < min || value > max) throw new ArgumentOutOfRangeException(nameof(value)); }
    internal MicroSugar.Mxui.Animations.SpringParameters Parameters(DrawingElement target) =>
        new(Frequency, DampingRatio, PositionTolerance, VelocityTolerance, ResolveDuration(target));
    protected override bool CanInterpolate(double a, double b) => TransitionMath.Finite(a) && TransitionMath.Finite(b) && Math.Abs(a) <= 1e12 && Math.Abs(b) <= 1e12;
    protected override double Interpolate(double p, double a, double b) => TransitionMath.Mix(a, b, p);
}
public class IntegerTransition : Transition<int>
{
    protected override int Interpolate(double p, int a, int b) => (int)Math.Round(TransitionMath.Mix(a, b, p), MidpointRounding.AwayFromZero);
}
public class ThicknessTransition : Transition<Thickness>
{
    protected override bool CanInterpolate(Thickness a, Thickness b) =>
        new[] { a.Left, a.Top, a.Right, a.Bottom, b.Left, b.Top, b.Right, b.Bottom }.All(TransitionMath.Finite);
    protected override Thickness Interpolate(double p, Thickness a, Thickness b) => new(
        TransitionMath.Mix(a.Left, b.Left, p), TransitionMath.Mix(a.Top, b.Top, p),
        TransitionMath.Mix(a.Right, b.Right, p), TransitionMath.Mix(a.Bottom, b.Bottom, p));
}
public class CornerRadiusTransition : Transition<CornerRadius>
{
    protected override bool CanInterpolate(CornerRadius a, CornerRadius b) =>
        new[] { a.TopLeft, a.TopRight, a.BottomRight, a.BottomLeft, b.TopLeft, b.TopRight, b.BottomRight, b.BottomLeft, a.TopLeftY, a.TopRightY, a.BottomRightY, a.BottomLeftY, b.TopLeftY, b.TopRightY, b.BottomRightY, b.BottomLeftY }.All(TransitionMath.Finite);
    protected override CornerRadius Interpolate(double p, CornerRadius a, CornerRadius b) => DrawingInterpolators.CornerRadius(a, b, p);
}
/// <summary>Solid brushes interpolate with premultiplied alpha in sRGB. Null, gradient and image endpoints snap.</summary>
public class BrushTransition : Transition<Brush>
{
    protected override bool CanInterpolate(Brush a, Brush b) => a is SolidColorBrush && b is SolidColorBrush;
    protected override Brush Interpolate(double p, Brush a, Brush b)
        => new SolidColorBrush(TransitionMath.Mix(((SolidColorBrush)a).Color, ((SolidColorBrush)b).Color, p));
}
/// <summary>Mxui affine extension. Potentially singular paths snap to retain invertible hit-test transforms.</summary>
public class DrawingTransformTransition : Transition<DrawingTransform>
{
    protected override bool CanInterpolate(DrawingTransform a, DrawingTransform b)
    {
        try { _ = new DrawingTransformTimeline(a, b, TimeSpan.FromTicks(1)); return true; }
        catch (ArgumentOutOfRangeException) { return false; }
    }
    protected override DrawingTransform Interpolate(double p, DrawingTransform a, DrawingTransform b) => new(
        TransitionMath.Mix(a.M11, b.M11, p), TransitionMath.Mix(a.M12, b.M12, p),
        TransitionMath.Mix(a.M21, b.M21, p), TransitionMath.Mix(a.M22, b.M22, p),
        TransitionMath.Mix(a.OffsetX, b.OffsetX, p), TransitionMath.Mix(a.OffsetY, b.OffsetY, p));
}
/// <summary>XAML-compatible discrete transition: keeps the old value until the transition completes.</summary>
public class BoolTransition : Transition<bool>
{
    protected override bool CanInterpolate(bool a, bool b) => true;
    protected override bool Interpolate(double p, bool a, bool b) => p >= 1 ? b : a;
}
public class ColorTransition : Transition<Color>
{
    protected override bool CanInterpolate(Color a, Color b) => true;
    protected override Color Interpolate(double p, Color a, Color b) => TransitionMath.Mix(a, b, p);
}
public class PointTransition : Transition<Point>
{
    protected override bool CanInterpolate(Point a, Point b) =>
        TransitionMath.Finite(a.X) && TransitionMath.Finite(a.Y) && TransitionMath.Finite(b.X) && TransitionMath.Finite(b.Y);
    protected override Point Interpolate(double p, Point a, Point b) => new(TransitionMath.Mix(a.X, b.X, p), TransitionMath.Mix(a.Y, b.Y, p));
}
public class SizeTransition : Transition<Size>
{
    protected override bool CanInterpolate(Size a, Size b) =>
        TransitionMath.Finite(a.Width) && TransitionMath.Finite(a.Height) && TransitionMath.Finite(b.Width) && TransitionMath.Finite(b.Height);
    protected override Size Interpolate(double p, Size a, Size b) => new(TransitionMath.Mix(a.Width, b.Width, p), TransitionMath.Mix(a.Height, b.Height, p));
}
/// <summary>Box shadows interpolate per layer (offset, blur, spread, color); a missing layer grows from transparent.
/// Layers must agree on inset and have resolved colors, otherwise the value changes without a transition.</summary>
public class BoxShadowsTransition : Transition<DrawingBoxShadowCollection>
{
    protected override bool CanInterpolate(DrawingBoxShadowCollection a, DrawingBoxShadowCollection b)
    {
        for (var i = 0; i < Math.Min(a.Count, b.Count); i++) if (a[i].IsInset != b[i].IsInset) return false;
        return a.All(shadow => shadow.Color.HasValue) && b.All(shadow => shadow.Color.HasValue);
    }
    protected override DrawingBoxShadowCollection Interpolate(double p, DrawingBoxShadowCollection a, DrawingBoxShadowCollection b) =>
        p <= 0 ? a : p >= 1 ? b : DrawingCssInterpolation.BoxShadow(a, b, p);
}
/// <summary>Standard XAML RelativePointTransition (RenderTransformOrigin): interpolates points of the same unit; mixed units snap.</summary>
public class RelativePointTransition : Transition<RelativePoint>
{
    protected override bool CanInterpolate(RelativePoint a, RelativePoint b) =>
        a.Unit == b.Unit && TransitionMath.Finite(a.X) && TransitionMath.Finite(a.Y) && TransitionMath.Finite(b.X) && TransitionMath.Finite(b.Y);
    protected override RelativePoint Interpolate(double p, RelativePoint a, RelativePoint b) =>
        new(TransitionMath.Mix(a.X, b.X, p), TransitionMath.Mix(a.Y, b.Y, p), a.Unit);
}
/// <summary>
/// Standard XAML EffectTransition for the Effects chain: chains with the same shape (same effect kinds in the same
/// order: blur, drop-shadow, opacity, matching shader programs) interpolate their parameters; an empty chain stands for the "no effect" end
/// of each effect (CSS: zero blur, a zero-offset transparent shadow, full opacity). Other chains (clip, custom effects, different
/// shapes) snap.
/// </summary>
public class EffectsTransition : Transition<IDrawingEffectChain>
{
    protected override bool CanInterpolate(IDrawingEffectChain a, IDrawingEffectChain b) =>
        a is not null && b is not null && Pairs(a, b) is not null;
    protected override IDrawingEffectChain Interpolate(double p, IDrawingEffectChain a, IDrawingEffectChain b)
    {
        var pairs = Pairs(a, b);
        if (pairs is null) return p < 1 ? a : b;
        return new DrawingEffectChain(pairs.Select(pair => Mix(pair.From, pair.To, p)).ToArray());
    }
    private static IReadOnlyList<(DrawingEffect From, DrawingEffect To)>? Pairs(IDrawingEffectChain a, IDrawingEffectChain b)
    {
        static DrawingEffect? Neutral(DrawingEffect effect) => effect switch
        {
            DrawingBlurEffect => new DrawingBlurEffect(0),
            DrawingDropShadowEffect shadow => new DrawingDropShadowEffect(0, 0, 0, Color.FromArgb(0, shadow.Color.R, shadow.Color.G, shadow.Color.B)),
            DrawingOpacityEffect => new DrawingOpacityEffect(1),
            _ => null,
        };
        if (a.Count == 0 && b.Count == 0) return null;
        var from = a.Count == 0 ? b.Select(e => e is DrawingEffect d ? Neutral(d) : null).ToArray() : a.Select(e => e as DrawingEffect).ToArray();
        var to = b.Count == 0 ? a.Select(e => e is DrawingEffect d ? Neutral(d) : null).ToArray() : b.Select(e => e as DrawingEffect).ToArray();
        if (from.Length != to.Length) return null;
        var result = new List<(DrawingEffect, DrawingEffect)>();
        for (var i = 0; i < from.Length; i++)
        {
            if (from[i] is not { } x || to[i] is not { } y || x.GetType() != y.GetType() || x is not (DrawingBlurEffect or DrawingDropShadowEffect or DrawingOpacityEffect or DrawingShaderEffect)) return null;
            if (x is DrawingShaderEffect shader && !ReferenceEquals(shader.Shader, ((DrawingShaderEffect)y).Shader)) return null;
            result.Add((x, y));
        }
        return result;
    }
    private static DrawingEffect Mix(DrawingEffect a, DrawingEffect b, double p) => (a, b) switch
    {
        (DrawingShaderEffect x, DrawingShaderEffect y) => x.Interpolate(y, p),
        (DrawingBlurEffect x, DrawingBlurEffect y) => new DrawingBlurEffect(TransitionMath.Mix(x.Sigma, y.Sigma, p)),
        (DrawingOpacityEffect x, DrawingOpacityEffect y) => new DrawingOpacityEffect(TransitionMath.Mix(x.Opacity, y.Opacity, p)),
        (DrawingDropShadowEffect x, DrawingDropShadowEffect y) => new DrawingDropShadowEffect(TransitionMath.Mix(x.Sigma, y.Sigma, p),
            TransitionMath.Mix(x.OffsetX, y.OffsetX, p), TransitionMath.Mix(x.OffsetY, y.OffsetY, p), TransitionMath.Mix(x.Color, y.Color, p)),
        _ => p < 1 ? a : b,
    };
}
