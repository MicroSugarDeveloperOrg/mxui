using MicroSugar.Mxui.DrawControls;
using Tree = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>WPF/Avalonia ArrangeCore. A Stretch element its size limits keep smaller than the slot is centred;
/// an element larger than the slot starts at the leading edge.</summary>
[TestClass]
public sealed class WpfStretchAlignmentTests
{
    private static Rect Arrange(DrawingElement child, double slotWidth = 300, double slotHeight = 200)
    {
        using var host = new DrawingGrid();
        host.Children.Add(child);
        host.Measure(slotWidth, slotHeight); host.Arrange(new Rect(0, 0, slotWidth, slotHeight));
        var rect = child.LayoutRect;
        host.Children.Remove(child);
        return rect;
    }

    [TestMethod]
    public void FixedSizeStretchElementsAreCentred()
    {
        using var child = new DrawingBorder { Width = 100, Height = 50 };
        Assert.AreEqual(new Rect(100, 75, 100, 50), Arrange(child));
    }

    [TestMethod]
    public void MaxLimitedStretchElementsAreCentred()
    {
        using var child = new DrawingBorder { MaxWidth = 120, MaxHeight = 40 };
        Assert.AreEqual(new Rect(90, 80, 120, 40), Arrange(child));
    }

    [TestMethod]
    public void ExplicitAlignmentsKeepTheirEdges()
    {
        using var left = new DrawingBorder { Width = 100, Height = 50, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        Assert.AreEqual(new Rect(0, 0, 100, 50), Arrange(left));
        using var right = new DrawingBorder { Width = 100, Height = 50, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        Assert.AreEqual(new Rect(200, 150, 100, 50), Arrange(right));
        using var center = new DrawingBorder { Width = 100, Height = 50, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Assert.AreEqual(new Rect(100, 75, 100, 50), Arrange(center));
    }

    [TestMethod]
    public void UnlimitedStretchElementsStillFillTheSlot()
    {
        using var child = new DrawingBorder();
        Assert.AreEqual(new Rect(0, 0, 300, 200), Arrange(child));
        using var oneAxis = new DrawingBorder { Width = 100 };
        Assert.AreEqual(new Rect(100, 0, 100, 200), Arrange(oneAxis), "Only the limited axis is centred.");
    }

    [TestMethod]
    public void OversizedStretchElementsStartAtTheLeadingEdge()
    {
        using var ltr = new DrawingBorder { MinWidth = 400, MinHeight = 260 };
        Assert.AreEqual(new Rect(0, 0, 400, 260), Arrange(ltr));
        using var rtl = new DrawingBorder { MinWidth = 400, FlowDirection = DrawingFlowDirection.RightToLeft };
        Assert.AreEqual(-100d, Arrange(rtl).X, "Right to left, the leading edge is the right edge.");
        using var centered = new DrawingBorder { MinWidth = 400, HorizontalAlignment = HorizontalAlignment.Center };
        Assert.AreEqual(-50d, Arrange(centered).X, "Center overflows evenly, as before.");
    }

    [TestMethod]
    public void MarginsDeflateTheSlotBeforeCentring()
    {
        using var child = new DrawingBorder { Width = 100, Height = 50, Margin = new Thickness(10, 20, 30, 40) };
        // Slot after margins: x 10..270 (260 wide), y 20..160 (140 high).
        Assert.AreEqual(new Rect(90, 65, 100, 50), Arrange(child));
    }

    [TestMethod]
    public void RightToLeftCentresTheSameWay()
    {
        using var child = new DrawingBorder { Width = 100, Height = 50, FlowDirection = DrawingFlowDirection.RightToLeft };
        Assert.AreEqual(new Rect(100, 75, 100, 50), Arrange(child));
    }

    [TestMethod]
    [DataRow(1.0)] [DataRow(1.25)] [DataRow(1.5)] [DataRow(1.75)] [DataRow(2.0)]
    public void RoundedCentringKeepsBothSidesWithinOneDevicePixel(double scale)
    {
        using var tree = new Tree(scale);
        using var host = new DrawingGrid { UseLayoutRounding = true };
        using var child = new DrawingBorder { Width = 101.3, Height = 33.7 };
        host.Children.Add(child); tree.Scene.Children.Add(host);
        host.Measure(301, 101); host.Arrange(new Rect(0, 0, 301, 101));
        var rect = child.LayoutRect;
        var left = rect.X * scale; var right = (301 - rect.Right) * scale;
        var top = rect.Y * scale; var bottom = (101 - rect.Bottom) * scale;
        Assert.IsLessThanOrEqualTo(1 + 1e-9, Math.Abs(left - right), $"{rect} at {scale}x");
        Assert.IsLessThanOrEqualTo(1 + 1e-9, Math.Abs(top - bottom), $"{rect} at {scale}x");
        Assert.AreEqual(Math.Round(rect.X * scale), rect.X * scale, 1e-6, "Edges stay on device pixels.");
    }

    [TestMethod]
    public void PercentageLengthsCentreLikeFixedOnes()
    {
        using var child = new DrawingBorder { WidthLength = new DrawingLength(0.5, true, 0) };
        var rect = Arrange(child);
        Assert.AreEqual(150d, rect.Width, 0.01);
        Assert.AreEqual(75d, rect.X, 0.01);
    }
}
