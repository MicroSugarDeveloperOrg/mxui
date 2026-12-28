using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleInputSourceTests
{
    private sealed class StatePanel : DrawingPanel
    {
        private bool _active;
        internal void SetActive(bool active) { _active = active; InvalidateVisual(); }
        protected override IEnumerable<string> GetStyleStates() => _active ? ["hover"] : [];
    }
    private sealed class StateOwner : DrawingTemplatedControl
    {
        private bool _active;
        internal void SetActive(bool active) { _active = active; InvalidateVisual(); }
        protected override IEnumerable<string> GetStyleStates() => _active ? ["hover"] : [];
    }
    private sealed class CustomStyleSource : DrawingPanel, IStyleable
    {
        private bool _active;
        public new event EventHandler? StyleChanged;
        internal void SetActive(bool active) { _active = active; StyleChanged?.Invoke(this, EventArgs.Empty); }
        protected override IEnumerable<string> GetStyleStates() => _active ? ["hover"] : [];
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void AncestorStateDoesNotRefreshAnUnrelatedTargetStateSession(bool combined)
    {
        using var parent = new StatePanel { Theme = null };
        using var target = new StatePanel { Theme = null };
        parent.Children.Add(target);
        var ancestorRule = new DrawingStyleRule(DrawingStyleSelector.Any.DescendantOf(DrawingStyleSelector.ForClass("active")),
            [new(DrawingElement.OpacityProperty, .5)]);
        var targetRule = new DrawingStyleRule(DrawingStyleSelector.ForState("hover"), [new(DrawingElement.WidthProperty, 30d)]);
        using var ancestor = new DrawingStyleSheet(combined ? [ancestorRule, targetRule] : [ancestorRule]).Attach(target);
        using var local = combined ? null : new DrawingStyleSheet([targetRule]).Attach(target);
        var cascades = 0;
        var inputs = 0;
        var publicChanges = 0;
        parent.StyleChanged += (_, _) => publicChanges++;
        var thread = Environment.CurrentManagedThreadId;
        using var trace = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.ThreadId != thread) return;
            if (sample.Stage == "Styles.Cascade.Refresh") cascades++;
            if (sample.Stage == "Styles.Input.State") inputs++;
        });
        parent.SetActive(true);
        parent.SetActive(false);
        Console.WriteLine($"Unrelated ancestor hover: {inputs} accepted state inputs; {cascades} cascades.");
        Assert.AreEqual(0, cascades, "The session reading hover only on the target must not accept its ancestor's hover.");
        Assert.AreEqual(0, inputs);
        Assert.AreEqual(2, publicChanges, "Public state notifications remain immediate and complete.");
        parent.StyleClasses.Add("active");
        Assert.AreEqual(.5, target.Opacity, "Generic ancestor notifications remain live.");
        target.SetActive(true);
        Assert.AreEqual(30d, target.Width);
        target.SetActive(false);
        Assert.IsTrue(double.IsNaN(target.Width));
    }

    [TestMethod]
    public void InheritedVariableDeclarationsStillObserveStateThroughTheConsumerSession()
    {
        using var parent = new StatePanel { Theme = null };
        using var target = new DrawingButton { Theme = null };
        parent.Children.Add(target);
        using var declaration = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForState("hover"), [],
                variables: [new DrawingStyleVariable("--width", 30d)])]).Attach(target);
        using var consumer = new DrawingStyleSheet([
            new(DrawingStyleSelector.Any,
                [new(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--width", 10d))])]).Attach(target);
        Assert.AreEqual(10d, target.Width);
        parent.SetActive(true);
        Assert.AreEqual(30d, target.Width, "The declaration can match on an ancestor observed by another session.");
        parent.SetActive(false);
        Assert.AreEqual(10d, target.Width);
    }

    [TestMethod]
    public void TemplateOwnerStateAndReparentedAncestorStateRemainLive()
    {
        using var owner = new StateOwner { Theme = null };
        StatePanel? part = null;
        owner.Template = new DrawingControlTemplate(_ => part = new StatePanel { Theme = null });
        using var ownerState = new DrawingStyleSheet([
            new(DrawingStyleSelector.Any.TemplateOf(DrawingStyleSelector.ForState("hover")),
                [new(DrawingElement.WidthProperty, 30d)])]).Attach(part!);
        using var local = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForState("hover"), [new(DrawingElement.OpacityProperty, .5)])]).Attach(part!);
        owner.SetActive(true);
        Assert.AreEqual(30d, part!.Width);
        owner.SetActive(false);
        Assert.IsTrue(double.IsNaN(part.Width));
        using var first = new StatePanel { Theme = null };
        using var second = new StatePanel { Theme = null };
        first.Children.Add(owner);
        using var ancestry = new DrawingStyleSheet([
            new(DrawingStyleSelector.Any.DescendantOf(DrawingStyleSelector.ForState("hover")),
                [new(DrawingElement.HeightProperty, 40d)])]).Attach(part!);
        first.SetActive(true);
        Assert.AreEqual(40d, part!.Height);
        DrawingTree.MoveVisual(owner, second.Children, 0);
        Assert.IsTrue(double.IsNaN(part.Height));
        first.SetActive(false);
        second.SetActive(true);
        Assert.AreEqual(40d, part.Height);
        part.SetActive(true);
        Assert.AreEqual(.5, part.Opacity);
    }

    [TestMethod]
    public void ScopedTemplateStateIgnoresOuterHoverAcrossACompleteSubtree()
    {
        using var outer = new StatePanel { Theme = null };
        var owners = new List<StateOwner>();
        var leases = new List<IDisposable>();
        var cascades = 0; var thread = Environment.CurrentManagedThreadId;
        try
        {
            for (var index = 0; index < 200; index++)
            {
                var owner = new StateOwner { Theme = null };
                owner.Template = new DrawingControlTemplate(_ => new StatePanel { Theme = null });
                outer.Children.Add(owner); owners.Add(owner);
                leases.Add(new DrawingStyleSheet([
                    new(DrawingStyleSelector.Any.DescendantOf(DrawingStyleSelector.ForClass("accent")),
                        [new(DrawingElement.HeightProperty, 20d)]),
                    new(DrawingStyleSelector.Any.TemplateOf(DrawingStyleSelector.Scope.And(DrawingStyleSelector.ForState("hover"))),
                        [new(DrawingElement.WidthProperty, 30d)]),
                    new(DrawingStyleSelector.ForClass("another-page").And(DrawingStyleSelector.ForState("hover")), [],
                        variables: [new DrawingStyleVariable("--unrelated-state", 8d)])],
                    variables: [new DrawingStyleVariable("--constant", 8d)]).AttachScope(owner));
            }
            using var trace = RenderPerformanceDiagnostics.Subscribe(sample =>
            { if (sample.ThreadId == thread && sample.Stage == "Styles.Cascade.Refresh") cascades++; });
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var iteration = 0; iteration < 20; iteration++) outer.SetActive(iteration % 2 == 0);
            Console.WriteLine($"200 themed owners, 20 outer hover changes: {cascades} cascades; {watch.Elapsed.TotalMilliseconds:F3} ms.");
            Assert.AreEqual(0, cascades, "A scope-bound owner selector cannot match the outer input source.");
            owners[0].SetActive(true);
            Assert.AreEqual(30d, ((DrawingElement)owners[0].TemplateRoot!).Width);
            owners[0].StyleClasses.Add("accent");
            Assert.AreEqual(20d, ((DrawingElement)owners[0].TemplateRoot!).Height);
            owners[0].SetActive(false);
            Assert.IsTrue(double.IsNaN(((DrawingElement)owners[0].TemplateRoot!).Width));
        }
        finally { foreach (var lease in leases) lease.Dispose(); foreach (var owner in owners) owner.Dispose(); }
    }

    [TestMethod]
    public void NegatedAndAlternativeStateSelectorsUseBothSidesOfTheNotification()
    {
        using var parent = new StatePanel { Theme = null };
        using var target = new StatePanel { Theme = null };
        parent.Children.Add(target);
        using var styles = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForState("hover").Or(DrawingStyleSelector.Any.DescendantOf(
                DrawingStyleSelector.Not(DrawingStyleSelector.ForState("hover")))),
                [new(DrawingElement.WidthProperty, 30d)])]).Attach(target);
        Assert.AreEqual(30d, target.Width);
        parent.SetActive(true); Assert.IsTrue(double.IsNaN(target.Width));
        target.SetActive(true); Assert.AreEqual(30d, target.Width);
        parent.SetActive(false); Assert.AreEqual(30d, target.Width);
        target.SetActive(false); Assert.AreEqual(30d, target.Width);
        parent.SetActive(true); Assert.IsTrue(double.IsNaN(target.Width));
    }

    [TestMethod]
    public void UnmatchedVariableConsumersDoNotResolveTheInheritedEnvironment()
    {
        using var target = new StatePanel { Theme = null };
        var resolutions = 0; var thread = Environment.CurrentManagedThreadId;
        using var trace = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Styles.Variables.Resolve") resolutions++; });
        using var styles = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForClass("variable-consumer"),
                [new(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--width", 10d))]),
            new(DrawingStyleSelector.ForState("hover"), [new(DrawingElement.OpacityProperty, .5)])],
            variables: [new DrawingStyleVariable("--width", 30d)]).Attach(target);
        target.SetActive(true); target.SetActive(false);
        Assert.AreEqual(0, resolutions, "Dormant variable rules in a broad sheet do not need an ancestor environment.");
        target.StyleClasses.Add("variable-consumer");
        Assert.AreEqual(30d, target.Width); Assert.IsTrue(resolutions > 0);
        target.StyleClasses.Remove("variable-consumer");
        Assert.IsTrue(double.IsNaN(target.Width));
        var previous = resolutions;
        target.SetActive(true); target.SetActive(false);
        Assert.AreEqual(previous, resolutions, "Withdrawing the consumer also releases its variable work.");
        target.StyleClasses.Add("variable-consumer"); Assert.AreEqual(30d, target.Width);
    }

    [TestCategory("Performance")]
    [TestMethod, DataRow(false), DataRow(true)]
    public void RetiringManyAncestorListenersDoesNotCopyTheMulticastListPerTarget(bool observesProperties)
    {
        using var root = new DrawingPanel { Theme = null };
        using var page = new DrawingPanel { Theme = null };
        root.StyleClasses.Add("accent");
        var children = Enumerable.Range(0, 600).Select(_ => new StatePanel { Theme = null }).ToArray();
        foreach (var child in children) page.Children.Add(child);
        root.Children.Add(page);
        var rules = new List<DrawingStyleRule> {
            new(DrawingStyleSelector.Any.DescendantOf(DrawingStyleSelector.ForClass("accent")),
                [new(DrawingElement.OpacityProperty, .5)]) };
        if (observesProperties) rules.Add(new(DrawingStyleSelector.Any.DescendantOf(
            DrawingStyleSelector.PropertyEquals(DrawingControl.IsEnabledProperty, true)),
            [new(DrawingElement.HeightProperty, 20d)]));
        using var styles = new DrawingStyleSheet(rules).AttachScope(root);
        Assert.AreEqual(.5, children[0].Opacity);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        root.Children.Remove(page);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"Retire 600 styled descendants (property inputs={observesProperties}): {watch.Elapsed.TotalMilliseconds:F3} ms, {allocated} B.");
        Assert.IsLessThan(8L * 1024 * 1024, allocated, "Ancestor unsubscription must not allocate a copied listener list for each descendant.");
        Assert.AreEqual(1d, children[0].Opacity);
        root.Children.Add(page); Assert.AreEqual(.5, children[0].Opacity);
        root.StyleClasses.Remove("accent"); Assert.AreEqual(1d, children[0].Opacity);
        foreach (var child in children) child.Dispose();
    }

    [TestMethod]
    public void PublicAndInterfaceStyleEventsKeepDuplicateAndMulticastSemantics()
    {
        using var target = new StatePanel { Theme = null };
        var first = 0; var second = 0;
        EventHandler one = (_, _) => first++, two = (_, _) => second++;
        IStyleable source = target;
        source.StyleChanged += one + two; source.StyleChanged += one;
        source.StyleChanged -= one;
        target.SetActive(true);
        Assert.AreEqual(1, first); Assert.AreEqual(1, second);
        source.StyleChanged -= one + two;
        target.StyleChanged += one;
        target.SetActive(false);
        Assert.AreEqual(2, first); Assert.AreEqual(1, second);
    }

    [TestMethod]
    public void ThirdPartyExplicitStyleSourcesKeepTheirEventAccessors()
    {
        using var source = new CustomStyleSource { Theme = null };
        using var target = new StatePanel { Theme = null };
        source.Children.Add(target);
        using var styles = new DrawingStyleSheet([
            new(DrawingStyleSelector.Any.DescendantOf(DrawingStyleSelector.ForState("hover")),
                [new(DrawingElement.WidthProperty, 30d)])]).Attach(target);
        source.SetActive(true); Assert.AreEqual(30d, target.Width);
        source.SetActive(false); Assert.IsTrue(double.IsNaN(target.Width));
        styles.Dispose();
        source.SetActive(true); Assert.IsTrue(double.IsNaN(target.Width));
    }
}
