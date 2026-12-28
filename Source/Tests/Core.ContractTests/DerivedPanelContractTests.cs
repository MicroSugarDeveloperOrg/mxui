using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DerivedPanelContractTests
{
    private sealed class CustomGrid : DrawingGrid { }
    private sealed class Editor : DrawingTextBox
    {
        public override Type StyleKey => typeof(DrawingTextBox);
    }

    [TestMethod]
    public void DerivedGridRetainsStarSpanAndSharedSizeAfterMutation()
    {
        using var scene = new DrawingScene();
        using var stack = new DrawingStack();
        DrawingGrid.SetIsSharedSizeScope(stack, true);
        using var first = new CustomGrid();
        using var second = new CustomGrid();
        foreach (var grid in new[] { first, second })
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "label" });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1) });
            grid.Children.Add(new DrawingBorder { Width = grid == first ? 80 : 40, Height = 20 });
            var span = new DrawingBorder { Height = 10 };
            DrawingGrid.SetRow(span, 1);
            DrawingGrid.SetColumnSpan(span, 2);
            grid.Children.Add(span);
            stack.Children.Add(grid);
        }
        scene.Children.Add(stack);
        void Layout()
        {
            stack.Measure(320, double.PositiveInfinity);
            scene.Arrange(new Rect(0, 0, 320, 180));
            stack.Arrange(new Rect(0, 0, 320, 180));
            scene.UpdateLayout();
            scene.UpdateLayout();
        }
        Layout();
        Assert.AreEqual(80d, second.GetArrangedTracks(Orientation.Horizontal)[0].Width, 0.01);
        Assert.AreEqual(320d, second.Children[1].LayoutRect.Width, 0.01);
        Assert.AreEqual(20d, second.Children[1].LayoutRect.Y, 0.01);
        first.Children.Add(new DrawingBorder { Width = 100 });
        Layout();
        Assert.AreEqual(100d, second.GetArrangedTracks(Orientation.Horizontal)[0].Width, 0.01);
        Assert.AreEqual(220d, second.GetArrangedTracks(Orientation.Horizontal)[1].Width, 0.01);
    }

    [TestMethod]
    public void DerivedEditorCanUseTheBaseThemeAndSelector()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var editor = new Editor { Text = "hello" };
        scene.Content = editor;
        scene.OnLoaded();
        scene.Measure(320, 100);
        scene.Arrange(new Rect(0, 0, 320, 100));
        scene.UpdateLayout();
        Assert.IsTrue(DrawingStyleSelector.ForType<DrawingTextBox>().Matches(editor));
        Assert.IsNotNull(editor.TemplateRoot);
        Assert.AreEqual("hello", editor.Text);
    }
}
