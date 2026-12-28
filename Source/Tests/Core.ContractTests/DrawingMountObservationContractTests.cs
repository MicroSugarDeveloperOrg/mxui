using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingMountObservationContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private sealed class LayoutNode : DrawingPanel, IDrawingElement
    {
        internal int ParentReads, Invalidations;
        IDrawingElement? IDrawingElement.VisualParent { get { ParentReads++; return VisualParent; } }
        public override void InvalidateVisual() => Invalidations++;
    }
    private sealed class CustomLayoutNode : DrawingPanel, IView
    {
        internal int Measures, Arranges;
        internal bool FailMeasure, Reenter;
        void IView.InvalidateMeasure()
        {
            Measures++;
            if (FailMeasure) throw new InvalidOperationException("custom measure");
            base.InvalidateMeasure();
            if (Reenter) { Reenter = false; base.InvalidateMeasure(); }
        }
        void IView.InvalidateArrange() { Arranges++; base.InvalidateArrange(); }
    }
    [TestMethod]
    public void LayoutPropagationKeepsCustomInterfaceDispatchAndRecoversAfterFailure()
    {
        using var root = new LayoutNode(); using var parent = new CustomLayoutNode(); using var child = new LayoutNode();
        root.Children.Add(parent); parent.Children.Add(child);
        parent.Measures = parent.Arranges = root.ParentReads = 0;
        child.InvalidateMeasure(); Assert.AreEqual(1, parent.Measures);
        child.InvalidateArrange(); Assert.AreEqual(1, parent.Arranges);
        parent.FailMeasure = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => child.InvalidateMeasure());
        parent.FailMeasure = false; parent.Reenter = true;
        root.ParentReads = 0; root.Invalidations = 0;
        child.InvalidateMeasure();
        Assert.AreEqual(2, root.Invalidations, "Custom reentry must retain both invalidation notifications.");
        Assert.IsTrue(root.ParentReads >= 2, "Public reentry marks its own path after the first propagation consumes its marker.");
    }
    [TestMethod]
    public void DeepLayoutInvalidationMarksAncestorsOnceWithoutSkippingNotifications()
    {
        var nodes = Enumerable.Range(0, 64).Select(_ => new LayoutNode()).ToArray();
        try
        {
            for (var index = 1; index < nodes.Length; index++) nodes[index - 1].Children.Add(nodes[index]);
            nodes[0].Arrange(new Rect(0, 0, 100, 100));
            foreach (var node in nodes) { node.ParentReads = 0; node.Invalidations = 0; }
            nodes[nodes.Length - 1].InvalidateMeasure();
            Assert.IsTrue(nodes.Sum(node => node.ParentReads) <= nodes.Length * 2,
                "Marking the dirty path should be linear, not repeated at each ancestor.");
            Assert.IsTrue(nodes.All(node => node.Invalidations == 1));
            nodes[0].UpdateLayout();
            foreach (var node in nodes) { node.ParentReads = 0; node.Invalidations = 0; }
            nodes[nodes.Length - 1].InvalidateArrange();
            Assert.IsTrue(nodes.Sum(node => node.ParentReads) <= nodes.Length * 2);
            Assert.IsTrue(nodes.All(node => node.Invalidations == 1));
        }
        finally { foreach (var node in nodes) node.Dispose(); }
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void EmptyResourceGraphAvoidsTraversalAllocationsAndInvalidatesBeforeEarlyCallbacks()
    {
        var root = new DrawingResourceDictionary(); var child = new DrawingResourceDictionary();
        object? observed = null;
        child.Changed += (_, _) => { if (root.TryFindResource("value", out var value)) observed = value; };
        root.MergedDictionaries.Add(child);
        Assert.IsFalse(root.TryFindResource("value", out _));
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 1000; index++) Assert.IsFalse(root.TryFindResource("value", out _));
        Assert.IsTrue(GC.GetAllocatedBytesForCurrentThread() - allocated < 1024,
            "Warm empty merged scopes should not allocate traversal sets on every lookup.");
        child["value"] = "added"; Assert.AreEqual("added", observed);
        child.Clear(); Assert.IsFalse(root.TryFindResource("value", out _));
        child["value"] = null; Assert.IsTrue(root.TryFindResource("value", out var storedNull)); Assert.IsNull(storedNull);
        child.Clear();
        var dark = new DrawingResourceDictionary(); child.ThemeDictionaries["dark"] = dark;
        Assert.IsFalse(root.TryFindResource("value", "dark", out _));
        dark["value"] = "dark"; Assert.IsTrue(root.TryFindResource("value", "dark", out var themed)); Assert.AreEqual("dark", themed);
        child.ThemeDictionaries.Remove("dark"); Assert.IsFalse(root.TryFindResource("value", "dark", out _));
        root.MergedDictionaries.Clear(); child["value"] = "detached";
        Assert.IsFalse(root.TryFindResource("value", out _));
    }
    [TestMethod]
    public void FirstVirtualizedMountDoesNotRebuildItemTemplatesDuringPresentation()
    {
        using var scene = new DrawingScene(null);
        using var theme = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        scene.ThemeVariant = "light";
        var buttons = new List<DrawingButton>(); var applied = 0;
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel()),
            ItemsSource = Enumerable.Range(0, 28).ToArray(),
            ItemTemplate = new DrawingDataTemplate(item =>
            {
                var button = new DrawingButton { Content = "item " + item, Height = 44 };
                button.TemplateApplied += (_, _) => applied++;
                buttons.Add(button); return button;
            })
        };
        using var viewer = new DrawingScrollViewer { Height = 420, ItemExtent = 56, Overscan = 1, Items = items };
        scene.Children.Add(viewer); scene.OnLoaded();
        using (scene.BeginUpdate()) scene.Arrange(new Rect(0, 0, 700, 420));
        TestContext.WriteLine($"Created {buttons.Count}; applied {applied}; realized {items.ItemContainers.Count}");
        Assert.AreEqual(items.ItemContainers.Count, buttons.Count);
        Assert.AreEqual(buttons.Count, applied);
        foreach (var button in buttons) button.Dispose();
    }
    private sealed class Source : INotifyPropertyChanged
    {
        internal int Adds, Removes;
        private PropertyChangedEventHandler? _changed;
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { Adds++; _changed += value; }
            remove { Removes++; _changed -= value; }
        }
        internal void Emit(string? property) => _changed?.Invoke(this, new(property));
    }

    private class Parent : DrawingPanel, IStyleable
    {
        internal int Adds, Removes;
        event EventHandler? IStyleable.StyleChanged
        {
            add { Adds++; StyleChanged += value; }
            remove { Removes++; StyleChanged -= value; }
        }
    }
    private sealed class EqualParent : Parent
    {
        public override bool Equals(object? value) => value is EqualParent;
        public override int GetHashCode() => 1;
    }

    private sealed class Button : DrawingButton
    {
        internal int StateReads;
        internal bool Active;
        protected override IEnumerable<string> GetStyleStates()
        { StateReads++; return Active ? base.GetStyleStates().Append("active") : base.GetStyleStates(); }
    }

    [TestMethod]
    public void CascadeSharesStatesForOnePassButReadsThemAgainOnNextNotification()
    {
        using var button = new Button();
        var leases = new List<IDisposable>();
        try
        {
            for (var index = 0; index < 6; index++)
                leases.Add(new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForState("active"),
                    Array.Empty<DrawingStyleSetter>(), variables: [new DrawingStyleVariable("--unused", "value")])]).Attach(button));
            button.StateReads = 0;
            button.StyleClasses.Add("refresh");
            Assert.AreEqual(1, button.StateReads, "Sheets share only the current match pass's state snapshot.");
            Assert.AreEqual(0, DrawingStyleCascade.For(button).SnapshotMatches().Count);
            button.Active = true; button.StateReads = 0;
            button.StyleClasses.Clear();
            Assert.AreEqual(1, button.StateReads);
            Assert.AreEqual(6, DrawingStyleCascade.For(button).SnapshotMatches().Count);
            button.Active = false; button.StateReads = 0;
            button.StyleClasses.Add("again");
            Assert.AreEqual(1, button.StateReads);
            Assert.AreEqual(0, DrawingStyleCascade.For(button).SnapshotMatches().Count);
        }
        finally { foreach (var lease in leases) lease.Dispose(); }
    }

    [TestMethod]
    public void ReentrantSetterStartsAnotherMatchPassWithFreshStates()
    {
        using var button = new Button();
        var selector = DrawingStyleSelector.ForState("active");
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(selector, [new DrawingStyleSetter(DrawingButton.ContentProperty, "active")]),
            new DrawingStyleRule(DrawingStyleSelector.Not(selector),
                [new DrawingStyleSetter(DrawingButton.ContentProperty, "idle")])]);
        using var lease = sheet.Attach(button);
        button.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(DrawingButton.Content) || !Equals(button.Content, "active")) return;
            button.Active = false;
            button.StyleClasses.Clear();
        };
        button.Active = true;
        button.StyleClasses.Add("refresh");
        Assert.AreEqual("idle", button.Content, "The notification during a setter must not reuse the preceding pass's states.");
    }

    [TestMethod]
    public void TreeSourceSubscriptionsDispatchOnlyMatchingPropertiesAndReleaseLastObserver()
    {
        var source = new Source(); var calls = new List<string>();
        using var first = DrawingSourcePropertyObserver.Attach(source, "Content", () => calls.Add("first"));
        using var wildcard = DrawingSourcePropertyObserver.Attach(source, null, () => calls.Add("all"));
        using var second = DrawingSourcePropertyObserver.Attach(source, "Content", () => calls.Add("second"));
        using var other = DrawingSourcePropertyObserver.Attach(source, "Width", () => calls.Add("width"));
        Assert.AreEqual(1, source.Adds);
        source.Emit("Content");
        CollectionAssert.AreEqual(new[] { "first", "all", "second" }, calls);
        calls.Clear(); source.Emit("content");
        CollectionAssert.AreEqual(new[] { "all" }, calls);
        calls.Clear(); source.Emit(null);
        CollectionAssert.AreEqual(new[] { "first", "all", "second", "width" }, calls);
        first.Dispose(); second.Dispose(); other.Dispose();
        Assert.AreEqual(0, source.Removes);
        wildcard.Dispose(); wildcard.Dispose();
        Assert.AreEqual(1, source.Removes);
        calls.Clear(); source.Emit(null); Assert.AreEqual(0, calls.Count);
        using var replacement = DrawingSourcePropertyObserver.Attach(source, "Content", () => calls.Add("new"));
        Assert.AreEqual(2, source.Adds);
        source.Emit("Content"); CollectionAssert.AreEqual(new[] { "new" }, calls);
    }

    [TestMethod]
    public void TreeSourceDispatchKeepsSnapshotDuringCallbackReplacement()
    {
        var source = new Source(); var calls = new List<string>();
        IDisposable? second = null, added = null;
        using var first = DrawingSourcePropertyObserver.Attach(source, "Value", () =>
        {
            calls.Add("first"); second?.Dispose();
            added ??= DrawingSourcePropertyObserver.Attach(source, "Value", () => calls.Add("added"));
        });
        second = DrawingSourcePropertyObserver.Attach(source, "Value", () => calls.Add("removed"));
        try
        {
            source.Emit("Value"); CollectionAssert.AreEqual(new[] { "first" }, calls);
            calls.Clear(); source.Emit(""); CollectionAssert.AreEqual(new[] { "first", "added" }, calls);
            Assert.AreEqual(1, source.Adds);
        }
        finally { second.Dispose(); added?.Dispose(); }
    }

    [TestMethod]
    public void TypedPropertyObserversShareTheSourceAndPreserveNullNamesAndOrder()
    {
        var source = new Source(); var calls = new List<string>();
        using var first = DrawingSourcePropertyObserver.Attach(source, "Value", () => calls.Add("first"));
        using var typed = DrawingSourcePropertyObserver.Attach(source,
            args => calls.Add(args.PropertyName ?? "all"));
        using var last = DrawingSourcePropertyObserver.Attach(source, "Other", () => calls.Add("last"));
        Assert.AreEqual(1, source.Adds);
        source.Emit("Value"); CollectionAssert.AreEqual(new[] { "first", "Value" }, calls);
        calls.Clear(); source.Emit(null);
        CollectionAssert.AreEqual(new[] { "first", "all", "last" }, calls);
        typed.Dispose(); calls.Clear(); source.Emit("Other");
        CollectionAssert.AreEqual(new[] { "last" }, calls);
        first.Dispose(); last.Dispose(); Assert.AreEqual(1, source.Removes);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void ManyPropertyObserversCanRetireOutOfOrderAndKeepLiveNotificationOrder()
    {
        var source = new Source(); var calls = new List<int>();
        var leases = Enumerable.Range(0, 5000).Select(index =>
            DrawingSourcePropertyObserver.Attach(source, index % 2 == 0 ? null : "Value", () => calls.Add(index))).ToArray();
        try
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var index = leases.Length - 1; index >= 0; index -= 2) leases[index].Dispose();
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            Console.WriteLine($"Retire 2500/5000 mixed property observers: {watch.Elapsed.TotalMilliseconds:F3} ms, {allocated} B.");
            Assert.IsLessThan(500d, watch.Elapsed.TotalMilliseconds);
            Assert.IsLessThan(100_000L, allocated);
            using var added = DrawingSourcePropertyObserver.Attach(source, "Value", () => calls.Add(5000));
            source.Emit("Value");
            CollectionAssert.AreEqual(Enumerable.Range(0, 2500).Select(index => index * 2).Append(5000).ToArray(), calls);
            calls.Clear(); source.Emit(null);
            CollectionAssert.AreEqual(Enumerable.Range(0, 2500).Select(index => index * 2).Append(5000).ToArray(), calls);
            Assert.AreEqual(1, source.Adds);
        }
        finally { foreach (var lease in leases) lease.Dispose(); }
        Assert.AreEqual(1, source.Removes);
    }

    [TestMethod]
    public void RepeatedAncestryKeepsCommonStyleObserversAndReparentingReleasesOldBranch()
    {
        using var outer = new Parent(); using var first = new Parent(); using var second = new Parent();
        using var button = new DrawingButton();
        outer.Children.Add(first); outer.Children.Add(second); first.Children.Add(button);
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(
            DrawingStyleSelector.ForType<DrawingButton>().DescendantOf(DrawingStyleSelector.ForClass("active")),
            [new DrawingStyleSetter(DrawingButton.ContentProperty, "active")])]);
        using var lease = sheet.Attach(button);
        var adds = outer.Adds; var firstAdds = first.Adds;
        for (var index = 0; index < 10; index++) button.OnAncestryChanged();
        Assert.AreEqual(adds, outer.Adds); Assert.AreEqual(firstAdds, first.Adds);
        Assert.AreEqual(0, outer.Removes); Assert.AreEqual(0, first.Removes);
        first.StyleClasses.Add("active"); Assert.AreEqual("active", button.Content);
        DrawingTree.MoveVisual(button, second.Children, 0);
        Assert.AreEqual(adds, outer.Adds); Assert.AreEqual(0, outer.Removes);
        Assert.AreEqual(1, first.Removes); Assert.IsNull(button.Content);
        second.StyleClasses.Add("active"); Assert.AreEqual("active", button.Content);
        lease.Dispose(); Assert.AreEqual(1, outer.Removes); Assert.AreEqual(1, second.Removes);
    }

    [TestMethod]
    public void RetainedAncestorSubscriptionsUseIdentityNotCustomValueEquality()
    {
        using var outer = new DrawingPanel(); using var first = new EqualParent(); using var second = new EqualParent();
        using var button = new DrawingButton();
        outer.Children.Add(first); outer.Children.Add(second); first.Children.Add(button);
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(
            DrawingStyleSelector.ForType<DrawingButton>().DescendantOf(DrawingStyleSelector.ForClass("active")),
            [new DrawingStyleSetter(DrawingButton.ContentProperty, "active")])]);
        using var lease = sheet.Attach(button);
        Assert.AreEqual(1, first.Adds); Assert.AreEqual(0, second.Adds);
        DrawingTree.MoveVisual(button, second.Children, 0);
        Assert.AreEqual(1, first.Removes); Assert.AreEqual(1, second.Adds);
        second.StyleClasses.Add("active"); Assert.AreEqual("active", button.Content);
        second.StyleClasses.Clear(); Assert.IsNull(button.Content);
        first.StyleClasses.Add("active"); Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void VariableMatchingDoesNotReadSetterOnlyStatesAndDeclarationsStayLive()
    {
        using var button = new Button();
        var rules = Enumerable.Range(0, 100).Select(_ => new DrawingStyleRule(
            DrawingStyleSelector.ForState("disabled"), [new DrawingStyleSetter(DrawingButton.ContentProperty, "unused")])).ToList();
        rules.Add(new DrawingStyleRule(DrawingStyleSelector.ForClass("active"), Array.Empty<DrawingStyleSetter>(),
            variables: [new DrawingStyleVariable("--caption", "active")]));
        var sheet = new DrawingStyleSheet(rules);
        button.StateReads = 0;
        Assert.AreEqual(0, sheet.MatchVariables(button, null).Count);
        Assert.AreEqual(0, button.StateReads);
        button.StyleClasses.Add("active");
        Assert.AreEqual(100, sheet.MatchVariables(button, null).Single().DeclarationOrder);
        Assert.AreEqual(0, button.StateReads);
        var consumer = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
            [new DrawingStyleSetter(DrawingButton.ContentProperty, new DrawingStyleVariableReference("--caption", "fallback"))])]);
        using var declarations = sheet.Attach(button); using var values = consumer.Attach(button);
        Assert.AreEqual("active", button.Content);
        button.StyleClasses.Clear(); Assert.AreEqual("fallback", button.Content);
    }

    [TestMethod]
    public void DynamicTreeBindingReReadsSameSourceAndFollowsChangedResourceAncestry()
    {
        using var first = new DrawingPanel(); using var second = new DrawingPanel();
        using var source = new DrawingButton(); using var target = new DrawingButton();
        first.Resources["fallback"] = "first"; second.Resources["fallback"] = "second";
        first.Children.Add(target); DrawingTree.SetTemplatedParent(target, source);
        var reads = 0;
        using var observer = new DrawingSourceObserver(target, DrawingButton.ContentProperty,
            DrawingSourceReference.TemplatedParent, _ => { reads++; return null; }, nameof(DrawingButton.Content),
            new DrawingBindingValueOptions(false, null, true, new DrawingBindingDynamicResource("fallback", typeof(string))),
            (hasValue, value) => { if (hasValue) target.Content = (string?)value; });
        Assert.AreEqual("first", target.Content);
        var before = reads; target.OnAncestryChanged(); Assert.AreEqual(before + 1, reads);
        DrawingTree.MoveVisual(target, second.Children, 0); Assert.AreEqual("second", target.Content);
        before = reads; first.Resources["fallback"] = "old"; Assert.AreEqual(before, reads);
        second.Resources["fallback"] = "new"; Assert.AreEqual("new", target.Content);
        observer.Dispose(); before = reads; second.Resources["fallback"] = "detached";
        source.Content = "ignored"; Assert.AreEqual(before, reads);
    }
}
