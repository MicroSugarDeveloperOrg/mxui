using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class AntDesignMenuSlotWorkTests
{
    private sealed class Part : DrawingElement
    {
        internal readonly List<Size> Measurements = new();
        protected override Size MeasureOverride(Size constraint)
        {
            Measurements.Add(constraint);
            return new(Math.Min(16, constraint.Width), Math.Min(16, constraint.Height));
        }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void InactiveMenuSlotsUseTheSameZeroConstraintForMeasureAndArrange(bool groupHeader)
    {
        var parts = Enumerable.Range(0, 5).Select(_ => new Part()).ToArray();
        var layout = new AntDesignMenuItemLayout();
        foreach (var part in parts) layout.Children.Add(part);
        using var item = new DrawingMenuItem { Theme = null, IsGroupHeader = groupHeader,
            Template = new DrawingControlTemplate(_ => layout) };
        item.ApplyTemplate();
        layout.Measure(400, 40); layout.Arrange(new(0, 0, 400, 40));
        foreach (var index in new[] { 0, 1, 3, 4 })
        {
            Assert.AreEqual(1, parts[index].Measurements.Count,
                "Inactive slots must not alternate unbounded measurement and zero arrangement.");
            Assert.AreEqual(Size.Zero, parts[index].Measurements[0]);
            Assert.AreEqual(Size.Zero, parts[index].DesiredSize);
            Assert.AreEqual(0d, parts[index].LayoutRect.Width);
        }
        Assert.AreEqual(1, parts[2].Measurements.Count);
        Assert.IsTrue(parts[2].LayoutRect.Width > 0);
        if (!groupHeader)
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.Icon = "icon";
            item.InputGesture = "Ctrl+K";
            // This fixture supplies slot probes rather than template bindings.
            layout.InvalidateMeasure();
            layout.Measure(400, 40); layout.Arrange(new(0, 0, 400, 40));
            foreach (var index in new[] { 0, 1, 3 }) Assert.IsTrue(parts[index].LayoutRect.Width > 0);
        }
    }
}