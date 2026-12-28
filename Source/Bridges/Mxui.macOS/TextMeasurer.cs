using AppKit;
using CoreGraphics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.macOS;

/// <summary>Measure with the same text cell as the native label, including its drawing insets.</summary>
public class TextMeasurer : IMeasureCapability<TextLayoutRequest>
{
    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Size Measure(TextLayoutRequest request)
    {
        try
        {
            using var label = TextBlockHandler.CreateLabel();
            label.Font = TextBlockHandler.BuildFont(request.Style);
            label.StringValue = request.Text;
            TextBlockHandler.ConfigureLines(label, request.Wrapping, request.Trimming, request.MaxLines);
            var cell = label.Cell!;

            var size = request.Wrapping == TextLayoutWrapping.Wrap && double.IsFinite(request.Constraint.Width)
                ? cell.CellSizeForBounds(new CGRect(0, 0, (nfloat)request.Constraint.Width, nfloat.MaxValue))
                : cell.CellSize;
            return new Size(request.Text.Length == 0 ? 0 : Math.Ceiling((double)size.Width),
                Math.Ceiling((double)size.Height));
        }
        catch
        {
            // Preserve the non-throwing measurement contract during layout.
            return Size.Zero;
        }
    }
}
