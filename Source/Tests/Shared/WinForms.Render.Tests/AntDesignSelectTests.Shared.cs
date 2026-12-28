using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using Size = MicroSugar.Mxui.Size;
using Point = MicroSugar.Mxui.Point;
using Brushes = MicroSugar.Mxui.Media.Brushes;
namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    private static IEnumerable<IDrawingElement> SelectWalk(IDrawingElement root)
    { yield return root; if (root is IDrawingContainer container) foreach (var child in container.Children) foreach (var node in SelectWalk(child)) yield return node; }
}
