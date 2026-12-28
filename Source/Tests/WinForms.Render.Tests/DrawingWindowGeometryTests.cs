using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Point = MicroSugar.Mxui.Point;
using Size = MicroSugar.Mxui.Size;
using HorizontalAlignment = MicroSugar.Mxui.HorizontalAlignment;

namespace WinForms.Render.Tests;

[TestClass]
public sealed class DrawingWindowGeometryTests
{
    [TestMethod]
    public void AutomaticRegionRetainsClipHolesVisibilityAndTransformedControls()
    {
        using var scene = new DrawingScene { NeedsWindowInputRegion = () => true };
        var canvas = new DrawingCanvas(); scene.Content = canvas;
        var include = new DrawingBorder { Width = 80, Height = 60, ClipToBounds = true, CornerRadius = new(16) };
        DrawingWindow.SetInputRole(include, DrawingWindowInputRole.Include);
        DrawingCanvas.SetLeft(include, 20); DrawingCanvas.SetTop(include, 20); canvas.Children.Add(include);
        var cutout = new DrawingBorder { Width = 20, Height = 20 };
        DrawingWindow.SetInputRole(cutout, DrawingWindowInputRole.Exclude);
        DrawingCanvas.SetLeft(cutout, 40); DrawingCanvas.SetTop(cutout, 40); canvas.Children.Add(cutout);
        Paint(scene);
        var first = scene.WindowInputRegion!;
        Assert.IsFalse(first.Contains(new Point(.01, .01)), "The focusable scene itself must not capture all blank space.");
        Assert.IsTrue(first.Contains(new Point(.15, .175)));
        Assert.IsFalse(first.Contains(new Point(.25, .25)), "Explicit exclusion is a native input hole.");
        Assert.IsFalse(first.Contains(new Point(.105, .105)), "Rounded ancestor clips must be honored.");
        Paint(scene); Assert.AreSame(first, scene.WindowInputRegion, "Unchanged geometry must reuse its immutable region.");
        include.RenderTransform = DrawingTransform.Translation(100, 0); Paint(scene);
        Assert.IsFalse(scene.WindowInputRegion!.Contains(new Point(.15, .175)));
        Assert.IsTrue(scene.WindowInputRegion.Contains(new Point(.65, .175)));
        include.IsVisible = false; Paint(scene);
        Assert.AreEqual(0, scene.WindowInputRegion!.Primitives.Count);
    }
    [TestMethod]
    public void AssetGeometryIncludesHolesWithoutReadingTheFrame()
    {
        using var scene = new DrawingScene { NeedsWindowInputRegion = () => true };
        var node = new DrawingBorder(); scene.Content = node;
        DrawingWindow.SetInputGeometry(node, new WindowInputRegion(new WindowShapeRectangle(new Rect(0, 0, .25, 1))));
        Paint(scene);
        Assert.IsTrue(scene.WindowInputRegion!.Contains(new Point(.1, .5)));
        Assert.IsFalse(scene.WindowInputRegion.Contains(new Point(.5, .5)));
    }
    [TestMethod]
    public void DeclaredDragRegionAutomaticallyExcludesInteractiveDescendants()
    {
        using var scene = new DrawingScene();
        var header = new DrawingGrid(); var button = new DrawingButton { Width = 40, Height = 30, HorizontalAlignment = HorizontalAlignment.Left };
        DrawingWindow.SetChromeRole(header, WindowChromeRole.Drag); header.Children.Add(button); scene.Content = header;
        scene.Measure(200, 50); scene.Arrange(new Rect(0, 0, 200, 50));
        var calls = 0; scene.WindowChromeHandler = (role, _) => { Assert.AreEqual(WindowChromeRole.Drag, role); calls++; return true; };
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { Button = MouseButton.Left, X = 150, Y = 20 });
        Assert.AreEqual(1, calls);
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { Button = MouseButton.Left, X = 20, Y = 15 });
        Assert.AreEqual(1, calls, "A business control must retain pointer input without manually declaring exclusions.");
    }
    private static void Paint(DrawingScene scene)
        => DrawingOffscreenRenderer.Render(scene.CreateRenderer(), new WinFormsDrawingSnapshotBackend(), new DrawingSnapshotOptions(new Size(200, 200)));
}
