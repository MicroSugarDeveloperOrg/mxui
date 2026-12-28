using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DrawingCascadeDeferredRankTests
{
    [TestCategory("Performance")]
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UnmatchedSheetAttachmentDoesNotAllocateDenseRanks(bool combined)
    {
        using var target = new DrawingButton { Theme = null };
        using var other = combined ? new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any, [new(DrawingElement.WidthProperty, 21d)])]).Attach(target) : null;
        static DrawingStyleSheet Sheet(int count) => new(Enumerable.Range(0, count).Select(_ =>
            new DrawingStyleRule(DrawingStyleSelector.ForClass("inactive"), [new(DrawingButton.ContentProperty, "unused")])));
        long Measure(DrawingStyleSheet sheet)
        {
            using (sheet.Attach(target)) { }
            var before = GC.GetAllocatedBytesForCurrentThread();
            using (sheet.Attach(target)) { }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        var small = Measure(Sheet(512)); var large = Measure(Sheet(8192));
        // Matching masks and owner-validation bits may grow with the sheet.
        // An unmatched sheet must not also allocate eight bytes per rule for ranks.
        var budget = (8192 - 512) * 3L + 16_384;
        Assert.IsTrue(large - small <= budget,
            $"Combined={combined}: unmatched sheet growth allocated {large - small:N0} bytes; budget {budget:N0}.");
        Assert.IsNull(target.Content);
    }

    [TestMethod]
    public void MembershipReplacementWithNoMatchesWithdrawsPreviouslyAppliedSetters()
    {
        using var parent = new DrawingPanel { Theme = null };
        using var target = new DrawingButton { Theme = null };
        parent.Children.Add(target);
        target.Resources["caption"] = "first";
        target.StyleClasses.Add("active");
        using var lease = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForClass("active"), [
                new(DrawingButton.ContentProperty, new DrawingStyleResourceReference("caption"))])]).Attach(target);
        Assert.AreEqual("first", target.Content);
        IDisposable? extra = null;
        using (DrawingStyles.BeginUpdate())
        {
            target.StyleClasses.Remove("active");
            extra = new DrawingStyleSheet([
                new DrawingStyleRule(DrawingStyleSelector.ForClass("never"), [new(DrawingElement.WidthProperty, 30d)])]).Attach(target);
        }
        using (extra)
        {
            Assert.IsNull(target.Content, "A new combined workspace has no ranks but must withdraw the old contribution.");
            target.Resources["caption"] = "latest";
            target.StyleClasses.Add("active");
            Assert.AreEqual("latest", target.Content);
            using (DrawingStyles.BeginUpdate())
            {
                target.StyleClasses.Remove("active");
                extra!.Dispose();
            }
            Assert.IsNull(target.Content, "Returning to the single-sheet path must also withdraw old contributions.");
            parent.Children.Remove(target);
            parent.Children.Add(target);
            target.StyleClasses.Add("active");
            Assert.AreEqual("latest", target.Content);
            target.Content = "local";
            lease.Dispose();
            Assert.AreEqual("local", target.Content);
            target.ClearValue(DrawingButton.ContentProperty);
            Assert.IsNull(target.Content);
        }
    }
}
