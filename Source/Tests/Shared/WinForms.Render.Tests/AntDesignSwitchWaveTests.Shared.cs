using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    private static Rect SwitchWaveSceneRect(IDrawingElement element)
    {
        double x = 0, y = 0;
        for (var node = element; node is not null; node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
        return new Rect(x, y, element.LayoutRect.Width, element.LayoutRect.Height);
    }
}
