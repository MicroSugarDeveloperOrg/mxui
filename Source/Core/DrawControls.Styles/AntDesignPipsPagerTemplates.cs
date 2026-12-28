namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Ant Design pip visual for <see cref="DrawingPipsPager"/>'s PART_PipsPagerList items (a small round dot).</summary>
public static class AntDesignPipsPagerTemplates
{
    public static IDrawingDataTemplate Pip { get; } = new DrawingDataTemplate(static _ =>
    {
        var dot = new DrawingBorder { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(2) };
        dot.SetDynamicResource(DrawingBorder.BackgroundProperty, "antd.placeholder");
        return dot;
    });
}
