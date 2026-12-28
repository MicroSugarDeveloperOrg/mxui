using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML RelativePanel: placement relative to the panel and to siblings.</summary>
[TestClass]
public class DrawingRelativePanelContractTests
{
    private static DrawingBorder Box(double w, double h) => new() { Width = w, Height = h };

    [TestMethod]
    public void SiblingsAndPanelEdgesPlaceChildren()
    {
        using var panel = new DrawingRelativePanel();
        var icon = Box(40, 40); var title = Box(100, 20); var subtitle = Box(80, 16); var badge = Box(30, 30); var footer = Box(10, 10);
        DrawingRelativePanel.SetRightOf(title, icon);
        DrawingRelativePanel.SetBelow(subtitle, title); DrawingRelativePanel.SetAlignLeftWith(subtitle, title);
        DrawingRelativePanel.SetAlignRightWithPanel(badge, true); DrawingRelativePanel.SetAlignVerticalCenterWithPanel(badge, true);
        DrawingRelativePanel.SetBelow(footer, icon); DrawingRelativePanel.SetAlignLeftWithPanel(footer, true); DrawingRelativePanel.SetAlignRightWithPanel(footer, true);
        footer.Width = double.NaN; footer.HorizontalAlignment = HorizontalAlignment.Stretch;
        // Declared before its anchor: order does not matter.
        panel.Children.Add(subtitle); panel.Children.Add(icon); panel.Children.Add(title); panel.Children.Add(badge); panel.Children.Add(footer);
        panel.Measure(400, 100); panel.Arrange(new Rect(0, 0, 400, 100));

        Assert.AreEqual(new Rect(0, 0, 40, 40), icon.LayoutRect, "No constraint: the panel's start.");
        Assert.AreEqual(new Rect(40, 0, 100, 20), title.LayoutRect, "RightOf.");
        Assert.AreEqual(new Rect(40, 20, 80, 16), subtitle.LayoutRect, "Below + AlignLeftWith.");
        Assert.AreEqual(new Rect(370, 35, 30, 30), badge.LayoutRect, "AlignRightWithPanel + AlignVerticalCenterWithPanel.");
        Assert.AreEqual(0d, footer.LayoutRect.X); Assert.AreEqual(400d, footer.LayoutRect.Width, "Both sides constrained: the space between.");
        Assert.AreEqual(40d, footer.LayoutRect.Y);
    }

    [TestMethod]
    public void CyclesThrow()
    {
        using var panel = new DrawingRelativePanel();
        var a = Box(10, 10); var b = Box(10, 10);
        DrawingRelativePanel.SetRightOf(a, b); DrawingRelativePanel.SetRightOf(b, a);
        panel.Children.Add(a); panel.Children.Add(b);
        Assert.ThrowsExactly<InvalidOperationException>(() => panel.Measure(100, 100));
    }

    [TestMethod]
    public void XamlNameReferencesCompile()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingRelativePanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingTextBlock x:Name="Title" Text="Title" DrawingRelativePanel.AlignHorizontalCenterWithPanel="True" />
              <DrawingTextBlock Text="Sub" DrawingRelativePanel.Below="Title" DrawingRelativePanel.AlignLeftWith="Title" />
            </DrawingRelativePanel>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingRelativePanel.BelowProperty");
    }
}
