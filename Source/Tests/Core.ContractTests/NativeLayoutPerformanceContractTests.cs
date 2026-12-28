namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class NativeLayoutPerformanceContractTests
{
    private sealed class Probe : Panel
    {
        public int Measures, Arranges;
        public bool InvalidateInMeasure, InvalidateInArrange, FailMeasure, FailArrange;
        protected override Size MeasureOverride(Size constraint)
        {
            Measures++;
            if (FailMeasure) { FailMeasure = false; throw new InvalidOperationException("measure"); }
            if (InvalidateInMeasure) { InvalidateInMeasure = false; InvalidateMeasure(); }
            return new Size(40, 20);
        }
        protected override void ArrangeOverride(Size size)
        {
            Arranges++;
            if (FailArrange) { FailArrange = false; throw new InvalidOperationException("arrange"); }
            if (InvalidateInArrange) { InvalidateInArrange = false; InvalidateArrange(); }
        }
    }
    [TestMethod]
    public void WindowAllocationBatchNeverArrangesWithMixedOrientationDimensions()
    {
        TestAppContext.EnsureInitialized();
        using var content = new Probe();
        using var window = new Window { Content = content, ClientWidth = 400, ClientHeight = 600 };
        var arranged = content.Arranges;
        var layout = (System.ComponentModel.ISupportInitialize)window;
        layout.BeginInit();
        try
        {
            window.ClientWidth = 700;
            window.TitleBarHeight = 32;
            window.ClientHeight = 300;
            Assert.AreEqual(arranged, content.Arranges);
        }
        finally { layout.EndInit(); }
        Assert.AreEqual(arranged + 1, content.Arranges);
        Assert.AreEqual(new Size(700, 300), content.LayoutRect.Size);
    }
    [TestMethod]
    public void SameConstraintReusesNativeMeasurementAndInitializationBatchesLayout()
    {
        TestAppContext.EnsureInitialized(); using var view = new Probe();
        view.Measure(100, 50); var measured = view.Measures;
        view.Measure(100, 50); Assert.AreEqual(measured, view.Measures);
        view.Measure(101, 50); Assert.AreEqual(measured + 1, view.Measures);
        measured = view.Measures;
        view.BeginInit(); view.BeginInit();
        view.Width = 70; view.Height = 30; view.Margin = new Thickness(2);
        Assert.AreEqual(measured, view.Measures);
        view.EndInit(); Assert.AreEqual(measured, view.Measures);
        view.EndInit(); Assert.AreEqual(measured + 1, view.Measures);
        Assert.ThrowsExactly<InvalidOperationException>(view.EndInit);
    }
    [TestMethod]
    public void NativeCallbackInvalidationsAndFailedPassesDoNotValidateStaleResults()
    {
        TestAppContext.EnsureInitialized(); using var view = new Probe();
        view.InvalidateInMeasure = true;
        view.Measure(100, 50); var measured = view.Measures;
        view.Measure(100, 50); Assert.AreEqual(measured + 1, view.Measures);
        var slot = new Rect(0, 0, 100, 50);
        view.InvalidateInArrange = true;
        view.Arrange(slot); var arranged = view.Arranges;
        view.Arrange(slot); Assert.AreEqual(arranged + 1, view.Arranges);
        view.FailMeasure = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => view.Measure(110, 50));
        measured = view.Measures; view.Measure(110, 50); Assert.AreEqual(measured + 1, view.Measures);
        view.FailArrange = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => view.Arrange(slot));
        arranged = view.Arranges; view.Arrange(slot); Assert.AreEqual(arranged + 1, view.Arranges);
    }

    [TestMethod]
    public void AttachedInitializationDefersAncestorLayoutInsteadOfArrangingTheChildAsARoot()
    {
        TestAppContext.EnsureInitialized(); using var root = new Probe(); using var child = new Panel();
        root.Children.Add(child); var measured = root.Measures;
        child.BeginInit(); child.Width = 80; child.Height = 25;
        Assert.AreEqual(measured, root.Measures);
        child.EndInit(); Assert.AreEqual(measured + 1, root.Measures);
    }
}
