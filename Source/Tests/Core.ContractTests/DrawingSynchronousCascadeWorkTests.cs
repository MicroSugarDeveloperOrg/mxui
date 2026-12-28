using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public sealed class DrawingSynchronousCascadeWorkTests
{
    [TestMethod]
    public void SynchronousValidationWithdrawsOnlyItsAlreadyCoveredCascade()
    {
        using var target = new DrawingButton { Theme = null };
        var refreshes = 0;
        var previous = RenderPerformanceDiagnostics.Sink;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Styles.Cascade.Refresh") refreshes++; };
        try
        {
            using var transaction = DrawingStyles.BeginUpdate();
            using var lease = new DrawingStyleSheet([new(DrawingStyleSelector.Any,
                [new DrawingStyleSetter(DrawingElement.WidthProperty, 73d)])]).AttachScope(target);
            DrawingStyleCascade.For(target).FlushThemeAttachment();
            Assert.AreEqual(73d, target.Width);
            DrawingStyleUpdateBatch.FlushPending();
            Assert.AreEqual(1, refreshes, "The validated target must not evaluate the same queued inputs twice.");
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; }
    }

    [TestMethod]
    public void ReentrantClassAndResourceChangesStillSettleAfterSynchronousValidation()
    {
        using var target = new DrawingButton { Theme = null };
        target.Resources["width"] = 81d;
        var changed = false;
        target.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(target.Width) && !changed)
            { changed = true; target.StyleClasses.Add("wide"); target.Resources["width"] = 95d; }
        };
        using var transaction = DrawingStyles.BeginUpdate();
        using var lease = new DrawingStyleSheet([
            new(DrawingStyleSelector.Any, [new DrawingStyleSetter(DrawingElement.WidthProperty, 73d)]),
            new(DrawingStyleSelector.ForClass("wide"), [new DrawingStyleSetter(DrawingElement.WidthProperty,
                new DrawingStyleResourceReference("width"))])]).AttachScope(target);
        DrawingStyleCascade.For(target).FlushThemeAttachment();
        DrawingStyleUpdateBatch.FlushPending();
        Assert.AreEqual(95d, target.Width);
        target.Resources["width"] = 101d;
        DrawingStyleUpdateBatch.FlushPending();
        Assert.AreEqual(101d, target.Width);
    }

    [TestMethod]
    public void AncestorMarkerKeepsPublicNotificationsAndLaterClassChangesLive()
    {
        using var root = new DrawingPanel { Theme = null };
        using var child = new DrawingButton { Theme = null }; root.Children.Add(child);
        var publicNotifications = 0;
        root.StyleChanged += (_, _) => publicNotifications++;
        using var lease = new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingButton>().DescendantOf(DrawingStyleSelector.ForClass("wide")),
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 95d)])]).AttachScope(root);
        root.OnAncestryChanged();
        Assert.IsGreaterThan(0, publicNotifications);
        root.StyleClasses.Add("wide"); Assert.AreEqual(95d, child.Width);
        root.StyleClasses.Remove("wide"); Assert.IsTrue(double.IsNaN(child.Width));
        root.StyleClasses.Add("wide"); Assert.AreEqual(95d, child.Width);
        lease.Dispose(); root.StyleClasses.Remove("wide"); Assert.IsTrue(double.IsNaN(child.Width));
    }

    [TestMethod]
    public void RepeatedMountLookupReusesItsObservedScopeButReplacementRemainsLive()
    {
        using var root = new DrawingPanel { Theme = null };
        root.Resources[typeof(DrawingButton)] = Theme(73d);
        using var child = new DrawingButton(); root.Children.Add(child);
        Assert.AreEqual(73d, child.Width);
        var previous = RenderPerformanceDiagnostics.Sink; var lookups = 0; var subscriptions = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) =>
        { if (stage == "Styles.Theme.Lookup") lookups++; if (stage == "Resources.Subscribe.Theme") subscriptions++; };
        try
        {
            using (DrawingStyles.BeginUpdate())
                for (var pass = 0; pass < 100; pass++) child.RefreshControlTheme(resourceAncestryChanged: true);
            Assert.AreEqual(0, lookups); Assert.AreEqual(0, subscriptions);
            root.Resources[typeof(DrawingButton)] = Theme(95d);
            Assert.AreEqual(95d, child.Width); Assert.IsGreaterThan(0, lookups);
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; }

        static DrawingControlTheme Theme(double width) => new(typeof(DrawingButton), new DrawingStyleSheet([
            new(DrawingStyleSelector.Any, [new DrawingStyleSetter(DrawingElement.WidthProperty, width)])]));
    }
}
