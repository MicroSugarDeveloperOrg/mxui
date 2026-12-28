using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Decorated string content uses body ink independently of the indicator's foreground.</summary>
public static class AntDesignBadgeText
{
    public static IDrawingDataTemplate Content { get; } = new DrawingDataTemplate((data, host) =>
    {
        var text = new DrawingTextBlock { Text = data?.ToString(), Theme = null };
        if (host is DrawingContentPresenter presenter)
            text.SetBinding(DrawingTextBlock.ForegroundProperty, new TypedBinding<DrawingContentPresenter, Brush?>(
                presenter, static source => source.Foreground, nameof(DrawingContentPresenter.Foreground)));
        return text;
    }, typeof(string));
}
