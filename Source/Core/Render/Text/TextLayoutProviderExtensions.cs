using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Typography;

public static class TextLayoutProviderExtensions
{
    /// <summary>Creates a thread-bound provider for a snapshot shaper and its optional font coverage.</summary>
    public static ITextLayoutProvider CreateDetachedProvider(Func<TextLayoutRequest, TextLayout?> create, IFontCoverage? coverage = null)
        => new DetachedTextProvider(create ?? throw new ArgumentNullException(nameof(create)), coverage: coverage);

    /// <summary>Creates a retained formatter. Dispose the formatter and each line independently.</summary>
    public static ITextFormatter CreateRetainedFormatter(this ITextLayoutProvider provider, TextLayoutRequest paragraph)
        => new RetainedParagraph(provider ?? throw new ArgumentNullException(nameof(provider)),
            paragraph ?? throw new ArgumentNullException(nameof(paragraph)));

    /// <summary>Scalar coverage of the backend that shapes this provider's text. Use it on the layout thread, while
    /// the provider itself is usable. Returns null when the backend does not expose scalar coverage.</summary>
    public static IFontCoverage? GetFontCoverage(this ITextLayoutProvider provider)
        => provider is null ? throw new ArgumentNullException(nameof(provider))
            : provider as IFontCoverage ?? (provider as IFontCoverageSource)?.FontCoverage;
}

/// <summary>A text feature or provider whose coverage service is a separate object.</summary>
public interface IFontCoverageSource
{
    /// <summary>Gets the optional coverage service of the shaping backend.</summary>
    IFontCoverage? FontCoverage { get; }
}
