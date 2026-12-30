using System.Collections;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable, outer-to-inner visual effects applied to an element and its subtree.</summary>
public sealed class DrawingEffectChain : IReadOnlyList<DrawingEffect>, IDrawingEffectChain
{
    private readonly DrawingEffect[] _effects;
    public static DrawingEffectChain Empty { get; } = new();
    public DrawingEffectChain(params DrawingEffect[] effects)
    {
        if (effects is null) throw new ArgumentNullException(nameof(effects));
        _effects = (DrawingEffect[])effects.Clone();
        foreach (var effect in _effects)
            if (effect is null) throw new ArgumentException("Effects cannot contain null.", nameof(effects));
    }
    public int Count => _effects.Length;
    public DrawingEffect this[int index] => _effects[index];
    IDrawingEffect IReadOnlyList<IDrawingEffect>.this[int index] => _effects[index];
    public IEnumerator<DrawingEffect> GetEnumerator() => ((IEnumerable<DrawingEffect>)_effects).GetEnumerator();
    IEnumerator<IDrawingEffect> IEnumerable<IDrawingEffect>.GetEnumerator()
        => ((IEnumerable<IDrawingEffect>)_effects).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _effects.GetEnumerator();

    /// <summary>Snapshot effects implemented outside the built-in DrawingEffect hierarchy.</summary>
    public static IDrawingEffectChain From(IEnumerable<IDrawingEffect> effects)
    {
        if (effects is null) throw new ArgumentNullException(nameof(effects));
        var snapshot = effects.ToArray();
        if (snapshot.Any(static effect => effect is null))
            throw new ArgumentException("Effects cannot contain null.", nameof(effects));
        return snapshot.Length == 0 ? Empty : new DrawingEffectSnapshot(snapshot);
    }

    internal static IDrawingEffectChain Freeze(IDrawingEffectChain effects)
        => effects is DrawingEffectChain or DrawingEffectSnapshot ? effects : From(effects);
}

internal sealed class DrawingEffectSnapshot : IDrawingEffectChain
{
    private readonly IDrawingEffect[] _effects;
    internal DrawingEffectSnapshot(IDrawingEffect[] effects) => _effects = effects;
    public int Count => _effects.Length;
    public IDrawingEffect this[int index] => _effects[index];
    public IEnumerator<IDrawingEffect> GetEnumerator() => ((IEnumerable<IDrawingEffect>)_effects).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _effects.GetEnumerator();
}

/// <summary>Base type for supported, platform-independent visual effects.</summary>
public abstract class DrawingEffect : IDrawingEffect
{
    private protected DrawingEffect() { }
    internal virtual Type? HandlerFamily => null;
}

/// <summary>Isolates the subtree and applies one group-opacity factor.</summary>
public sealed class DrawingOpacityEffect : DrawingEffect
{
    public double Opacity { get; }
    public DrawingOpacityEffect(double opacity)
    {
        DrawingOpacity.Validate(opacity);
        Opacity = opacity;
    }
}

/// <summary>Hard rectangular visual mask in the element's local coordinates.</summary>
public sealed class DrawingClipEffect : DrawingEffect
{
    public Rect Bounds { get; }
    public DrawingClipEffect(Rect bounds)
    {
        if (double.IsNaN(bounds.X) || double.IsInfinity(bounds.X) ||
            double.IsNaN(bounds.Y) || double.IsInfinity(bounds.Y) ||
            double.IsNaN(bounds.Width) || double.IsInfinity(bounds.Width) ||
            double.IsNaN(bounds.Height) || double.IsInfinity(bounds.Height) ||
            bounds.Width < 0 || bounds.Height < 0 ||
            double.IsNaN(bounds.Right) || double.IsInfinity(bounds.Right) ||
            double.IsNaN(bounds.Bottom) || double.IsInfinity(bounds.Bottom))
            throw new ArgumentOutOfRangeException(nameof(bounds));
        Bounds = bounds;
    }
}

/// <summary>Gaussian blur of the element and its subtree. Sigma is measured in logical pixels.</summary>
public sealed class DrawingBlurEffect : DrawingEffect
{
    public double Sigma { get; }
    public DrawingBlurEffect(double sigma)
    {
        ValidateSigma(sigma);
        Sigma = sigma;
    }
    internal static void ValidateSigma(double sigma)
    {
        if (double.IsNaN(sigma) || double.IsInfinity(sigma) || sigma < 0 || sigma > 64)
            throw new ArgumentOutOfRangeException(nameof(sigma));
    }
}

/// <summary>Source-over shadow of the element and its subtree; offsets and sigma are logical pixels.</summary>
public sealed class DrawingDropShadowEffect : DrawingEffect
{
    public double Sigma { get; }
    public double OffsetX { get; }
    public double OffsetY { get; }
    public Color Color { get; }
    public DrawingDropShadowEffect(double sigma, double offsetX, double offsetY, Color color)
    {
        DrawingBlurEffect.ValidateSigma(sigma);
        if (double.IsNaN(offsetX) || double.IsInfinity(offsetX) ||
            double.IsNaN(offsetY) || double.IsInfinity(offsetY))
            throw new ArgumentOutOfRangeException(nameof(offsetX));
        Sigma = sigma; OffsetX = offsetX; OffsetY = offsetY; Color = color;
    }
}

/// <summary>Applies a color matrix to the element and its subtree, as SVG <c>feColorMatrix</c> and the CSS
/// filter functions. The operation is per pixel and independent of the element's transform.</summary>
public sealed class DrawingColorMatrixEffect : DrawingEffect
{
    public DrawingColorMatrix Matrix { get; }
    public DrawingColorInterpolation Interpolation { get; }
    public DrawingColorMatrixEffect(DrawingColorMatrix matrix,
        DrawingColorInterpolation interpolation = DrawingColorInterpolation.Srgb)
    {
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        Matrix = matrix; Interpolation = interpolation;
    }
}

/// <summary>Applies per-channel transfer functions to the element and its subtree, as SVG
/// <c>feComponentTransfer</c>. The operation is per pixel and independent of the element's transform.</summary>
public sealed class DrawingComponentTransferEffect : DrawingEffect
{
    public DrawingComponentTransfer Transfer { get; }
    public DrawingColorInterpolation Interpolation { get; }
    public DrawingComponentTransferEffect(DrawingComponentTransfer transfer,
        DrawingColorInterpolation interpolation = DrawingColorInterpolation.Srgb)
    {
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        Transfer = transfer ?? throw new ArgumentNullException(nameof(transfer));
        Interpolation = interpolation;
    }
}
