using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleStateSourceWorkTests
{
    private sealed class StatePanel : DrawingPanel
    {
        internal bool Active;
        internal int Reads;
        internal int ParentReads;
        public override IStyleable? StyleParent { get { ParentReads++; return base.StyleParent; } }
        protected override IEnumerable<string> GetStyleStates()
        {
            Reads++;
            return Active ? ["hover"] : [];
        }
    }

    private sealed class StateOwner : DrawingTemplatedControl
    {
        internal int Reads;
        protected override IEnumerable<string> GetStyleStates() { Reads++; return []; }
    }

    [TestCategory("Performance")]
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UnrelatedVariableStateSourcesDoNotWalkEveryConsumerAncestry(bool matchingType)
    {
        const int count = 200, notifications = 20, depth = 16;
        using var root = new StatePanel { Theme = null, Active = true };
        var chain = new List<StatePanel> { root };
        for (var index = 1; index < depth; index++)
        {
            var node = new StatePanel { Theme = null };
            chain[^1].Children.Add(node); chain.Add(node);
        }
        var targets = Enumerable.Range(0, count).Select(_ => new StatePanel { Theme = null }).ToArray();
        foreach (var target in targets) chain[^1].Children.Add(target);
        var selector = DrawingStyleSelector.ForType(matchingType ? typeof(DrawingPanel) : typeof(DrawingBorder))
            .And(DrawingStyleSelector.ForClass("css-color-motion-closure"))
            .And(DrawingStyleSelector.ForState("hover"));
        var sheet = new DrawingStyleSheet([new(selector, [], variables: [new("--width", 30d)])]);
        var change = new DrawingStyleStateChange([], ["hover"]);
        foreach (var target in targets) Assert.IsFalse(sheet.StateChangeAffectsMatches(target, null, root, change));
        foreach (var node in chain.Concat(targets)) node.ParentReads = 0;
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        for (var notification = 0; notification < notifications; notification++)
            foreach (var target in targets) Assert.IsFalse(sheet.StateChangeAffectsMatches(target, null, root, change));
        watch.Stop();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
        var reads = chain.Concat(targets).Sum(node => node.ParentReads);
        Console.WriteLine($"{count} consumers × {notifications} unrelated variable state notifications, {depth} ancestors: {watch.Elapsed.TotalMilliseconds:F3} ms, {allocated} B, {reads} parent reads.");
        Assert.AreEqual(0, reads, "A subject-only declaration cannot change when its notifying source has the wrong type/class/scope.");
        Assert.IsLessThan(4096L, allocated, "Steady unrelated notifications must not allocate matching contexts per consumer.");
    }

    [TestMethod]
    public void VariableSourceQualifiersRemainLiveAcrossClassChangesAndMoves()
    {
        using var first = new StatePanel { Theme = null };
        using var second = new StatePanel { Theme = null };
        using var target = new StatePanel { Theme = null };
        first.Children.Add(target);
        var selector = DrawingStyleSelector.ForType<StatePanel>()
            .And(DrawingStyleSelector.ForClass("armed")).And(DrawingStyleSelector.ForState("hover"));
        using var declaration = new DrawingStyleSheet([new(selector, [], variables: [new("--width", 30d)])]).Attach(target);
        using var consumer = new DrawingStyleSheet([new(DrawingStyleSelector.Any,
            [new(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--width", 10d))])]).Attach(target);
        first.Active = true; first.InvalidateVisual();
        Assert.AreEqual(10d, target.Width);
        first.StyleClasses.Add("armed");
        Assert.AreEqual(30d, target.Width);
        first.StyleClasses.Remove("armed");
        Assert.AreEqual(10d, target.Width);
        first.StyleClasses.Add("armed");
        second.StyleClasses.Add("armed");
        DrawingTree.MoveVisual(target, second.Children, 0);
        Assert.AreEqual(10d, target.Width);
        second.Active = true; second.InvalidateVisual();
        Assert.AreEqual(30d, target.Width);
        first.Active = false; first.InvalidateVisual();
        Assert.AreEqual(30d, target.Width);
        second.Active = false; second.InvalidateVisual();
        Assert.AreEqual(10d, target.Width);
    }

    [TestMethod]
    public void StateSourceGateKeepsChildDescendantTemplateNegationAndScopeResults()
    {
        using var outer = new StatePanel { Theme = null };
        using var owner = new StateOwner { Theme = null };
        StatePanel? part = null;
        StatePanel? leaf = null;
        owner.Template = new DrawingControlTemplate(_ =>
        {
            part = new StatePanel { Theme = null };
            leaf = new StatePanel { Theme = null };
            part.Children.Add(leaf);
            return part;
        });
        outer.Children.Add(owner);
        var hover = DrawingStyleSelector.ForState("hover");
        DrawingStyleSelector[] selectors = [
            hover,
            DrawingStyleSelector.Any.ChildOf(hover),
            DrawingStyleSelector.Any.DescendantOf(hover),
            DrawingStyleSelector.Any.TemplateOf(hover),
            DrawingStyleSelector.Any.TemplateOf(DrawingStyleSelector.Scope.And(hover)),
            DrawingStyleSelector.Not(hover),
            hover.Or(DrawingStyleSelector.Any.DescendantOf(DrawingStyleSelector.Not(hover))),
            DrawingStyleSelector.NthChild(0, 1).And(hover),
            DrawingStyleSelector.PropertyEquals(DrawingControl.IsEnabledProperty, true).And(hover),
            DrawingStyleSelector.ForClass("unmatched").And(hover)
        ];
        var change = new DrawingStyleStateChange([], ["hover"]);
        foreach (var scope in new IStyleable?[] { null, owner })
        foreach (var source in new[] { outer, part!, leaf! })
        {
            outer.Active = part!.Active = leaf!.Active = false;
            source.Active = true;
            foreach (var selector in selectors)
            {
                var sheet = new DrawingStyleSheet([new(selector, [new(DrawingElement.OpacityProperty, .5)])]);
                var previous = selector.Matches(leaf, scope, new(source, change.Previous));
                var current = selector.Matches(leaf, scope, new());
                Assert.AreEqual(previous != current, sheet.StateChangeAffectsMatches(leaf, scope, source, change),
                    $"Source identity must not hide a live selector change: {selector}.");
                // Inherited variable declarations can read any node in the
                // current chain, including nonlocal child/template selectors.
                var variables = new DrawingStyleSheet([new(selector, [], variables: [new("--width", 30d)])]);
                var variableChanged = false;
                for (IStyleable? node = leaf; node is not null; node = node.StyleParent)
                    variableChanged |= selector.Matches(node, scope, new(source, change.Previous)) !=
                        selector.Matches(node, scope, new());
                Assert.AreEqual(variableChanged, variables.StateChangeAffectsMatches(leaf, scope, source, change),
                    $"Variable source filtering must preserve live inherited matches: {selector}.");
            }
        }
        outer.Active = part!.Active = leaf!.Active = false;
        var reads = outer.Reads + part.Reads + leaf.Reads + owner.Reads;
        Assert.IsFalse(hover.CanReadStateChange(leaf, owner, outer, change));
        Assert.IsTrue(DrawingStyleSelector.Any.ChildOf(hover).CanReadStateChange(leaf, owner, part, change));
        Assert.IsFalse(DrawingStyleSelector.Any.DescendantOf(hover).CanReadStateChange(leaf, owner, outer, change));
        Assert.IsTrue(DrawingStyleSelector.Any.DescendantOf(hover).CanReadStateChange(leaf, null, outer, change));
        Assert.IsTrue(DrawingStyleSelector.Any.TemplateOf(hover).CanReadStateChange(leaf, owner, owner, change));
        Assert.AreEqual(reads, outer.Reads + part.Reads + leaf.Reads + owner.Reads,
            "The source gate must inspect relationships, never read mutable pseudo-states.");
    }

    [TestMethod]
    public void VariableStateSourcesFollowInheritedDeclarationsAfterReparenting()
    {
        using var first = new StatePanel { Theme = null };
        using var second = new StatePanel { Theme = null };
        using var target = new StatePanel { Theme = null };
        first.Children.Add(target);
        var declarations = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForState("hover"), [],
                variables: [new DrawingStyleVariable("--width", 30d)])]);
        using var declarationLease = declarations.Attach(target);
        using var consumer = new DrawingStyleSheet([
            new(DrawingStyleSelector.Any,
                [new(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--width", 10d))])]).Attach(target);
        Assert.AreEqual(10d, target.Width);
        first.Active = true;
        first.InvalidateVisual();
        Assert.AreEqual(30d, target.Width);
        DrawingTree.MoveVisual(target, second.Children, 0);
        Assert.AreEqual(10d, target.Width);
        var change = new DrawingStyleStateChange([], ["hover"]);
        Assert.IsFalse(declarations.StateChangeAffectsMatches(target, null, first, change),
            "The old ancestry must not remain a variable state source after a live move.");
        second.Active = true;
        Assert.IsTrue(declarations.StateChangeAffectsMatches(target, null, second, change));
        second.InvalidateVisual();
        Assert.AreEqual(30d, target.Width);
        first.Active = false;
        first.InvalidateVisual();
        Assert.AreEqual(30d, target.Width);
        second.Active = false;
        second.InvalidateVisual();
        Assert.AreEqual(10d, target.Width);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void UnrelatedOuterHoverAvoidsTwoStateSnapshotsForEachTemplateOwner()
    {
        const int count = 200;
        const int notifications = 20;
        using var outer = new StatePanel { Theme = null };
        var owners = new StateOwner[count];
        var parts = new StatePanel[count];
        var selector = DrawingStyleSelector.Any.TemplateOf(
            DrawingStyleSelector.Scope.And(DrawingStyleSelector.ForState("hover")));
        var sheet = new DrawingStyleSheet([new(selector, [new(DrawingElement.OpacityProperty, .5)])]);
        var change = new DrawingStyleStateChange([], ["hover"]);
        try
        {
            for (var index = 0; index < count; index++)
            {
                owners[index] = new() { Theme = null };
                var part = new StatePanel { Theme = null };
                parts[index] = part;
                owners[index].Template = new DrawingControlTemplate(_ => part);
                outer.Children.Add(owners[index]);
            }
            // Baseline is the previous source filter's before/after matching,
            // measured here without mounting a fake app or changing a viewport.
            for (var warm = 0; warm < 20; warm++)
            {
                _ = LegacyMatch(selector, parts[0], owners[0], outer, change);
                _ = sheet.StateChangeAffectsMatches(parts[0], owners[0], outer, change);
            }
            foreach (var owner in owners) owner.Reads = 0;
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            for (var notification = 0; notification < notifications; notification++)
                for (var index = 0; index < count; index++)
                    Assert.IsFalse(LegacyMatch(selector, parts[index], owners[index], outer, change));
            watch.Stop();
            var baselineTime = watch.Elapsed.TotalMilliseconds;
            var baselineBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            var baselineReads = owners.Sum(owner => owner.Reads);
            foreach (var owner in owners) owner.Reads = 0;
            bytes = GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            for (var notification = 0; notification < notifications; notification++)
                for (var index = 0; index < count; index++)
                    Assert.IsFalse(sheet.StateChangeAffectsMatches(parts[index], owners[index], outer, change));
            watch.Stop();
            var optimizedBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            var optimizedReads = owners.Sum(owner => owner.Reads);
            Console.WriteLine($"200 owners × 20 unrelated outer state notifications: previous before/after filter {baselineTime:F3} ms, {baselineBytes} B, {baselineReads} state reads; identity gate {watch.Elapsed.TotalMilliseconds:F3} ms, {optimizedBytes} B, {optimizedReads} state reads.");
            Assert.AreEqual(count * notifications * 2, baselineReads);
            Assert.AreEqual(0, optimizedReads);
            Assert.IsLessThan(baselineBytes / 2, optimizedBytes,
                "Unrelated state filtering must not allocate two match contexts and state snapshots per owner.");
        }
        finally { foreach (var owner in owners) owner?.Dispose(); }
    }

    [TestCategory("Performance")]
    [TestMethod, DoNotParallelize]
    public void UnrelatedStateFilteringDoesNotAllocateADelegatePerNotification()
    {
        using var target = new StatePanel { Theme = null };
        using var lease = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForState("pressed"), [new(DrawingElement.OpacityProperty, .5)])]).Attach(target);
        for (var i = 0; i < 10; i++) { target.Active = !target.Active; target.InvalidateVisual(); }
        var previous = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.AllocationCounter;
        long bytes = 0; var count = 0;
        MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.AllocationCounter = GC.GetAllocatedBytesForCurrentThread;
        try
        {
            using var observer = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Subscribe(sample =>
            {
                if (sample.Stage != "Styles.Input.StateFilter") return;
                bytes += sample.AllocatedBytes ?? 0; count++;
            });
            for (var i = 0; i < 200; i++) { target.Active = !target.Active; target.InvalidateVisual(); }
        }
        finally { MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.AllocationCounter = previous; }
        Assert.AreEqual(200, count);
        Assert.IsLessThanOrEqualTo(32L * count, bytes,
            "An unrelated state must not create a captured predicate for every cascade notification.");
        Assert.AreEqual(1d, target.Opacity);
    }

    private static bool LegacyMatch(DrawingStyleSelector selector, IStyleable target, IStyleable scope,
        IStyleable source, DrawingStyleStateChange change)
        => selector.Matches(target, scope, new(source, change.Previous)) != selector.Matches(target, scope, new());
}
