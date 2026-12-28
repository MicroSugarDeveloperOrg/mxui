using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>WrapPanel items take their natural size along the line, like the standard XAML WrapPanel: a stretch-aligned
/// button does not fill the line (found converting a third-party gallery page of buttons in a WrapPanel).</summary>
[TestClass]
public class DrawingWrapPanelLayoutContractTests
{
    /// <summary>Desires up to 500 wide, but never more than offered: like wrapping text.</summary>
    private sealed class Flexible : DrawingElement
    {
        public int Measures { get; private set; }
        protected override Size MeasureOverride(Size constraint)
        { Measures++; return new Size(Math.Min(constraint.Width, 500), constraint.Width < 500 ? 60 : 20); }
    }

    [TestMethod]
    public void StretchAlignedItemsKeepTheirNaturalWidthAndWrap()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var wrap = new DrawingWrapPanel { ItemSpacing = 12, LineSpacing = 12 };
        var buttons = Enumerable.Range(0, 4).Select(i => new DrawingButton { Content = "B" + i, MinWidth = 90 }).ToArray();
        foreach (var button in buttons) wrap.Children.Add(button);
        scene.Children.Add(wrap); scene.Arrange(new Rect(0, 0, 330, 400));
        wrap.Measure(330, 400); wrap.Arrange(new Rect(0, 0, 330, 400)); wrap.UpdateLayout();
        Assert.IsTrue(buttons.All(button => button.LayoutRect.Width < 150), string.Join(", ", buttons.Select(b => b.LayoutRect)));
        Assert.AreEqual(buttons[0].LayoutRect.Y, buttons[1].LayoutRect.Y, "The first items share a line.");
        Assert.AreEqual(buttons[0].LayoutRect.Right + 12, buttons[1].LayoutRect.X, 0.01);
        Assert.IsTrue(buttons[^1].LayoutRect.Y > buttons[0].LayoutRect.Y, "Items wrap when the line is full.");
        Assert.IsTrue(wrap.DesiredSize.Width <= 330);
    }

    [TestMethod]
    public void AnItemWiderThanTheLineIsMeasuredAtTheLineWidth()
    {
        var wrap = new DrawingWrapPanel();
        var wide = new Flexible();
        wrap.Children.Add(wide);
        wrap.Measure(200, 600); wrap.Arrange(new Rect(0, 0, 200, 600));
        Assert.AreEqual(new Rect(0, 0, 200, 60), wide.LayoutRect, "Re-measured at the line width (content wraps, no overflow).");
        Assert.AreEqual(new Size(200, 60), wrap.DesiredSize);
    }
}
