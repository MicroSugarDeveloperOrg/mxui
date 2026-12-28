using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DrawingStyleDeferredSetterTests
{
    [TestMethod]
    public void FirstSetterActivationUsesCurrentVariablesResourcesAndAncestry()
    {
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        using var button = new DrawingButton { Theme = null };
        first.Resources["caption"] = "first";
        second.Resources["caption"] = "second";
        first.Children.Add(button);
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPanel>(), [],
                variables: [new("--caption", new DrawingStyleResourceReference("caption"))]),
            new DrawingStyleRule(DrawingStyleSelector.ForClass("active"), [
                new(DrawingButton.ContentProperty, new DrawingStyleVariableReference("--caption"))])]);
        using var lease = sheet.Attach(button);
        Assert.IsNull(button.Content);
        first.Resources["caption"] = "updated before activation";
        button.StyleClasses.Add("active");
        Assert.AreEqual("updated before activation", button.Content);
        button.StyleClasses.Remove("active");
        Assert.IsNull(button.Content);
        DrawingTree.MoveVisual(button, second.Children, 0);
        button.StyleClasses.Add("active");
        Assert.AreEqual("second", button.Content);
        button.Content = "local";
        second.Resources["caption"] = "latest";
        Assert.AreEqual("local", button.Content);
        button.ClearValue(DrawingButton.ContentProperty);
        Assert.AreEqual("latest", button.Content);
        lease.Dispose();
        second.Resources["caption"] = "detached";
        Assert.IsNull(button.Content);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void UnmatchedBroadSheetDoesNotPreallocateAllSetterState()
    {
        const int smallRules = 512, largeRules = 8192;
        using var target = new DrawingButton { Theme = null };
        static DrawingStyleSheet Sheet(int count) => new(Enumerable.Range(0, count).Select(index =>
            new DrawingStyleRule(DrawingStyleSelector.ForClass("not-active"), [
                new(DrawingButton.ContentProperty, index)])));
        var small = Sheet(smallRules); var large = Sheet(largeRules);
        long Measure(DrawingStyleSheet sheet)
        {
            using (sheet.Attach(target)) { } // Build immutable match plans before measuring attachment.
            var before = GC.GetAllocatedBytesForCurrentThread();
            using (sheet.Attach(target)) { }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        var smaller = Measure(small); var larger = Measure(large);
        // Allow matching/ranking scratch and fixed bookkeeping. Inactive setter
        // storage must not add two pointer arrays proportional to every rule.
        var budget = (largeRules - smallRules) * 12L + 16_384;
        Assert.IsTrue(larger - smaller <= budget,
            $"Unmatched sheet growth allocated {larger - smaller:N0} bytes; budget {budget:N0}.");
        Assert.IsNull(target.Content);
    }
}
