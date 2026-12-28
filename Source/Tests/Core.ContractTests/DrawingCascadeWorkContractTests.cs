using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCascadeWorkContractTests
{
    private sealed class ObservedCollection(System.Collections.Generic.IList<IDrawingElement> items)
        : System.Collections.ObjectModel.Collection<IDrawingElement>(items), IDrawingElementCollection, IDrawingCollectionChangeNotifier
    {
        private EventHandler? _changed;
        internal Action? Adding;
        internal int Adds, Removes;
        internal int Subscribers => _changed?.GetInvocationList().Length ?? 0;
        public event EventHandler? ContentsChanged
        {
            add { Adds++; _changed += value; Adding?.Invoke(); }
            remove { Removes++; _changed -= value; }
        }
    }
    private sealed class ObservedPanel : DrawingPanel, IDrawingContainer
    {
        internal readonly ObservedCollection Observed;
        internal ObservedPanel() { Theme = null; Observed = new(Children); }
        IDrawingElementCollection IDrawingContainer.Children => Observed;
    }

    private static DrawingStyleRule Rule(DrawingStyleSelector selector, object value,
        BindableValuePriority priority = BindableValuePriority.Style)
        => new(selector, [new DrawingStyleSetter(DrawingButton.ContentProperty, value)], priority);

    [TestCategory("Performance")]
    [TestMethod]
    public void UnmatchedWideSheetsDoNotAllocateRankMatricesOnEveryRefresh()
    {
        using var target = new DrawingButton { Theme = null };
        var sheet = new DrawingStyleSheet(Enumerable.Range(0, 1000).Select(_ =>
            Rule(DrawingStyleSelector.ForClass("not-present"), "unused")));
        using var first = sheet.Attach(target); using var second = sheet.Attach(target);
        var cascade = DrawingStyleCascade.For(target);
        var previous = RenderPerformanceDiagnostics.Sink; RenderPerformanceDiagnostics.Sink = null;
        try
        {
            for (var i = 0; i < 30; i++) cascade.Refresh();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 30; i++) cascade.Refresh();
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.IsLessThan(90_000L, allocated,
                "Live matching still allocates selection masks; 30 warmed passes must not also allocate 480KB of rank matrices.");
            TestContext.WriteLine($"Two unmatched 1000-rule sheets, 30 warmed passes: {allocated} allocated bytes (not frame time).");
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; }
    }

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PositionRegistrationReentryRechecksGatesAndCannotRestoreDisposedObservers(bool dispose)
    {
        using var row = new ObservedPanel(); using var target = new DrawingButton { Theme = null, StyleId = "chosen" };
        row.LogicalOnlyChildren.Add(target);
        row.Observed.Adding = () => { if (dispose) target.Dispose(); else target.StyleId = "other"; };
        using var lease = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForId("chosen")
            .And(DrawingStyleSelector.NthChild(2, 1)), [new DrawingStyleSetter(DrawingElement.WidthProperty, 31d)])]).Attach(target);
        Assert.AreEqual(0, row.Observed.Subscribers);
        if (dispose) { Assert.IsTrue(target.IsDisposed); return; }
        Assert.IsTrue(double.IsNaN(target.Width));
        row.Observed.Adding = null; target.StyleId = "chosen";
        Assert.AreEqual(31d, target.Width); Assert.AreEqual(1, row.Observed.Subscribers);
        var adds = row.Observed.Adds; var removes = row.Observed.Removes;
        for (var i = 0; i < 20; i++) target.OnAncestryChanged();
        Assert.AreEqual(adds, row.Observed.Adds); Assert.AreEqual(removes, row.Observed.Removes);
        lease.Dispose(); Assert.AreEqual(0, row.Observed.Subscribers);
    }

    [TestMethod]
    public void FailedApplyClearsScratchAndTheNextResourceNotificationRecovers()
    {
        using var target = new DrawingButton { Theme = null }; target.Resources["width"] = 12d;
        using var first = new DrawingStyleSheet([Rule(DrawingStyleSelector.Any, "base")]).Attach(target);
        using var second = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForClass("active"),
            [new DrawingStyleSetter(DrawingElement.WidthProperty, new DrawingStyleResourceReference("width"))])]).Attach(target);
        target.StyleClasses.Add("active"); Assert.AreEqual(12d, target.Width);
        var snapshot = DrawingStyleCascade.For(target).SnapshotMatches();
        Assert.Throws<Exception>(() => target.Resources["width"] = "invalid width");
        target.Resources["width"] = 19d; Assert.AreEqual(19d, target.Width);
        target.StyleClasses.Remove("active"); Assert.IsTrue(double.IsNaN(target.Width));
        Assert.AreEqual(2, snapshot.Count, "Published inspector snapshots must not alias cleared/reused scratch.");
        target.StyleClasses.Add("active"); Assert.AreEqual(19d, target.Width);
    }

    [TestMethod]
    public void AnimationWinnersUsePriorityBeforeRankAndClearPreviousSelection()
    {
        using var scene = new DrawingScene(); using var target = new DrawingButton { Theme = null };
        scene.Children.Add(target); target.StyleClasses.Add("high"); target.StyleId = "specific";
        DrawingStyleAnimation Fade(double end) => DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
            new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, end) }, TimeSpan.FromMilliseconds(100)));
        using var high = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForClass("high"), [], BindableValuePriority.StyleTrigger, animations: [Fade(.2)]),
            new DrawingStyleRule(DrawingStyleSelector.ForClass("high"), [], BindableValuePriority.StyleTrigger, animations: [Fade(.3)])]).Attach(target);
        using var lowerButSpecific = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForId("specific"), [],
            animations: [Fade(.7)])]).Attach(target);
        void Finish() { for (var i = 0; i < 20; i++) scene.Animations.Tick(TimeSpan.FromMilliseconds(20)); }
        Finish(); Assert.AreEqual(.3, target.Opacity, 1e-9, "Last matching rule at higher priority wins.");
        target.StyleClasses.Remove("high"); Finish(); Assert.AreEqual(.7, target.Opacity, 1e-9);
        target.StyleClasses.Add("high"); Finish(); Assert.AreEqual(.3, target.Opacity, 1e-9);
        lowerButSpecific.Dispose(); high.Dispose(); Assert.AreEqual(1d, target.Opacity);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void HeapMergeAgreesWithReferenceFullSortForScopesPrioritiesAndLiveSelectors()
    {
        using var root = new DrawingPanel { Theme = null };
        using var inner = new DrawingPanel { Theme = null }; root.Children.Add(inner);
        using var target = new DrawingButton { Theme = null }; inner.Children.Add(target);
        BindableProperty[] properties = [DrawingElement.WidthProperty, DrawingElement.HeightProperty,
            DrawingElement.MinWidthProperty, DrawingElement.MinHeightProperty, DrawingElement.MaxWidthProperty, DrawingElement.MaxHeightProperty];
        var defaults = properties.Select(target.GetValue).ToArray();
        DrawingStyleSelector[] selectors = [DrawingStyleSelector.Any, DrawingStyleSelector.ForType<DrawingButton>(),
            DrawingStyleSelector.ForClass("a"), DrawingStyleSelector.ForId("chosen"), DrawingStyleSelector.ForState("disabled"),
            DrawingStyleSelector.ForClass("a").And(DrawingStyleSelector.ForId("chosen"))];
        BindableValuePriority[] priorities = [BindableValuePriority.Theme, BindableValuePriority.Style, BindableValuePriority.StyleTrigger];
        IStyleable?[] scopes = [null, root, inner, target]; int[] distances = [int.MaxValue / 2, 2, 1, 0];
        var random = new Random(7342);
        var entries = Enumerable.Range(0, 19).Select(session =>
        {
            var scope = random.Next(scopes.Length);
            var sheet = new DrawingStyleSheet(Enumerable.Range(0, session % 5 == 0 ? 0 : 23).Select(rule =>
                new DrawingStyleRule(selectors[random.Next(selectors.Length)],
                    [new DrawingStyleSetter(properties[random.Next(properties.Length)], (double)(session * 100 + rule + 1))],
                    priorities[random.Next(priorities.Length)])));
            return (Sheet: sheet, Scope: scopes[scope], Distance: distances[scope]);
        }).ToArray();
        var leases = entries.Select(entry => entry.Sheet.Attach(target, entry.Scope)).ToArray();
        try
        {
            for (var pass = 0; pass < 80; pass++)
            {
                target.StyleId = pass % 3 == 0 ? "chosen" : null;
                target.IsEnabled = pass % 2 == 0;
                if (pass % 4 < 2) target.StyleClasses.Add("a"); else target.StyleClasses.Remove("a");
                DrawingStyleCascade.For(target).Refresh();
                var ordered = entries.SelectMany((entry, session) => entry.Sheet.Match(target, entry.Scope)
                    .Select(match => (entry.Distance, Session: session, Match: match)))
                    .OrderByDescending(item => item.Distance).ThenBy(item => item.Match.Specificity)
                    .ThenBy(item => item.Session).ThenBy(item => item.Match.DeclarationOrder).ToArray();
                for (var property = 0; property < properties.Length; property++)
                {
                    var winner = ordered.Select((item, rank) => (item.Match, Rank: rank))
                        .Where(item => item.Match.Rule.Setters.Any(setter => ReferenceEquals(setter.Property, properties[property])))
                        .OrderBy(item => item.Match.Rule.Priority).ThenBy(item => item.Rank).LastOrDefault();
                    var expected = winner.Match is null ? defaults[property] : winner.Match.Rule.Setters.Single().Value;
                    Assert.AreEqual(expected, target.GetValue(properties[property]), $"Pass {pass}, {properties[property].Name}");
                }
            }
        }
        finally { foreach (var lease in leases) lease.Dispose(); }
    }

    [TestMethod]
    public void StableMembershipReusesStorageButMatchingResourcesAndRanksStayLive()
    {
        using var row = new DrawingPanel { Theme = null };
        using var target = new DrawingButton { Theme = null }; row.Children.Add(target);
        target.Resources["caption"] = "one";
        var selector = DrawingStyleSelector.ForClass("positioned").And(DrawingStyleSelector.NthChild(2, 1));
        using var first = new DrawingStyleSheet([Rule(DrawingStyleSelector.Any, "base")]).Attach(target);
        using var second = new DrawingStyleSheet([Rule(selector, new DrawingStyleResourceReference("caption"))]).Attach(target);
        target.StyleClasses.Add("positioned"); Assert.AreEqual("one", target.Content);
        var previous = RenderPerformanceDiagnostics.Sink;
        var cascadeStorage = 0; var positionStorage = 0; var positions = 0; var refreshes = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) =>
        {
            if (stage == "Styles.Cascade.Storage") cascadeStorage++;
            if (stage == "Styles.Positions.Storage") positionStorage++;
            if (stage == "Styles.Positions.Rewire") positions++;
            if (stage == "Styles.Cascade.Refresh") refreshes++;
        };
        try
        {
            for (var i = 0; i < 20; i++)
            {
                if (i % 2 == 0) target.StyleClasses.Add("unrelated"); else target.StyleClasses.Remove("unrelated");
            }
            Assert.AreEqual(0, cascadeStorage); Assert.AreEqual(0, positionStorage);
            Assert.AreEqual(20, positions); Assert.AreEqual(20, refreshes);
            target.Resources["caption"] = "two"; Assert.AreEqual("two", target.Content);
            using var sibling = new DrawingButton { Theme = null }; row.Children.Insert(0, sibling);
            Assert.AreEqual("base", target.Content);
            row.Children.Remove(sibling); Assert.AreEqual("two", target.Content);
            target.StyleClasses.Remove("positioned"); Assert.AreEqual("base", target.Content);
            using var third = new DrawingStyleSheet([Rule(DrawingStyleSelector.Any, "third")]).Attach(target);
            Assert.IsGreaterThan(0, cascadeStorage); Assert.AreEqual("third", target.Content);
            third.Dispose(); Assert.AreEqual("base", target.Content);
            target.StyleClasses.Add("positioned"); Assert.AreEqual("two", target.Content);
            target.Content = "local"; target.Resources["caption"] = "three"; Assert.AreEqual("local", target.Content);
            target.ClearValue(DrawingButton.ContentProperty); Assert.AreEqual("three", target.Content);
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; }
    }

    [TestMethod]
    public void ReentrantAttachmentAndWithdrawalRetireTheInFlightWorkspace()
    {
        using var target = new DrawingButton { Theme = null };
        using var first = new DrawingStyleSheet([Rule(DrawingStyleSelector.Any, "base")]).Attach(target);
        IDisposable? third = null; var armed = true;
        target.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(DrawingButton.Content) || !armed) return;
            armed = false;
            third = new DrawingStyleSheet([Rule(DrawingStyleSelector.ForId("winner"), "reentrant")]).Attach(target);
        };
        target.StyleId = "winner";
        using var second = new DrawingStyleSheet([Rule(DrawingStyleSelector.ForClass("active"), "second")]).Attach(target);
        target.StyleClasses.Add("active"); Assert.AreEqual("reentrant", target.Content);
        third!.Dispose(); Assert.AreEqual("second", target.Content);
        armed = true;
        target.PropertyChanged += (_, e) =>
        { if (e.PropertyName == nameof(DrawingButton.Content) && third is not null) third.Dispose(); };
        target.StyleClasses.Remove("active"); Assert.AreEqual("base", target.Content);
        second.Dispose(); target.StyleClasses.Add("active"); Assert.AreEqual("base", target.Content);
    }

    [TestMethod]
    public void RetiredSnapshotsAndScratchDoNotOwnSheetsOrCapturedValues()
    {
        using var target = new DrawingButton { Theme = null };
        using var first = new DrawingStyleSheet([Rule(DrawingStyleSelector.Any, "base")]).Attach(target);
        using var second = new DrawingStyleSheet([Rule(DrawingStyleSelector.Any, "second")]).Attach(target);
        var retired = Retire(target);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(retired.Sheet.IsAlive); Assert.IsFalse(retired.Value.IsAlive);
        Assert.AreEqual("second", target.Content); GC.KeepAlive(target);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Sheet, WeakReference Value) Retire(DrawingButton target)
    {
        var value = new object(); var sheet = new DrawingStyleSheet([Rule(DrawingStyleSelector.Any, value)]);
        using var lease = sheet.Attach(target); DrawingStyleCascade.For(target).Refresh();
        return (new WeakReference(sheet), new WeakReference(value));
    }
}
