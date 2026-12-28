using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleResourceSharingTests
{
    [TestMethod]
    public void ThemeChangesDoNotRematchSheetsWithOnlyStaticFrameworkInputs()
    {
        using var parent = new DrawingPanel { Theme = null, ThemeVariant = "light" };
        var targets = Enumerable.Range(0, 100).Select(_ => new DrawingButton { Theme = null }).ToArray();
        foreach (var target in targets) parent.Children.Add(target);
        using var lease = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.OfType<DrawingButton>(), [
                new DrawingStyleSetter(DrawingElement.WidthProperty, 72d),
                new DrawingStyleSetter(DrawingElement.OpacityProperty, .5)])]).AttachScope(parent);
        var cascades = 0; var thread = Environment.CurrentManagedThreadId;
        using var timing = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Styles.Cascade.Refresh") cascades++; });
        parent.ThemeVariant = "dark";
        Assert.AreEqual(0, cascades, "A variant notification cannot change a static sheet on built-in controls.");
        Assert.IsTrue(targets.All(target => target.Width == 72 && target.Opacity == .5 && target.ThemeVariant == "dark"));
        // Other inputs still activate ordinary matching and public style withdrawal.
        lease.Dispose();
        Assert.IsTrue(targets.All(target => double.IsNaN(target.Width) && target.Opacity == 1));
    }
    [TestMethod]
    public void ConstructionBatchObservesTheFinalResourceChainOnceForAllSheets()
    {
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null };
        using var target = new DrawingButton { Theme = null };
        first.Resources["measure"] = 17d; second.Resources["measure"] = 23d;
        first.Children.Add(target);
        var rewires = 0; var thread = Environment.CurrentManagedThreadId;
        using var timing = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Resources.Subscribe.Style") rewires++; });
        IDisposable width, height;
        using (DrawingStyles.BeginUpdate())
        {
            width = MeasureSheet().Attach(target);
            using (DrawingStyles.BeginUpdate()) height = MeasureSheet(true).Attach(target);
            DrawingTree.MoveVisual(target, second.Children, 0);
            second.Resources["measure"] = 29d;
        }
        using (width) using (height)
        {
            Assert.AreEqual(1, rewires, "Registration and ancestry changes share the final lookup observer.");
            Assert.AreEqual(29d, target.Width); Assert.AreEqual(29d, target.Height);
            first.Resources["measure"] = 31d; Assert.AreEqual(29d, target.Width);
            second.Resources["measure"] = 37d; Assert.AreEqual(37d, target.Width); Assert.AreEqual(37d, target.Height);
        }
        Assert.IsTrue(double.IsNaN(target.Width)); Assert.IsTrue(double.IsNaN(target.Height));
    }

    [TestMethod]
    public void DeferredResourceObserverIsLiveBeforeTheFirstSetterCallback()
    {
        using var target = new DrawingButton { Theme = null };
        target.Resources["measure"] = 17d;
        target.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(target.Width) && target.Width == 17d) target.Resources["measure"] = 23d; };
        IDisposable lease;
        using (DrawingStyles.BeginUpdate()) lease = MeasureSheet().Attach(target);
        using (lease)
        {
            Assert.AreEqual(23d, target.Width, "Reentrant resource writes must settle in the same transaction.");
            target.Resources["measure"] = 29d; Assert.AreEqual(29d, target.Width);
        }
    }

    private static DrawingStyleSheet MeasureSheet(bool height = false) => new([
        new DrawingStyleRule(DrawingStyleSelector.Any, [new DrawingStyleSetter(
            height ? DrawingElement.HeightProperty : DrawingElement.WidthProperty, new DrawingStyleResourceReference("measure"))])]);

    [TestMethod]
    public void MultipleSheetsShareResourceNotificationsAndRetireIndependently()
    {
        using var parent = new DrawingPanel { Theme = null };
        using var target = new DrawingButton { Theme = null };
        parent.Resources["measure"] = 17d; parent.Children.Add(target);
        using var width = MeasureSheet().Attach(target);
        using var height = MeasureSheet(true).Attach(target);
        using var plain = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any, [new DrawingStyleSetter(DrawingElement.OpacityProperty, .5)])]).Attach(target);
        var cascades = 0; var rewires = 0; var thread = Environment.CurrentManagedThreadId;
        using var timing = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.ThreadId != thread) return;
            if (sample.Stage == "Styles.Cascade.Refresh") cascades++;
            if (sample.Stage == "Resources.Subscribe.Style") rewires++;
        });
        parent.Resources["measure"] = 23d;
        Assert.AreEqual(23d, target.Width); Assert.AreEqual(23d, target.Height);
        Assert.AreEqual(1, cascades, "One dictionary change must refresh the target once, regardless of the number of resource sheets.");
        target.OnAncestryChanged();
        Assert.AreEqual(1, rewires, "The target's unchanged resource ancestry is checked once for all sheets.");
        width.Dispose(); Assert.IsTrue(double.IsNaN(target.Width));
        parent.Resources["measure"] = 29d; Assert.AreEqual(29d, target.Height);
        height.Dispose(); cascades = 0;
        parent.Resources["measure"] = 31d;
        Assert.AreEqual(0, cascades); Assert.AreEqual(.5, target.Opacity);
        using var replacement = MeasureSheet().Attach(target);
        Assert.AreEqual(31d, target.Width);
        parent.Resources["measure"] = 37d; Assert.AreEqual(37d, target.Width);
    }

    [TestMethod]
    public void SharedObserversFollowCurrentAncestryKeysAndTheme()
    {
        using var oldParent = new DrawingPanel { Theme = null };
        using var newParent = new DrawingPanel { Theme = null };
        using var target = new DrawingButton { Theme = null, ThemeVariant = "light" };
        oldParent.Resources["measure"] = 13d; newParent.Resources["measure"] = 19d;
        newParent.Resources.ThemeDictionaries["dark"] = new DrawingResourceDictionary { ["measure"] = 41d };
        oldParent.Children.Add(target);
        using var width = MeasureSheet().Attach(target); using var height = MeasureSheet(true).Attach(target);
        DrawingTree.MoveVisual(target, newParent.Children, 0);
        Assert.AreEqual(19d, target.Width); Assert.AreEqual(19d, target.Height);
        var cascades = 0; var thread = Environment.CurrentManagedThreadId;
        using var timing = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Styles.Cascade.Refresh") cascades++; });
        oldParent.Resources["measure"] = 27d;
        newParent.Resources["unrelated"] = 53d;
        newParent.Resources.ThemeDictionaries["dark"]["measure"] = 43d;
        Assert.AreEqual(0, cascades); Assert.AreEqual(19d, target.Width);
        target.ThemeVariant = "dark";
        Assert.AreEqual(43d, target.Width); Assert.AreEqual(43d, target.Height);
        newParent.Resources.ThemeDictionaries["dark"]["measure"] = 47d;
        Assert.AreEqual(47d, target.Width); Assert.AreEqual(47d, target.Height);
    }

    [TestMethod]
    public void ReentrantResourceUpdateCanRetireAnotherSheet()
    {
        using var target = new DrawingButton { Theme = null };
        target.Resources["measure"] = 11d;
        using var width = MeasureSheet().Attach(target); using var height = MeasureSheet(true).Attach(target);
        target.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(target.Width) && target.Width == 23d) height.Dispose(); };
        target.Resources["measure"] = 23d;
        Assert.AreEqual(23d, target.Width); Assert.IsTrue(double.IsNaN(target.Height));
        target.Resources["measure"] = 29d;
        Assert.AreEqual(29d, target.Width); Assert.IsTrue(double.IsNaN(target.Height));
        width.Dispose(); target.Resources["measure"] = 31d;
        Assert.IsTrue(double.IsNaN(target.Width));
    }

    [TestMethod]
    public void SharedResourceObserversDoNotRetainAnUnreferencedTarget()
    {
        using var root = new DrawingPanel { Theme = null };
        root.Resources["measure"] = 17d;
        var weak = AttachAndRemove(root);
        for (var attempt = 0; attempt < 3 && weak.IsAlive; attempt++)
        { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive);
        root.Resources["measure"] = 23d;
        GC.KeepAlive(root);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference AttachAndRemove(DrawingPanel root)
    {
        var target = new DrawingButton { Theme = null };
        root.Children.Add(target);
        var width = MeasureSheet().Attach(target); var height = MeasureSheet(true).Attach(target);
        root.Children.Remove(target);
        GC.KeepAlive(width); GC.KeepAlive(height);
        return new(target);
    }
}
