using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: Grid.IsSharedSizeScope + SharedSizeGroup.</summary>
[TestClass]
public class P4GridSharedSizeContractTests
{
    private static DrawingGrid Row(double labelWidth, string? group)
    {
        var grid = new DrawingGrid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = group });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) });
        var label = new DrawingBorder { Width = labelWidth, Height = 20 }; DrawingGrid.SetColumn(label, 0);
        var value = new DrawingBorder { Height = 20 }; DrawingGrid.SetColumn(value, 1);
        grid.Children.Add(label); grid.Children.Add(value);
        return grid;
    }

    [TestMethod]
    public void GroupedTracksTakeTheLargestSizeInTheScope()
    {
        using var scene = new DrawingScene();
        using var stack = new DrawingStack();
        DrawingGrid.SetIsSharedSizeScope(stack, true);
        var a = Row(100, "Label"); var b = Row(40, "Label"); var c = Row(30, null);
        stack.Children.Add(a); stack.Children.Add(b); stack.Children.Add(c); scene.Children.Add(stack);
        scene.Arrange(new Rect(0, 0, 400, 300)); stack.Arrange(new Rect(0, 0, 400, 300)); scene.UpdateLayout(); scene.UpdateLayout();
        double First(DrawingGrid g) => g.GetArrangedTracks(Orientation.Horizontal)[0].Width;
        Assert.AreEqual(100, First(a), 0.01);
        Assert.AreEqual(100, First(b), 0.01, "b's grouped column grows to a's width.");
        Assert.AreEqual(30, First(c), 0.01, "Ungrouped tracks are unaffected.");

        ((DrawingBorder)a.Children[0]).Width = 60; scene.UpdateLayout(); scene.UpdateLayout();
        Assert.AreEqual(60, First(a), 0.01); Assert.AreEqual(60, First(b), 0.01, "The group follows the new maximum.");

        DrawingGrid.SetIsSharedSizeScope(stack, false); scene.UpdateLayout(); scene.UpdateLayout();
        Assert.AreEqual(40, First(b), 0.01, "Without a scope each grid sizes on its own.");
    }

    [TestMethod]
    public void SharedSizeMarkupCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" DrawingGrid.IsSharedSizeScope="True">
              <DrawingGrid>
                <DrawingGrid.ColumnDefinitions><ColumnDefinition Width="Auto" SharedSizeGroup="Label" /><ColumnDefinition /></DrawingGrid.ColumnDefinitions>
              </DrawingGrid>
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
