using System.ComponentModel;
using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable shader sources and input counts shared by all instances of a generated effect.</summary>
public sealed class DrawingShader
{
    /// <summary>Creates a description for a generated effect with up to 64 scalar components and three images.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public DrawingShader(string name, int valueCount, int imageCount, IReadOnlyDictionary<string, string> sources)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A shader name is required.", nameof(name));
        if ((uint)valueCount > 64) throw new ArgumentOutOfRangeException(nameof(valueCount));
        if ((uint)imageCount > 3) throw new ArgumentOutOfRangeException(nameof(imageCount));
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        var copy = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in sources)
        {
            if (string.IsNullOrWhiteSpace(entry.Key) || string.IsNullOrWhiteSpace(entry.Value))
                throw new ArgumentException("Expected a language and non-empty source.", nameof(sources));
            copy.Add(entry.Key, entry.Value);
        }
        Name = name;
        ValueCount = valueCount;
        ImageCount = imageCount;
        Sources = new ReadOnlyDictionary<string, string>(copy);
    }

    /// <summary>The effect name used for compilation diagnostics.</summary>
    public string Name { get; }
    internal int ValueCount { get; }
    internal int ImageCount { get; }

    /// <summary>Gets the immutable map of language identifiers to generated shader source for rendering backends.</summary>
    /// <remarks>
    /// Each case-sensitive key identifies both a language and a stable binding layout.
    /// Incompatible layouts require a new key. If no key is recognized, draw the original
    /// content and report the missing variant once per shader and device.
    /// <para>
    /// <c>mxData</c> is an array of four-component floats. Slot 0 holds logical width,
    /// logical height, scale and zero (for bottom-up GL framebuffers, component W is
    /// the source texture height in pixels). Slot 1 holds the pixel vectors for the
    /// full width (xy) and height (zw), including rotation, skew and reflection.
    /// Slot 2 holds the transformed element origin relative to the layer in xy,
    /// then two zeros. Multiply normalized coordinates by the two vectors and
    /// add the origin to obtain layer pixels. Slot 3 stores the inverse vectors
    /// in the same order, applied after subtracting the origin. Slots 4 through
    /// 6 hold image rectangles (left, top, width, height) in pixels.
    /// Slot 7 onward packs numeric values
    /// in declaration order, four per slot with trailing zeros.
    /// </para>
    /// <para>
    /// Input 0 is the original content. Inputs 1 through 3 are images in declaration
    /// order. Bind a transparent 1 by 1 image for a missing input. Coordinates start
    /// at the top left. Sample linearly with clamped edges in premultiplied color.
    /// </para>
    /// <list type="bullet">
    /// <item><description><c>SkSL</c> uses <c>main(float2)</c>, uniform <c>mxData</c>
    /// and child shaders <c>mxImage0</c> through <c>mxImage3</c>.</description></item>
    /// <item><description><c>GLSL330</c> and <c>GLSLES300</c> use <c>main()</c>,
    /// uniform <c>mxData</c>, samplers <c>mxImage0</c> through <c>mxImage3</c>
    /// and fragment output <c>mxColor</c>.</description></item>
    /// <item><description><c>HLSL</c> uses <c>D2D_PS_ENTRY(Effect)</c>, constant
    /// buffer <c>b0</c> and numbered Direct2D inputs.</description></item>
    /// <item><description><c>MSL</c> uses fragment function <c>Effect</c>,
    /// <c>buffer(0)</c> and numbered texture slots starting at zero.</description></item>
    /// </list>
    /// </remarks>
    public IReadOnlyDictionary<string, string> Sources { get; }
}
