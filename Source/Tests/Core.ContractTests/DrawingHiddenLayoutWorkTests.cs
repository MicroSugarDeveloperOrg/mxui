using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingHiddenLayoutWorkTests
{
    private sealed class LayoutProbe : DrawingElement, IDrawingElement
    {
        internal int Updates;
        void IDrawingElement.UpdateLayout() { Updates++; base.UpdateLayout(); }
        protected override Size MeasureOverride(Size constraint) => new(30, 20);
    }

    [TestMethod]
    public void HiddenTemplatePartsDoNotKeepTheVisibleSubtreeDirty()
    {
        using var root = new DrawingStack();
        using var visible = new LayoutProbe();
        using var hidden = new LayoutProbe { IsVisible = false, Height = 35 };
        root.Children.Add(visible); root.Children.Add(hidden);
        root.Measure(200, 100); root.Arrange(new Rect(0, 0, 200, 100)); root.UpdateLayout();
        var updates = visible.Updates;
        for (var frame = 0; frame < 50; frame++) root.UpdateLayout();
        Assert.AreEqual(updates, visible.Updates, "An unarranged hidden sibling must not force clean siblings to be visited each frame.");
        Assert.AreEqual(0, hidden.Updates);
        hidden.Height = 45; root.UpdateLayout();
        updates = visible.Updates;
        for (var frame = 0; frame < 50; frame++) root.UpdateLayout();
        Assert.AreEqual(updates, visible.Updates);
        hidden.IsVisible = true; root.UpdateLayout();
        Assert.IsTrue(hidden.Updates > 0);
        Assert.AreEqual(45d, hidden.LayoutRect.Height, "Hidden mutations are retained and measured on reveal.");
        Assert.AreEqual(20d, hidden.LayoutRect.Y);
        hidden.IsVisible = false; root.UpdateLayout();
        hidden.Height = 55; hidden.IsVisible = true; root.UpdateLayout();
        Assert.AreEqual(55d, hidden.LayoutRect.Height);
    }

    [TestMethod]
    public void HiddenRootRetainsPendingLayoutUntilItIsShown()
    {
        using var root = new DrawingStack(); using var child = new LayoutProbe();
        root.Children.Add(child); root.Measure(200, 100); root.Arrange(new Rect(0, 0, 200, 100)); root.UpdateLayout();
        root.IsVisible = false; child.Height = 40;
        var updates = child.Updates;
        root.UpdateLayout(); Assert.AreEqual(updates, child.Updates);
        root.IsVisible = true; root.UpdateLayout();
        Assert.AreEqual(40d, child.LayoutRect.Height);
    }
}
