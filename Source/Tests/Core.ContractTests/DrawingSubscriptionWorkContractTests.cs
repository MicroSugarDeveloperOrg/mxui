using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingSubscriptionWorkContractTests
{
    private sealed class Model : INotifyPropertyChanged
    {
        private PropertyChangedEventHandler? _changed;
        public int Adds, Removes, Reads;
        public string? Caption;
        public Model? Child;
        public Action? Adding;
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { Adds++; _changed += value; Adding?.Invoke(); }
            remove { Removes++; _changed -= value; }
        }
        public int Subscribers => _changed?.GetInvocationList().Length ?? 0;
        public void Raise(string? name) => _changed?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private static DrawingBindingPathSegment ChildPath() => new(typeof(Model), source =>
    { var model = (Model)source; model.Reads++; return model.Child; }, nameof(Model.Child));
    private static DrawingBindingPathSegment CaptionPath() => new(typeof(Model), source =>
    { var model = (Model)source; model.Reads++; return model.Caption; }, nameof(Model.Caption),
        static (source, value) => { var model = (Model)source; model.Caption = (string?)value; model.Raise(nameof(Model.Caption)); });

    private static void Bind(DrawingTextBlock target, bool treeSource, DrawingBindingValueOptions? options = null,
        params DrawingBindingPathSegment[] path)
    {
        if (path.Length == 0) path = [ChildPath(), CaptionPath()];
        if (treeSource)
            target.SetSourceBinding(DrawingTextBlock.TextProperty, DrawingSourceReference.Self, options,
                new DrawingBindingPathSegment(typeof(DrawingElement), static source => ((DrawingElement)source).DataContext,
                    nameof(DrawingElement.DataContext)), path);
        else target.SetDataContextBinding(DrawingTextBlock.TextProperty, options, path);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void StablePathReusesLeasesButStillReadsAndConverts(bool treeSource)
    {
        var leaf = new Model { Caption = "value" }; var root = new Model { Child = leaf };
        using var target = new DrawingTextBlock { Theme = null, DataContext = root };
        var suffix = "a"; var converts = 0;
        Bind(target, treeSource, new(false, null, false, null,
            new DrawingBindingValueConverter(value => { converts++; return value + suffix; })));
        Assert.AreEqual("valuea", target.Text); suffix = "b";
        var saved = RenderPerformanceDiagnostics.Sink; var subscribes = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) => { if (stage == "Binding.Path.Subscribe") subscribes++; };
        try
        {
            var reads = root.Reads;
            for (var i = 0; i < 20; i++) leaf.Raise(i % 2 == 0 ? nameof(Model.Caption) : "");
            Assert.AreEqual("valueb", target.Text); Assert.IsTrue(converts >= 21); Assert.IsTrue(root.Reads >= reads + 20);
            Assert.AreEqual(0, subscribes); Assert.AreEqual(1, root.Adds); Assert.AreEqual(1, leaf.Adds);
            Assert.AreEqual(0, root.Removes); Assert.AreEqual(0, leaf.Removes);
            var next = new Model { Caption = "new" }; root.Child = next; root.Raise(nameof(Model.Child));
            Assert.AreEqual("newb", target.Text); Assert.AreEqual(1, root.Adds); Assert.AreEqual(1, leaf.Removes);
            Assert.AreEqual(1, next.Adds); leaf.Caption = "stale"; leaf.Raise(null); Assert.AreEqual("newb", target.Text);
            target.ClearBinding(DrawingTextBlock.TextProperty);
            Assert.AreEqual(0, root.Subscribers); Assert.AreEqual(0, next.Subscribers);
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReentrantConverterAndSubscriptionNotificationSettleWithoutChurn(bool treeSource)
    {
        var leaf = new Model { Caption = "initial" }; var root = new Model { Child = leaf };
        leaf.Adding = () => leaf.Raise(nameof(Model.Caption));
        using var target = new DrawingTextBlock { Theme = null, DataContext = root };
        var armed = true;
        Bind(target, treeSource, new(false, null, false, null, new DrawingBindingValueConverter(value =>
        {
            if (armed) { armed = false; leaf.Caption = "final"; leaf.Raise(nameof(Model.Caption)); }
            return value;
        })));
        Assert.AreEqual("final", target.Text); Assert.AreEqual(1, leaf.Adds); Assert.AreEqual(1, root.Adds);
        Assert.AreEqual(1, leaf.Subscribers);
        leaf.Caption = "updated"; leaf.Raise(nameof(Model.Caption)); Assert.AreEqual("updated", target.Text);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UnresolvedOrFailedIntermediateDropsOldSuffixAndRecovers(bool treeSource)
    {
        var leaf = new Model { Caption = "initial" }; var root = new Model { Child = leaf };
        using var target = new DrawingTextBlock { Theme = null, DataContext = root };
        var fail = false;
        Bind(target, treeSource, new(true, "fallback", false, null),
            new DrawingBindingPathSegment(typeof(Model), source => fail ? throw new FormatException("invalid child") : ((Model)source).Child,
                nameof(Model.Child)), CaptionPath());
        fail = true; root.Raise(nameof(Model.Child)); Assert.AreEqual(0, leaf.Subscribers);
        Assert.IsTrue(target.HasValidationErrors); Assert.AreEqual(1, root.Subscribers);
        fail = false; root.Child = null; root.Raise(nameof(Model.Child));
        Assert.AreEqual("fallback", target.Text); Assert.IsFalse(target.HasValidationErrors);
        root.Child = leaf; root.Raise(nameof(Model.Child)); Assert.AreEqual("initial", target.Text);
        target.DataContext = new object(); Assert.AreEqual(0, root.Subscribers); Assert.AreEqual(0, leaf.Subscribers);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DynamicResourcesKeepCommonSubscriptionOrderAndReleaseDepartedScopes(bool treeSource)
    {
        using var first = new DrawingPanel { Theme = null }; using var second = new DrawingPanel { Theme = null };
        using var target = new DrawingTextBlock { Theme = null, DataContext = new Model() }; first.Children.Add(target);
        first.Resources["empty"] = "old"; second.Resources["empty"] = "second";
        Bind(target, treeSource, new(false, null, true, new DrawingBindingDynamicResource("empty", typeof(string))), CaptionPath());
        string? observed = null;
        first.Resources.Changed += (_, args) => { if (Equals(args.Key, "empty")) observed = target.Text; };
        for (var i = 0; i < 20; i++) target.OnAncestryChanged();
        first.Resources["empty"] = "new"; Assert.AreEqual("new", observed);
        first.Children.Remove(target); second.Children.Add(target); Assert.AreEqual("second", target.Text);
        first.Resources["empty"] = "departed"; Assert.AreEqual("second", target.Text);
        second.Resources["empty"] = "live"; Assert.AreEqual("live", target.Text);
        target.ClearBinding(DrawingTextBlock.TextProperty); second.Resources["empty"] = "released"; Assert.IsNull(target.Text);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ClearingBindingInsideGetterDoesNotLeaveNewLeases(bool treeSource)
    {
        var model = new Model { Caption = "initial" };
        using var target = new DrawingTextBlock { Theme = null, DataContext = model };
        var armed = false;
        Bind(target, treeSource, null, new DrawingBindingPathSegment(typeof(Model), source =>
        {
            if (armed) target.ClearBinding(DrawingTextBlock.TextProperty);
            return ((Model)source).Caption;
        }, nameof(Model.Caption)));
        armed = true; model.Raise(nameof(Model.Caption));
        Assert.AreEqual(0, model.Subscribers); Assert.IsNull(target.Text);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OneWayToSourceObservesPrefixButNotTerminalAndWritesNewTerminal(bool treeSource)
    {
        var first = new Model(); var root = new Model { Child = first };
        using var target = new DrawingTextBlock { Theme = null, Text = "edit", DataContext = root };
        Bind(target, treeSource, new(false, null, false, null, mode: BindingMode.OneWayToSource));
        Assert.AreEqual("edit", first.Caption); Assert.AreEqual(0, first.Subscribers); Assert.AreEqual(1, root.Adds);
        var second = new Model(); root.Child = second; root.Raise(nameof(Model.Child));
        Assert.AreEqual("edit", second.Caption); target.Text = "new"; Assert.AreEqual("new", second.Caption);
        Assert.AreEqual("edit", first.Caption); Assert.AreEqual(0, second.Subscribers); Assert.AreEqual(1, root.Adds);
    }

    [TestMethod]
    public void OffscreenRecycledBindingsReleaseOldModelsAndRebindLatestData()
    {
        var models = Enumerable.Range(0, 4).Select(i => new Model { Caption = "row " + i }).ToArray();
        using var items = new DrawingSpatialItemsControl { Theme = null, ItemsSource = models, ContainerRecycleLimit = 2,
            ItemTemplate = new DrawingRecyclingDataTemplate(_ =>
            {
                var text = new DrawingTextBlock { Theme = null }; Bind(text, false, null, CaptionPath()); return text;
            }, static (_, _) => { }, static _ => { }) };
        items.SetRealizationIndexes(new[] { 0 }); var container = items.ItemContainers[0]; var first = (DrawingTextBlock)container.TemplateRoot!;
        Assert.AreEqual("row 0", first.Text); Assert.AreEqual(1, models[0].Subscribers);
        items.SetRealizationIndexes(new[] { 1 }); Assert.IsFalse(first.IsDisposed); Assert.AreEqual(0, models[0].Subscribers);
        items.SetRealizationIndexes(new[] { 2 }); Assert.AreSame(container, items.ItemContainers[0]); Assert.AreEqual("row 2", first.Text);
        models[0].Caption = "stale"; models[0].Raise(null); Assert.AreEqual("row 2", first.Text);
        models[2].Caption = "live"; models[2].Raise(null); Assert.AreEqual("live", first.Text);
        items.Dispose(); Assert.IsTrue(first.IsDisposed); Assert.IsTrue(models.All(model => model.Subscribers == 0));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AbandonedBinding(Model model, bool treeSource)
    {
        var target = new DrawingTextBlock { Theme = null, DataContext = model }; Bind(target, treeSource, null, CaptionPath());
        for (var i = 0; i < 5; i++) model.Raise(nameof(Model.Caption));
        return new WeakReference(target);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RetainedWeakLeasesDoNotMakeLongLivedModelsOwnControls(bool treeSource)
    {
        var model = new Model { Caption = "value" }; var weak = AbandonedBinding(model, treeSource);
        for (var i = 0; i < 3 && weak.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive); model.Raise(null); Assert.AreEqual(0, model.Subscribers); GC.KeepAlive(model);
    }

    [TestMethod]
    public void StableStyleAncestorsAvoidListRebuildButMatchingAndPositionsStayLive()
    {
        using var root = new DrawingPanel { Theme = null }; using var row = new DrawingPanel { Theme = null };
        using var target = new DrawingButton { Theme = null }; root.Children.Add(row); row.Children.Add(target);
        row.StyleClasses.Add("row");
        var selector = DrawingStyleSelector.ForType<DrawingButton>().DescendantOf(DrawingStyleSelector.ForClass("row"))
            .And(DrawingStyleSelector.NthChild(2, 1));
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(selector, [new DrawingStyleSetter(DrawingElement.WidthProperty, 37d)])]).Attach(target);
        var saved = RenderPerformanceDiagnostics.Sink; var rewires = 0; var refreshes = 0;
        RenderPerformanceDiagnostics.Sink = (stage, _, _) =>
        { if (stage == "Styles.Ancestors.Rewire") rewires++; if (stage == "Styles.Cascade.Refresh") refreshes++; };
        try
        {
            for (var i = 0; i < 20; i++) target.OnAncestryChanged();
            Assert.AreEqual(0, rewires); Assert.IsTrue(refreshes >= 20); Assert.AreEqual(37d, target.Width);
            using var sibling = new DrawingButton { Theme = null }; row.Children.Insert(0, sibling); Assert.IsTrue(double.IsNaN(target.Width));
            row.Children.Remove(sibling); Assert.AreEqual(37d, target.Width);
            row.StyleClasses.Remove("row"); Assert.IsTrue(double.IsNaN(target.Width));
            row.StyleClasses.Add("row"); Assert.AreEqual(37d, target.Width);
            root.Children.Remove(row); target.OnAncestryChanged(); Assert.IsTrue(rewires > 0);
            styles.Dispose(); row.StyleClasses.Clear(); Assert.IsTrue(double.IsNaN(target.Width));
        }
        finally { RenderPerformanceDiagnostics.Sink = saved; }
    }

    [TestMethod]
    public void InvalidDynamicResourceSourceReleasesModelSubscriptionsBeforeRecovery()
    {
        using var root = new DrawingPanel { Theme = null };
        var model = new Model { Caption = "old" }; root.Resources["model"] = model;
        using var target = new DrawingTextBlock { Theme = null }; root.Children.Add(target);
        target.SetBinding(DrawingTextBlock.TextProperty, new DrawingDataContextBinding(
            new DrawingBindingResourceSource("model", typeof(Model), isDynamic: true), null, CaptionPath()));
        Assert.AreEqual("old", target.Text);
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Resources["model"] = "wrong type");
        Assert.AreEqual(0, model.Subscribers);
        var latest = new Model { Caption = "new" }; root.Resources["model"] = latest;
        Assert.AreEqual("new", target.Text); Assert.AreEqual(1, latest.Subscribers);
        target.ClearBinding(DrawingTextBlock.TextProperty); Assert.AreEqual(0, latest.Subscribers);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NonSettlingConverterIsBoundedAndBindingCanRecover(bool treeSource)
    {
        var model = new Model { Caption = "initial" };
        using var target = new DrawingTextBlock { Theme = null, DataContext = model };
        var cycle = false; var calls = 0;
        Bind(target, treeSource, new(false, null, false, null, new DrawingBindingValueConverter(value =>
        { calls++; if (cycle) model.Raise(nameof(Model.Caption)); return value; })), CaptionPath());
        cycle = true; calls = 0;
        Assert.ThrowsExactly<InvalidOperationException>(() => model.Raise(nameof(Model.Caption)));
        Assert.IsTrue(calls <= 17); Assert.AreEqual(1, model.Subscribers);
        cycle = false; model.Caption = "recovered"; model.Raise(nameof(Model.Caption)); Assert.AreEqual("recovered", target.Text);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TemplatePathKeepsPriorityAndFailedReplacementKeepsOldLeases(bool treeSource)
    {
        var leaf = new Model { Caption = "initial" }; var model = new Model { Child = leaf };
        using var owner = new DrawingTemplatedControl { Theme = null, DataContext = model };
        DrawingControlTemplate Template() => new(_ => new DrawingTextBlock { Theme = null }, context =>
        {
            var root = (DrawingTextBlock)context.Root;
            if (treeSource) context.BindSource(root, DrawingTextBlock.TextProperty, DrawingSourceReference.Self, null,
                new DrawingBindingPathSegment(typeof(DrawingElement), static source => ((DrawingElement)source).DataContext,
                    nameof(DrawingElement.DataContext)), ChildPath(), CaptionPath());
            else context.BindDataContext(root, DrawingTextBlock.TextProperty, null, ChildPath(), CaptionPath());
        });
        owner.Template = Template(); var part = (DrawingTextBlock)owner.TemplateRoot!;
        Assert.AreEqual("initial", part.Text); part.Text = "local";
        for (var i = 0; i < 20; i++) { leaf.Caption = "latest"; leaf.Raise(nameof(Model.Caption)); }
        Assert.AreEqual("local", part.Text); part.ClearValue(DrawingTextBlock.TextProperty);
        Assert.AreEqual("latest", part.Text); Assert.AreEqual(1, model.Adds); Assert.AreEqual(1, leaf.Adds);
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Template = new DrawingControlTemplate(_ =>
            throw new InvalidOperationException("factory")));
        Assert.AreSame(part, owner.TemplateRoot); Assert.AreEqual(1, leaf.Subscribers);
        owner.Template = Template(); Assert.IsTrue(part.IsDisposed); Assert.AreEqual(1, leaf.Subscribers);
        owner.Template = null; Assert.AreEqual(0, leaf.Subscribers); Assert.AreEqual(0, model.Subscribers);
    }

    [TestMethod]
    public void TemplateOwnerChangeRewiresEvenWhenLogicalAncestorsStayTheSame()
    {
        using var root = new DrawingPanel { Theme = null };
        using var first = new DrawingTemplatedControl { Theme = null };
        using var second = new DrawingTemplatedControl { Theme = null };
        using var part = new DrawingTextBlock { Theme = null }; root.Children.Add(part);
        first.StyleClasses.Add("owner");
        DrawingTree.SetTemplateOwner(part, first); DrawingTree.SetTemplatedParent(part, first);
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(
            DrawingStyleSelector.ForType<DrawingTextBlock>().TemplateOf(DrawingStyleSelector.ForClass("owner")),
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 37d)])]).Attach(part);
        Assert.AreEqual(37d, part.Width);
        DrawingTree.SetTemplateOwner(part, second); DrawingTree.SetTemplatedParent(part, second);
        Assert.AreSame(root, part.LogicalParent); Assert.IsTrue(double.IsNaN(part.Width));
        second.StyleClasses.Add("owner"); Assert.AreEqual(37d, part.Width);
        first.StyleClasses.Clear(); Assert.AreEqual(37d, part.Width);
        second.StyleClasses.Clear(); Assert.IsTrue(double.IsNaN(part.Width));
    }
}
