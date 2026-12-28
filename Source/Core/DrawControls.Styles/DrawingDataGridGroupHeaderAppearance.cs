namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Indentation chosen by the default group-header theme, independently of the grid presenter.</summary>
public static class DrawingDataGridGroupHeaderAppearance
{
    public static Thickness Indent(int level) => new(8 + Math.Max(0, level) * 16d, 0, 8, 0);
}
