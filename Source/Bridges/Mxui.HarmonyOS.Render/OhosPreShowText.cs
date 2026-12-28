using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

/// <summary>Measures text while the XComponent has no surface yet. A view that takes its size from its text would
/// otherwise stay empty and never get one. OH_Drawing needs no surface, but the
/// first frame has a font collection and generation of its own, so these layouts only measure.</summary>
internal sealed class OhosPreShowText(Func<TextLayoutRequest, TextLayout> shape) :
    IRenderSurfaceTransientPreShowTextLayoutFeature, ITextLayoutProvider, IFontCoverageSource
{
    private static readonly OhosTextCache Text = new(detached: true);
    internal static readonly OhosPreShowText Shared = new(static request => Text.Create(request, Text.Generation));

    TextLayout? IRenderSurfaceTextLayoutFeature.CreateTextLayout(TextLayoutRequest request) => shape(request);

    TextLayout ITextLayoutProvider.CreateTextLayout(TextLayoutRequest request) => shape(request);

    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph)
        => new RetainedParagraph(this, paragraph ?? throw new ArgumentNullException(nameof(paragraph)));

    IFontCoverage? IFontCoverageSource.FontCoverage => OhosFonts.Coverage;
}
