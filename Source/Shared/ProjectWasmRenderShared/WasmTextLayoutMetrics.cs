using MicroSugar.Mxui.Rendering;

#if MXUI_WEBGL2
namespace MicroSugar.Mxui.Wasm.Rendering.WebGL2;
#elif MXUI_WASM_SKIA
namespace MicroSugar.Mxui.Wasm.Rendering.Skia;
#elif MXUI_WASM_DOM
namespace MicroSugar.Mxui.Wasm.Rendering.Dom;
#else
namespace MicroSugar.Mxui.Wasm.Rendering;
#endif

// Synchronous numeric transport, not a native layout or glyph buffer. The common
// case fits four lines on the stack; longer layouts are fetched in full once.
internal static class WasmTextLayoutMetrics
{
    internal const int HeaderLength = 5, LineLength = 8, ExtendedLength = 10;
    internal const int InlineLength = HeaderLength + 4 * ExtendedLength;

    internal static int RequiredLength(ReadOnlySpan<double> data)
    {
        if (data.Length < HeaderLength || data[0] != 1 && (data[0] != 2 || data[4] == 0))
            throw new InvalidOperationException("Text backend returned an unsupported metrics packet.");
        var count = Integer(data[4]);
        var stride = data[0] == 2 ? ExtendedLength : LineLength;
        if (count > (int.MaxValue - HeaderLength) / stride)
            throw new InvalidOperationException("Text backend returned too many metric lines.");
        return HeaderLength + count * stride;
    }

    internal static TextLayoutMetrics Parse(ReadOnlySpan<double> data, string? text = null)
    {
        var length = RequiredLength(data);
        if (data.Length < length)
            throw new InvalidOperationException("Text backend returned incomplete line metrics.");
        var overflow = Flag(data[3]);
        var stride = data[0] == 2 ? ExtendedLength : LineLength;
        var lines = new TextLineMetrics[(length - HeaderLength) / stride];
        for (var index = 0; index < lines.Length; index++)
        {
            var row = data.Slice(HeaderLength + index * stride, stride);
            lines[index] = new TextLineMetrics(Integer(row[0]), Integer(row[1]), row[2], row[3],
                row[4], row[5], row[6], Flag(row[7]));
            if (text is not null)
                lines[index] = lines[index].WithLineEnd(text, stride == ExtendedLength && Flag(row[9]),
                    stride == ExtendedLength ? row[8] : 0);
        }
        return new TextLayoutMetrics(new Size(data[1], data[2]), lines, overflow);
    }

    private static int Integer(double value)
    {
        if (!double.IsFinite(value) || value < 0 || value > int.MaxValue || Math.Truncate(value) != value)
            throw new InvalidOperationException("Text backend returned an invalid metric index.");
        return (int)value;
    }
    private static bool Flag(double value) => value switch
    {
        0 => false, 1 => true,
        _ => throw new InvalidOperationException("Text backend returned an invalid metric flag.")
    };
}
