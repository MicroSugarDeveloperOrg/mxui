using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class DrawingCascadeInheritedReadWorkTests
{
    private sealed class ReadButton : DrawingButton
    {
        internal int ParentReads;
        protected override BindableObject? GetInheritedParent() { ParentReads++; return base.GetInheritedParent(); }
    }
    private static IDisposable Attach(ReadButton target) => new DrawingStyleSheet([
        new DrawingStyleRule(DrawingStyleSelector.Any, [
            new DrawingStyleSetter(DrawingButton.ForegroundProperty, new DrawingStyleResourceReference("ink"))])]).Attach(target);

    [TestMethod]
    public void ResourceRefreshReusesInheritedReadsOnlyUntilTheSynchronousPassEnds()
    {
        using var parent = new DrawingPanel { Theme = null, IsEnabled = true };
        using var target = new ReadButton { Theme = null };
        parent.Children.Add(target); target.Resources["ink"] = new SolidColorBrush(Color.FromRgb(255, 0, 0));
        using var lease = Attach(target);
        var reads = 0; var calls = 0;
        System.ComponentModel.PropertyChangedEventHandler observe = (_, args) =>
        {
            if (args.PropertyName != nameof(DrawingButton.Foreground)) return;
            calls++; var start = target.ParentReads;
            for (var i = 0; i < 80; i++) Assert.IsTrue(target.IsEnabled);
            reads = target.ParentReads - start;
        };
        target.PropertyChanged += observe;
        try { target.Resources["ink"] = new SolidColorBrush(Color.FromRgb(0, 0, 255)); }
        finally { target.PropertyChanged -= observe; }
        Assert.AreEqual(1, calls);
        Assert.IsLessThanOrEqualTo(2, reads, "A synchronous style callback must not walk the same inheritance path 80 times.");
        Assert.IsNull(BindableInheritedReadScope.Current);
        parent.IsEnabled = false; Assert.IsFalse(target.IsEnabled);
    }

    [TestMethod]
    public void ReentrantValueAndParentChangesRemainVisibleWithinARefresh()
    {
        using var first = new DrawingPanel { Theme = null, IsEnabled = true };
        using var second = new DrawingPanel { Theme = null, IsEnabled = true };
        using var target = new ReadButton { Theme = null };
        first.Children.Add(target); target.Resources["ink"] = new SolidColorBrush(Color.FromRgb(255, 0, 0));
        using var lease = Attach(target);
        var exercised = false;
        target.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(DrawingButton.Foreground) || exercised) return;
            exercised = true;
            Assert.IsTrue(target.IsEnabled); Assert.IsTrue(target.IsEnabled);
            first.IsEnabled = false; Assert.IsFalse(target.IsEnabled); Assert.IsFalse(target.IsEnabled);
            first.Children.Remove(target); second.Children.Add(target);
            Assert.IsTrue(target.IsEnabled); Assert.IsTrue(target.IsEnabled);
        };
        target.Resources["ink"] = new SolidColorBrush(Color.FromRgb(0, 0, 255));
        Assert.AreSame(second, target.LogicalParent); Assert.IsTrue(target.IsEnabled);
        Assert.IsNull(BindableInheritedReadScope.Current);
    }

    [TestMethod]
    public void WideReadPassesPreserveInvalidationAcrossTheFallbackBoundary()
    {
        using var parent = new DrawingPanel { Theme = null, IsEnabled = true };
        var children = Enumerable.Range(0, 80).Select(_ => new ReadButton { Theme = null }).ToArray();
        foreach (var child in children) parent.Children.Add(child);
        var reads = new BindableInheritedReadScope();
        using (reads.Enter())
        {
            foreach (var child in children) Assert.IsTrue(child.IsEnabled);
            Assert.IsGreaterThan(32, reads.Count);
            foreach (var child in children) Assert.IsTrue(child.IsEnabled);
            parent.IsEnabled = false;
            foreach (var child in children) Assert.IsFalse(child.IsEnabled);
        }
        Assert.AreEqual(0, reads.Count);
        using (reads.Enter()) { parent.IsEnabled = true; Assert.IsTrue(children[0].IsEnabled); }
        Assert.AreEqual(0, reads.Count);
        foreach (var child in children) child.Dispose();
    }

    [TestMethod]
    public void BroadCallbacksEvictShortReadEntriesWithoutHidingChanges()
    {
        using var parent = new DrawingPanel { Theme = null, IsEnabled = true };
        using var other = new DrawingPanel { Theme = null, IsEnabled = false };
        using var target = new ReadButton { Theme = null };
        var children = Enumerable.Range(0, 512).Select(_ => new ReadButton { Theme = null }).ToArray();
        for (var index = 0; index < children.Length; index++)
            (index % 2 == 0 ? parent : other).Children.Add(children[index]);
        parent.Children.Add(target); target.Resources["ink"] = new SolidColorBrush(Color.FromRgb(255, 0, 0));
        using var lease = Attach(target); var exercised = false;
        target.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(DrawingButton.Foreground) || exercised) return;
            exercised = true;
            for (var index = 0; index < children.Length; index++) Assert.AreEqual(index % 2 == 0, children[index].IsEnabled);
            Assert.IsNotNull(BindableInheritedReadScope.Current);
            Assert.IsLessThanOrEqualTo(128, BindableInheritedReadScope.Current.Count);
            parent.IsEnabled = false; other.IsEnabled = true;
            for (var index = 0; index < children.Length; index++) Assert.AreEqual(index % 2 != 0, children[index].IsEnabled);
            Assert.IsLessThanOrEqualTo(128, BindableInheritedReadScope.Current.Count);
        };
        target.Resources["ink"] = new SolidColorBrush(Color.FromRgb(0, 0, 255));
        Assert.IsTrue(exercised); Assert.IsNull(BindableInheritedReadScope.Current);
        foreach (var child in children) child.Dispose();
    }

    [TestMethod]
    public void FailingCallbacksReleaseReadStateAndLaterUpdatesRecover()
    {
        using var parent = new DrawingPanel { Theme = null, IsEnabled = true };
        using var target = new ReadButton { Theme = null };
        parent.Children.Add(target); target.Resources["ink"] = new SolidColorBrush(Color.FromRgb(255, 0, 0));
        using var lease = Attach(target);
        void Fail(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(DrawingButton.Foreground))
            { _ = target.IsEnabled; throw new InvalidOperationException("style callback failure"); }
        }
        target.PropertyChanged += Fail;
        Assert.Throws<InvalidOperationException>(() => target.Resources["ink"] = new SolidColorBrush(Color.FromRgb(0, 0, 255)));
        Assert.IsNull(BindableInheritedReadScope.Current);
        target.PropertyChanged -= Fail; parent.IsEnabled = false;
        target.Resources["ink"] = new SolidColorBrush(Color.FromRgb(0, 128, 0));
        Assert.IsFalse(target.IsEnabled); Assert.AreEqual(Color.FromRgb(0, 128, 0), ((SolidColorBrush)target.Foreground!).Color);
    }
}
