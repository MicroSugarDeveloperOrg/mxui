using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStyleFastPathContractTests
{
    private sealed class StatePanel : DrawingPanel
    {
        public bool Active;
        protected override IEnumerable<string> GetStyleStates()
            => Active ? new[] { "active" } : Array.Empty<string>();
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(63)]
    [DataRow(64)]
    [DataRow(65)]
    [DataRow(128)]
    public void SmallMaskAndLargeSheetPathsPreserveMatchingAndWithdrawal(int count)
    {
        using var panel = new StatePanel { Theme = null };
        var rules = Enumerable.Range(0, count).Select(index => new DrawingStyleRule(
            index % 2 == 0 ? DrawingStyleSelector.ForState("active") : DrawingStyleSelector.Any,
            [new DrawingStyleSetter(DrawingElement.WidthProperty, (double)index + 1)], useSelectorSpecificity: false)).ToArray();
        using var sheet = new DrawingStyleSheet(rules).Attach(panel);
        Assert.AreEqual(count == 1 ? double.NaN : count / 2 * 2, panel.Width);
        panel.Active = true; panel.InvalidateVisual();
        Assert.AreEqual((double)count, panel.Width);
        panel.Active = false; panel.InvalidateVisual();
        Assert.AreEqual(count == 1 ? double.NaN : count / 2 * 2, panel.Width, "Retained rank buffers must clear inactive rules.");
        sheet.Dispose(); Assert.IsTrue(double.IsNaN(panel.Width));
    }

    [TestMethod]
    public void SingleThemePassCanAttachAnotherSheetReentrantlyAndReturnToSinglePath()
    {
        using var panel = new StatePanel { Theme = null };
        using var first = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any, [new DrawingStyleSetter(DrawingElement.WidthProperty, 10d)]),
            new DrawingStyleRule(DrawingStyleSelector.ForState("active"), [new DrawingStyleSetter(DrawingElement.WidthProperty, 30d)])]).Attach(panel);
        IDisposable? second = null;
        panel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DrawingElement.Width) && panel.Width == 30d && second is null)
                second = new DrawingStyleSheet([
                    new DrawingStyleRule(DrawingStyleSelector.ForState("active"), [new DrawingStyleSetter(DrawingElement.WidthProperty, 40d)])]).Attach(panel);
        };
        try
        {
            panel.Active = true; panel.InvalidateVisual(); Assert.AreEqual(40d, panel.Width);
            second!.Dispose(); Assert.AreEqual(30d, panel.Width);
            panel.Active = false; panel.InvalidateVisual(); Assert.AreEqual(10d, panel.Width);
            panel.Active = true; panel.InvalidateVisual(); Assert.AreEqual(30d, panel.Width);
        }
        finally { second?.Dispose(); }
    }
}
