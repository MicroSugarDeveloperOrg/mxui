using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Statically referenced string templates. User ContentTemplate/TitleTemplate retain priority.</summary>
public static class AntDesignNotificationText
{
    public static IDrawingDataTemplate Body { get; } = new DrawingDataTemplate((data, host) => Create(data, host, null), typeof(string));
    public static IDrawingDataTemplate Title { get; } = new DrawingDataTemplate((data, host) => Create(data, host, 16), typeof(string));
    private static DrawingTextBlock Create(object? data, IDrawingElement? host, double? size)
    {
        var text = new DrawingTextBlock { Text = data?.ToString(), Theme = null, Wrapping = TextLayoutWrapping.Wrap };
        text.FontSize = size ?? 14; text.LineHeight = size is null ? 22 : 24;
        if (size is not null) text.FontWeight = FontWeight.Bold;
        if (host is DrawingContentPresenter presenter)
            text.SetBinding(DrawingTextBlock.ForegroundProperty, new TypedBinding<DrawingContentPresenter, Brush?>(presenter, static source => source.Foreground, nameof(DrawingContentPresenter.Foreground)));
        else text.SetDynamicResource(DrawingTextBlock.ForegroundProperty, "antd.text");
        return text;
    }
}
