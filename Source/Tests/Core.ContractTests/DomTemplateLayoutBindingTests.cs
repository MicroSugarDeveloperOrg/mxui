using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DomTemplateLayoutBindingTests
{
    [TestMethod]
    public void InPlacePaintUpdatesDeclineChangedTextFontConstraintsAndRemovedGeometry()
    {
        var before = new Dictionary<string, string> { ["width"] = "128px", ["fontSize"] = "14px", ["color"] = "#000000" };
        var after = new Dictionary<string, string>(before) { ["color"] = "#ffffff", ["opacity"] = ".5", ["borderRadius"] = "8px" };
        Assert.IsTrue(DomTemplateLayoutBindings.CanUpdatePaintOnly("中文", "中文", before, after));
        after.Remove("color"); Assert.IsTrue(DomTemplateLayoutBindings.CanUpdatePaintOnly("中文", "中文", before, after));
        Assert.IsFalse(DomTemplateLayoutBindings.CanUpdatePaintOnly("中文", "longer changed text", before, after));
        foreach (var (key, value) in new[] { ("fontSize", "16px"), ("width", "64px"), ("maxHeight", "20px"), ("display", "none") })
        {
            var geometry = new Dictionary<string, string>(after) { [key] = value };
            Assert.IsFalse(DomTemplateLayoutBindings.CanUpdatePaintOnly("中文", "中文", before, geometry), key);
        }
        after.Remove("width"); Assert.IsFalse(DomTemplateLayoutBindings.CanUpdatePaintOnly("中文", "中文", before, after));
    }
    private readonly Dictionary<string, string> _style = new();
    private string _text = "";
    private bool Apply(BindableProperty property, object? value, bool grid = true)
        => DomTemplateLayoutBindings.Apply(property, value, _style, ref _text, "grid", grid);

    [TestMethod]
    public void DimensionsRestoreAutomaticSizingAndKeepMaximumInfinitySemantics()
    {
        foreach (var (property, css) in new[] { (DrawingElement.WidthProperty, "width"), (DrawingElement.HeightProperty, "height"),
            (DrawingElement.MinWidthProperty, "minWidth"), (DrawingElement.MinHeightProperty, "minHeight"),
            (DrawingElement.MaxWidthProperty, "maxWidth"), (DrawingElement.MaxHeightProperty, "maxHeight") })
        {
            Assert.IsTrue(Apply(property, 128.5)); Assert.AreEqual("128.5px", _style[css]);
            Assert.IsTrue(Apply(property, 0d));
            if (property == DrawingElement.MinWidthProperty || property == DrawingElement.MinHeightProperty)
                Assert.IsFalse(_style.ContainsKey(css));
            else Assert.AreEqual("0px", _style[css]);
            var supportsAuto = property == DrawingElement.WidthProperty || property == DrawingElement.HeightProperty;
            Assert.AreEqual(supportsAuto, Apply(property, double.NaN));
            if (supportsAuto) Assert.IsFalse(_style.ContainsKey(css));
            Assert.IsFalse(Apply(property, -1d));
        }
        Assert.IsFalse(Apply(DrawingElement.WidthProperty, double.PositiveInfinity));
        Assert.IsTrue(Apply(DrawingElement.MaxWidthProperty, double.PositiveInfinity));
        Assert.IsFalse(_style.ContainsKey("maxWidth"));
    }

    [TestMethod]
    public void LayoutAndPaintSlotsStayTypedAndUseCssSideOrdering()
    {
        Assert.IsTrue(Apply(DrawingElement.MarginProperty, new Thickness(1, 2, 3, 4)));
        Assert.AreEqual("2px 3px 4px 1px", _style["margin"]);
        Assert.IsTrue(Apply(DrawingContentPresenter.PaddingProperty, new Thickness(5)));
        Assert.AreEqual("5px 5px 5px 5px", _style["padding"]);
        Assert.IsFalse(Apply(DrawingContentPresenter.PaddingProperty, new Thickness(-1)));
        Assert.IsTrue(Apply(DrawingElement.OpacityProperty, .25)); Assert.AreEqual("0.25", _style["opacity"]);
        Assert.IsFalse(Apply(DrawingElement.OpacityProperty, 1.1)); Assert.AreEqual("0.25", _style["opacity"]);
        Assert.IsTrue(Apply(DrawingElement.BackgroundProperty, new SolidColorBrush(Colors.Red)));
        Assert.AreEqual("#FF0000FF", _style["backgroundColor"]);
        Assert.IsTrue(Apply(DrawingTextBlock.ForegroundProperty, null)); Assert.AreEqual("transparent", _style["color"]);
        Assert.IsFalse(Apply(DrawingElement.BackgroundProperty, new LinearGradientBrush(Colors.Red, Colors.Blue)));
        Assert.AreEqual("#FF0000FF", _style["backgroundColor"], "An unsupported value never reaches the live DOM packet.");
        Assert.IsTrue(Apply(DrawingStack.SpacingProperty, 12d)); Assert.AreEqual("12px", _style["gap"]);
        Assert.IsFalse(Apply(DrawingStack.SpacingProperty, "12px"));
    }

    [TestMethod]
    public void GridCoordinatesAndSpansUpdateIndependentlyAndIgnoreOtherParents()
    {
        Assert.IsTrue(Apply(DrawingGrid.RowProperty, 2)); Assert.IsTrue(Apply(DrawingGrid.RowSpanProperty, 3));
        Assert.AreEqual("3", _style["gridRowStart"]); Assert.AreEqual("span 3", _style["gridRowEnd"]);
        Assert.IsTrue(Apply(DrawingGrid.RowProperty, 0)); Assert.AreEqual("span 3", _style["gridRowEnd"]);
        Assert.IsFalse(Apply(DrawingGrid.ColumnSpanProperty, 0)); Assert.IsFalse(Apply(DrawingGrid.ColumnProperty, int.MaxValue));
        Assert.IsTrue(Apply(DrawingGrid.ColumnProperty, 3, grid: false)); Assert.IsFalse(_style.ContainsKey("gridColumnStart"));
        Assert.IsTrue(Apply(DrawingElement.IsVisibleProperty, false)); Assert.AreEqual("none", _style["display"]);
        Assert.IsTrue(Apply(DrawingElement.IsVisibleProperty, true)); Assert.AreEqual("grid", _style["display"]);
        Assert.IsTrue(Apply(DrawingTextBlock.TextProperty, "<b>literal</b>")); Assert.AreEqual("<b>literal</b>", _text);
        Assert.IsFalse(Apply(DrawingTextBlock.TextProperty, 3));
    }

    [TestMethod]
    public void FontAndCornerSlotsPreserveTypedGeometry()
    {
        Assert.IsTrue(Apply(DrawingElement.FontSizeProperty, 18d)); Assert.AreEqual("18px", _style["fontSize"]);
        Assert.IsFalse(Apply(DrawingElement.FontSizeProperty, 0d));
        Assert.IsTrue(Apply(DrawingElement.CornerRadiusProperty, new CornerRadius(2, 3, 4, 5)));
        Assert.AreEqual("2px 3px 4px 5px / 2px 3px 4px 5px", _style["borderRadius"]);
        Assert.IsFalse(Apply(DrawingElement.CornerRadiusProperty, "6px"));
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedTypedSlotUpdatesRemainBounded()
    {
        var before = GC.GetAllocatedBytesForCurrentThread(); var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 10000; i++)
        {
            Assert.IsTrue(Apply(DrawingElement.WidthProperty, (double)(100 + i % 100)));
            Assert.IsTrue(Apply(DrawingContentPresenter.PaddingProperty, new Thickness(i % 12)));
            Assert.IsTrue(Apply(DrawingGrid.ColumnProperty, i % 4));
        }
        watch.Stop(); var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsLessThan(3000d, watch.Elapsed.TotalMilliseconds); Assert.IsLessThan(64L * 1024 * 1024, allocated);
        Assert.AreEqual(3, _style.Count);
        Console.WriteLine($"10,000 typed DOM layout updates: {watch.Elapsed.TotalMilliseconds:F2}ms, {allocated}B; managed slot budget, not browser/Gallery acceptance.");
    }
}
