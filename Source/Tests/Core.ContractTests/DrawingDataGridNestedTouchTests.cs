using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataGridNestedTouchTests
{
    [TestMethod]
    [DataRow(100, false, PointerDeviceType.Touch)]
    [DataRow(520, true, PointerDeviceType.Touch)]
    [DataRow(520, true, PointerDeviceType.Mouse)]
    public void TouchPansGridBodyBeforeOuterPage(int top, bool partial, PointerDeviceType device)
    {
        using var scene = new DrawingScene(null);
        using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Height = 360 };
        grid.Columns.Add(new DrawingDataGridTextColumn { Header = "ID", Width = GridLength.Pixels(140), Binding = new DrawingDataGridValueAccessor<int, string>(value => value.ToString()) });
        grid.ItemsSource = Enumerable.Range(0, 20000).ToArray();
        using var content = new DrawingStack { Spacing = 0 };
        content.Children.Add(new DrawingBorder { Height = top }); content.Children.Add(grid); content.Children.Add(new DrawingBorder { Height = 900 });
        using var outer = new DrawingScrollViewer { Content = content }; scene.Content = outer; scene.OnLoaded();
        scene.Measure(400, 700); scene.Arrange(new Rect(0, 0, 400, 700)); scene.UpdateLayout(); scene.OnGotFocus(EventArgs.Empty);
        var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        var cell = part.RealizedRows.OrderBy(row => row.ItemIndex).Skip(partial ? 2 : 5).First().RealizedCells.First();
        var bounds = DrawingVisualGeometry.GetBounds(scene, cell)!.Value;
        var x = bounds.X + bounds.Width / 2; var y = bounds.Y + bounds.Height / 2;
        var hit = scene.HitTest(new Point(x, y)); var chain = new List<string>();
        for (var node = hit; node is not null; node = node.VisualParent) chain.Add($"{node.GetType().Name}:focus={node.Focusable},owner={node is IDrawingPointerInputOwner}");
        scene.OnPointerPressed(new(PointerPhase.Pressed, device) { X = x, Y = y, PointerId = 1, Button = device == PointerDeviceType.Mouse ? MouseButton.Left : MouseButton.None });
        if (device == PointerDeviceType.Touch) for (var i = 1; i <= 5; i++) scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Touch) { X = x, Y = y - i * 12, PointerId = 1 });
        scene.OnPointerReleased(new(PointerPhase.Released, device) { X = x, Y = device == PointerDeviceType.Touch ? y - 60 : y, PointerId = 1, Button = device == PointerDeviceType.Mouse ? MouseButton.Left : MouseButton.None }); scene.UpdateLayout();
        if (device == PointerDeviceType.Touch) Assert.IsTrue(part.VerticalOffset > 0, $"Grid={part.VerticalOffset}, outer={outer.VerticalOffset}; hit={string.Join(" -> ", chain)}");
        Assert.AreEqual(0d, outer.VerticalOffset);
        Assert.AreSame(grid, scene.FocusedElement, "Pointer selection must still acquire keyboard focus.");
        if (partial) { grid.Focus(); scene.UpdateLayout(); Assert.IsTrue(outer.VerticalOffset > 0, "Explicit focus requests retain reveal behavior."); }
    }
}