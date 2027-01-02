namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Lets an application or a library compute the pixels of an element and its subtree on the CPU, for example a
/// convolution or a displacement. Use it like the built-in effects.
/// </summary>
/// <remarks>GPU back ends read the layer back and upload the result, so keep the area small and avoid animating it.
/// On an HDR display the layer is limited to the standard range. Back ends without readable layer pixels (such as
/// Wasm DOM mode) draw the original content without applying the effect, matching <c>DrawingShaderEffect</c>.</remarks>
public abstract class DrawingPixelEffect : DrawingEffect
{
    /// <summary>
    /// The area the effect needs in order to produce <paramref name="bounds"/>, in the coordinates of the element. It is
    /// also the area around the content that the result can cover, so an effect that moves or spreads pixels returns
    /// bounds that are larger on every side it reaches. The default is the same rectangle.
    /// </summary>
    public virtual Rect GetSourceBounds(Rect bounds) => bounds;

    /// <summary>Computes the destination from the source. Both cover the same area. The destination starts transparent.
    /// It may run on another thread and more than once for the same content.</summary>
    protected abstract void Process(DrawingPixelEffectContext context);

    internal void Run(DrawingPixelEffectContext context) => Process(context);
}

/// <summary>The pixels of one <see cref="DrawingPixelEffect"/> call: premultiplied sRGB, 4 bytes per pixel in the order
/// R, G, B, A, rows from top to bottom without gaps. Valid only during the call.</summary>
public readonly ref struct DrawingPixelEffectContext
{
    internal DrawingPixelEffectContext(ReadOnlySpan<byte> source, Span<byte> destination, int width, int height, double scale)
    { Source = source; Destination = destination; PixelWidth = width; PixelHeight = height; Scale = scale; }

    public ReadOnlySpan<byte> Source { get; }
    public Span<byte> Destination { get; }
    public int PixelWidth { get; }
    public int PixelHeight { get; }
    /// <summary>Pixels for one device-independent pixel of the element, including its transforms.</summary>
    public double Scale { get; }
}
