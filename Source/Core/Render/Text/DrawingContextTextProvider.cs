using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Shapes with the drawing context that is currently painting, so its layouts can be drawn in that context.
/// It is closed when the context stops painting.</summary>
internal sealed class DrawingContextTextProvider(ITextLayoutContext context) : ITextLayoutProvider, IFontCoverageSource
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private bool _closed;
    internal void Close() => _closed = true;
    private void Check()
    {
        if (_closed || _thread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("The text provider belongs to the drawing context that was painting when it was requested.");
    }

    public IFontCoverage? FontCoverage => context.GetFontCoverage();

    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        Check();
        return context.CreateTextLayout(request ?? throw new ArgumentNullException(nameof(request)));
    }

    public ITextFormatter CreateTextFormatter(TextLayoutRequest paragraph)
    {
        Check();
        return new RetainedParagraph(this, paragraph ?? throw new ArgumentNullException(nameof(paragraph)));
    }
}
