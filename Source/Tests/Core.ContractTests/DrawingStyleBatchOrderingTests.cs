using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleBatchOrderingTests
{
    [TestMethod]
    public void DeferredContentAndItsInputChangesSettleBeforeStyledValues()
    {
        using var root = new DrawingPanel { Theme = null };
        using var button = new DrawingButton { Theme = null };
        using var presenter = new DrawingContentPresenter { Theme = null, Content = "data" };
        root.Children.Add(button);
        using var sheet = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForClass("active").And(DrawingStyleSelector.Not(DrawingStyleSelector.ForState("disabled"))),
                [new(DrawingElement.WidthProperty, 20d)]),
            new(DrawingStyleSelector.ForClass("active").And(DrawingStyleSelector.ForState("disabled")),
                [new(DrawingElement.WidthProperty, 30d)])]).Attach(button);
        var widths = new List<double>();
        button.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(DrawingElement.Width)) widths.Add(button.Width); };
        var created = 0;
        root.DataTemplates.Add(new DrawingDataTemplate(_ =>
        {
            created++;
            button.IsEnabled = false;
            return new DrawingTextBlock { Theme = null, Text = "generated" };
        }, typeof(string)));
        using (DrawingStyles.BeginUpdate())
        {
            button.StyleClasses.Add("active");
            root.Children.Add(presenter);
            Assert.AreEqual(0, created, "Template work should remain inside the framework transaction.");
        }
        Assert.AreEqual(1, created);
        Assert.AreEqual(30d, button.Width);
        Assert.AreEqual("generated", ((DrawingTextBlock)presenter.PresentedContent!).Text);
        CollectionAssert.AreEqual(new[] { 30d }, widths,
            "A queued cascade must wait for content callbacks and their queued input states.");
        button.IsEnabled = true;
        Assert.AreEqual(20d, button.Width, "Ordinary updates outside a transaction remain synchronous.");
    }

    [TestMethod]
    public void LaterInputWavesPreserveResourceUpdatesAndWithdrawOldContributions()
    {
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null };
        using var button = new DrawingButton { Theme = null };
        first.Children.Add(button);
        first.Resources["width"] = 20d;
        second.Resources["width"] = 30d;
        using var sheet = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForClass("active"),
                [new(DrawingElement.WidthProperty, new DrawingStyleResourceReference("width"))])]).Attach(button);
        var widths = new List<double>();
        button.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(DrawingElement.Width)) widths.Add(button.Width); };
        using (DrawingStyles.BeginUpdate())
        {
            button.StyleClasses.Add("active");
            // An extension's deferred publisher may introduce another publisher.
            // It must use the same convergence rules as built-in presenters.
            DrawingStyleUpdateBatch.Defer(new object(), () =>
                DrawingStyleUpdateBatch.Defer(new object(), () =>
                    DrawingTree.MoveVisual(button, second.Children, 0)));
        }
        Assert.AreSame(second, button.LogicalParent);
        CollectionAssert.AreEqual(new[] { 30d }, widths);
        first.Resources["width"] = 40d;
        Assert.AreEqual(30d, button.Width);
        second.Resources["width"] = 50d;
        Assert.AreEqual(50d, button.Width);
        button.StyleClasses.Remove("active");
        Assert.IsTrue(double.IsNaN(button.Width));
    }

    [TestMethod]
    public void FailingInputPublisherStillSettlesLaterWorkAndReleasesItsBatch()
    {
        using var button = new DrawingButton { Theme = null };
        using var sheet = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForClass("active"), [new(DrawingElement.WidthProperty, 20d)])]).Attach(button);
        var widths = new List<double>();
        button.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(DrawingElement.Width)) widths.Add(button.Width); };
        Assert.Throws<Exception>(() =>
        {
            using var update = DrawingStyles.BeginUpdate();
            button.StyleClasses.Add("active");
            DrawingStyleUpdateBatch.Defer(new object(), () =>
            {
                DrawingStyleUpdateBatch.Defer(new object(), () => button.StyleClasses.Remove("active"));
                throw new InvalidOperationException("publisher failure");
            });
        });
        Assert.AreEqual(0, widths.Count, "A failing publisher must not expose obsolete intermediate contributions.");
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
        Assert.IsNull(BindableInheritedReadScope.Current);
        button.StyleClasses.Add("active");
        Assert.AreEqual(20d, button.Width);
    }

    [TestMethod]
    public void StyledValueCallbackCanPublishAnotherInputWave()
    {
        using var root = new DrawingPanel { Theme = null };
        using var button = new DrawingButton { Theme = null };
        root.Children.Add(button);
        root.Resources["width"] = 20d;
        using var sheet = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForClass("active"),
                [new(DrawingElement.WidthProperty, new DrawingStyleResourceReference("width"))])]).Attach(button);
        button.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DrawingElement.Width) && button.Width == 20d)
                DrawingStyleUpdateBatch.Defer(new object(), () => root.Resources["width"] = 30d);
        };
        using (DrawingStyles.BeginUpdate()) button.StyleClasses.Add("active");
        Assert.AreEqual(30d, button.Width, "A value callback's new inputs still require another live cascade.");
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }
}
