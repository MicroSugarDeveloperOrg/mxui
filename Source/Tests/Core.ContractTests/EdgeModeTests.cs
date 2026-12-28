using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard RenderOptions.EdgeMode: aliased shape edges, inherited through the drawing tree.</summary>
[TestClass]
public sealed class EdgeModeTests
{
    private static int PartialAlpha(DrawingImage image)
    {
        var pixels = image.CopyRgba32Pixels(); var count = 0;
        for (var i = 3; i < pixels.Length; i += 4) if (pixels[i] is > 0 and < 255) count++;
        return count;
    }

    [TestMethod]
    public void AliasedSessionStateDrawsHardEdgesAndRestores()
    {
        DrawingImage Draw(bool restored) => TestSnapshots.Capture(40, 40, drawing =>
        {
            var context = (IEdgeModeDrawingContext)drawing;
            using (context.Save()) { context.SetEdgeMode(EdgeMode.Aliased); context.FillEllipse(new Rect(2, 2, 15, 15), Colors.Black); }
            if (!restored) return;
            context.FillEllipse(new Rect(20, 20, 15, 15), Colors.Black);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.SetEdgeMode((EdgeMode)7));
        });
        Assert.AreEqual(0, PartialAlpha(Draw(false)), "Aliased edges have no partial coverage.");
        Assert.IsTrue(PartialAlpha(Draw(true)) > 0, "Restoring the state brings antialiasing back.");
    }

    [TestMethod]
    public void InheritedEdgeModeAppliesToDescendantShapes()
    {
        DrawingImage Draw(EdgeMode mode)
        {
            using var scene = new DrawingScene(null); using var panel = new DrawingPanel();
            using var shape = new DrawingEllipse { Fill = new SolidColorBrush(Colors.Black) };
            DrawingRenderOptions.SetEdgeMode(panel, mode);
            scene.Children.Add(panel); panel.Children.Add(shape); scene.Arrange(new Rect(0, 0, 40, 40));
            panel.Arrange(new Rect(0, 0, 40, 40)); shape.Arrange(new Rect(3, 3, 31, 31));
            return TestSnapshots.Capture(40, 40, c => scene.DrawToContext(c, new Size(40, 40), arrangeRoots: false));
        }
        Assert.IsTrue(PartialAlpha(Draw(EdgeMode.Unspecified)) > 0);
        Assert.AreEqual(0, PartialAlpha(Draw(EdgeMode.Aliased)), "The ancestor's EdgeMode reaches the shape.");
    }
}

[TestClass]
public sealed class RenderOptionsXamlTests
{
    [TestMethod]
    public void ConvertedRenderOptionsAndTabNavigationCompile()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" DrawingRenderOptions.EdgeMode="Aliased" DrawingRenderOptions.BitmapInterpolationMode="HighQuality"
                          DrawingKeyboardNavigation.TabNavigation="Cycle">
              <DrawingButton Content="x" IsTabStop="False" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "EdgeMode");
        StringAssert.Contains(result.Generated, "HighQuality");
        StringAssert.Contains(result.Generated, "KeyboardNavigationMode.Cycle");
    }
}
