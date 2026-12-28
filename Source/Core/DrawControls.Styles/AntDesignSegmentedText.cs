using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

public static class AntDesignSegmentedText
{
    public static IDrawingDataTemplate Item { get; } = new DrawingDataTemplate((item, host) =>
    {
        var text = new DrawingTextBlock { Theme = null, Text = item?.ToString(), Trimming = TextLayoutTrimming.CharacterEllipsis };
        if (host is DrawingContentPresenter presenter)
            text.SetBinding(DrawingTextBlock.ForegroundProperty, new TypedBinding<DrawingContentPresenter, Brush?>(presenter, static source => source.Foreground, nameof(DrawingContentPresenter.Foreground)));
        return text;
    }, null);
}
