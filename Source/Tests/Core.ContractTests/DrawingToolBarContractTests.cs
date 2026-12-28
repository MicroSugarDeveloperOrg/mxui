using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingToolBarContractTests
{
    private sealed class Source : IEnumerable, INotifyCollectionChanged
    {
        public ObservableCollection<object?> Data { get; } = new();
        public int Enumerations, Subscribers;
        private NotifyCollectionChangedEventHandler? _changed;
        public event NotifyCollectionChangedEventHandler? CollectionChanged
        { add { _changed += value; Subscribers++; } remove { _changed -= value; Subscribers--; } }
        public Source(params object?[] items)
        { foreach (var item in items) Data.Add(item); Data.CollectionChanged += (_, e) => _changed?.Invoke(this, e); }
        public IEnumerator GetEnumerator() { Enumerations++; return Data.GetEnumerator(); }
    }
    private static void Layout(DrawingToolBar bar, double width, double height = 44)
    { bar.Width = width; bar.Height = height; bar.Measure(width, height); bar.Arrange(new Rect(0, 0, width, height)); }

    [TestMethod]
    public void IndexedSourceChangesRetainContainersAndEnumerateOnlyForReset()
    {
        using var bar = new DrawingToolBar(); var a = new object(); var b = new object(); var c = new object();
        var source = new Source(a, b); var factories = 0;
        bar.ItemTemplate = new DrawingDataTemplate(_ => { factories++; return new DrawingButton { Width = 80, Height = 40 }; });
        bar.ItemsSource = source;
        var first = bar.Items[0]; var second = bar.Items[1];
        Assert.AreEqual(1, source.Enumerations); Assert.AreEqual(2, factories); Assert.AreEqual(1, source.Subscribers);
        source.Data.Insert(1, c); var inserted = bar.Items[1];
        Assert.AreEqual(3, factories); Assert.AreSame(first, bar.Items[0]); Assert.AreSame(second, bar.Items[2]);
        source.Data.Move(2, 0); Assert.AreSame(second, bar.Items[0]); Assert.AreSame(first, bar.Items[1]);
        source.Data.Remove(c); Assert.IsTrue(inserted.IsDisposed); Assert.AreEqual(1, source.Enumerations);
        source.Data[1] = new object(); Assert.IsTrue(first.IsDisposed); Assert.AreSame(second, bar.Items[0]); Assert.AreEqual(4, factories);
        source.Data.Clear(); Assert.IsTrue(second.IsDisposed); Assert.AreEqual(2, source.Enumerations); Assert.AreEqual(0, bar.Items.Count);
        bar.ItemsSource = null; Assert.AreEqual(0, source.Subscribers);
    }

    [TestMethod]
    public void ResizeAndPopupReuseTemplatesAndKeepLogicalOwnership()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var bar = new DrawingToolBar();
        var source = new Source(new object(), new object(), new object()); var factories = 0;
        bar.ItemTemplate = new DrawingDataTemplate(_ => { factories++; return new DrawingButton { Content = "Command", Width = 90, Height = 40 }; });
        bar.ItemsSource = source; scene.Children.Add(bar); scene.Arrange(new Rect(0, 0, 600, 300)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        Layout(bar, 240); Assert.IsTrue(bar.HasOverflowItems); Assert.AreEqual(1, bar.OverflowItems.Count,
            $"bar={bar.LayoutRect}, root={bar.TemplateRoot!.LayoutRect}, strip={bar.TemplateNameScope!.Get<DrawingToolBarPresenter>("PART_ItemsPresenter").LayoutRect}; desired={string.Join(",", bar.Items.Select(item => item.DesiredSize))}");
        var mountedEnumerations = source.Enumerations;
        var overflow = bar.OverflowItems[0]; Assert.AreSame(bar, overflow.LogicalParent); Assert.IsNull(overflow.VisualParent);
        bar.IsOverflowOpen = true; Assert.IsTrue(bar.IsOverflowOpen); Assert.IsInstanceOfType<DrawingToolBarOverflowPresenter>(overflow.VisualParent);
        bar.IsOverflowOpen = false; Assert.IsNull(overflow.VisualParent); Assert.IsFalse(overflow.IsDisposed);
        for (var i = 0; i < 40; i++) Layout(bar, i % 2 == 0 ? 120 : 440);
        Assert.AreEqual(3, factories); Assert.AreEqual(mountedEnumerations, source.Enumerations); Assert.IsFalse(bar.HasOverflowItems);
        foreach (var item in bar.Items) { Assert.AreSame(bar, item.LogicalParent); Assert.IsInstanceOfType<DrawingToolBarPresenter>(item.VisualParent); }
        bar.Template = null;
        foreach (var item in bar.Items) { Assert.IsFalse(item.IsDisposed); Assert.IsNull(item.VisualParent); Assert.AreSame(bar, item.LogicalParent); }
        var generated = bar.Items.ToArray(); bar.Dispose(); Assert.IsTrue(generated.All(item => item.IsDisposed)); Assert.AreEqual(0, source.Subscribers);
    }

    [TestMethod]
    public void ModesHiddenItemsAndVerticalOverflowUseTheSameBorrowedNodes()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var bar = new DrawingToolBar();
        using var auto = new DrawingButton { Width = 90, Height = 40 };
        using var never = new DrawingButton { Width = 90, Height = 40 };
        using var always = new DrawingButton { Width = 90, Height = 40 };
        DrawingToolBar.SetOverflowMode(never, DrawingToolBarOverflowMode.Never); DrawingToolBar.SetOverflowMode(always, DrawingToolBarOverflowMode.Always);
        bar.Items.Add(auto); bar.Items.Add(never); bar.Items.Add(always); scene.Children.Add(bar); scene.Arrange(new Rect(0, 0, 600, 400)); scene.OnLoaded();
        Layout(bar, 160); Assert.AreEqual(2, bar.OverflowItems.Count); Assert.IsInstanceOfType<DrawingToolBarPresenter>(never.VisualParent);
        Layout(bar, 500); Assert.AreEqual(1, bar.OverflowItems.Count); Assert.AreSame(always, bar.OverflowItems[0]);
        always.IsVisible = false; Layout(bar, 500); Assert.IsFalse(bar.HasOverflowItems);
        always.IsVisible = true; bar.Orientation = Orientation.Vertical; Layout(bar, 120, 100); Assert.AreEqual(2, bar.OverflowItems.Count);
        bar.IsOverflowOpen = true; Assert.IsTrue(bar.IsOverflowOpen);
        bar.Items.Remove(always); Layout(bar, 120, 100); Assert.IsFalse(always.IsDisposed); Assert.IsNull(always.VisualParent); Assert.IsNull(always.LogicalParent);
        bar.IsEnabled = false; Assert.IsFalse(bar.IsOverflowOpen);
        bar.Dispose(); Assert.IsFalse(never.IsDisposed); Assert.IsNull(never.VisualParent); Assert.IsNull(never.LogicalParent);
    }

    [TestMethod]
    public void SourceAndAuthoredItemsAreExclusiveAndBorrowedSourceIsNeverDisposed()
    {
        using var bar = new DrawingToolBar(); using var borrowed = new DrawingButton();
        bar.Items.Add(borrowed);
        bar.ItemsSource = new object[] { "data" }; Assert.IsNull(bar.ItemsSource); Assert.AreSame(borrowed, bar.Items[0]);
        bar.Items.Clear(); var source = new Source(borrowed); bar.ItemsSource = source;
        Assert.ThrowsExactly<InvalidOperationException>(() => bar.Items.Add(new DrawingButton()));
        bar.ItemsSource = null; Assert.IsFalse(borrowed.IsDisposed); Assert.IsNull(borrowed.LogicalParent);
        bar.ItemsSource = source; bar.Dispose(); Assert.IsFalse(borrowed.IsDisposed); Assert.IsNull(borrowed.LogicalParent); Assert.AreEqual(0, source.Subscribers);
    }

    [TestMethod]
    public void DuplicateDataUsesSeparateFactoriesAndFactoryFailureKeepsCommittedItems()
    {
        using var bar = new DrawingToolBar(); var value = new object(); var source = new Source(value, value);
        var factories = 0; var fail = false;
        bar.ItemTemplate = new DrawingDataTemplate(_ => { factories++; if (fail) throw new InvalidOperationException("factory failed"); return new DrawingButton(); });
        bar.ItemsSource = source; var first = bar.Items[0]; var second = bar.Items[1]; Assert.AreNotSame(first, second);
        bar.RefreshItems(); Assert.AreEqual(2, factories);
        fail = true; Assert.ThrowsExactly<InvalidOperationException>(() => source.Data.Add(new object()));
        Assert.AreEqual(2, bar.Items.Count); Assert.AreSame(first, bar.Items[0]); Assert.IsFalse(first.IsDisposed);
        fail = false; bar.RefreshItems(); Assert.AreEqual(3, bar.Items.Count); Assert.AreSame(second, bar.Items[1]);
    }

    [TestMethod]
    public void CollectionNotificationsAfterFactoryFailureResynchronizeFromTheActualSource()
    {
        using var bar = new DrawingToolBar(); var a = new object(); var b = new object(); var source = new Source(a, b); var fail = false;
        bar.ItemTemplate = new DrawingDataTemplate(_ => fail ? throw new InvalidOperationException("factory failed") : new DrawingButton());
        bar.ItemsSource = source; var first = bar.Items[0];
        fail = true; Assert.ThrowsExactly<InvalidOperationException>(() => source.Data.Add(new object())); Assert.AreEqual(2, bar.Items.Count);
        fail = false; source.Data.Move(0, 1); Assert.AreEqual(3, bar.Items.Count); Assert.AreSame(first, bar.Items[1]); Assert.AreEqual(2, source.Enumerations);
    }

    [TestMethod]
    public void DetachedToolbarCannotLeaveOverflowOpenAndDefaultTemplateReplacementClosesPopup()
    {
        using var detached = new DrawingToolBar(); detached.IsOverflowOpen = true; Assert.IsFalse(detached.IsOverflowOpen);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var bar = new DrawingToolBar();
        using var first = new DrawingButton { Width = 90, Height = 40 }; using var second = new DrawingButton { Width = 90, Height = 40 };
        bar.Items.Add(first); bar.Items.Add(second); scene.Children.Add(bar); scene.Arrange(new Rect(0, 0, 300, 200)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        Layout(bar, 120); bar.IsOverflowOpen = true; var popup = bar.TemplateNameScope!.Get<DrawingFlyout>("PART_OverflowPopup"); Assert.IsTrue(popup.IsOpen);
        bar.Template = null; Assert.IsFalse(bar.IsOverflowOpen); Assert.IsTrue(popup.IsDisposed); Assert.IsFalse(second.IsDisposed); Assert.IsNull(second.VisualParent);
    }

    [TestMethod]
    public void ImplicitTemplateScopeChangesAndValueItemsRetainUnchangedContainers()
    {
        using var scene = new DrawingScene(null); using var bar = new DrawingToolBar();
        var count = 0; var template = new DrawingDataTemplate(_ => { count++; return new DrawingButton(); }, typeof(int));
        scene.DataTemplates.Add(template); scene.Children.Add(bar); var source = new Source(1, 2); bar.ItemsSource = source;
        var first = bar.Items[0]; bar.RefreshItems(); source.Data.Move(0, 1); Assert.AreSame(first, bar.Items[1]); Assert.AreEqual(2, count);
        scene.DataTemplates.Clear(); Assert.IsTrue(first.IsDisposed); Assert.AreEqual(2, bar.Items.Count);
        scene.DataTemplates.Add(template); Assert.AreEqual(4, count);
    }

    [TestMethod]
    public void DisposingDuringFactoryOrLogicalMembershipReleasesSourceAndGeneratedItems()
    {
        foreach (var duringMembership in new[] { false, true })
        {
            var bar = new DrawingToolBar(); var source = new Source(new object()); DrawingButton? generated = null;
            bar.ItemTemplate = new DrawingDataTemplate(_ =>
            {
                generated = new DrawingButton();
                if (duringMembership) generated.AncestryChanged += (_, _) => { if (generated.LogicalParent is not null) bar.Dispose(); };
                else bar.Dispose();
                return generated;
            });
            bar.ItemsSource = source;
            Assert.IsTrue(bar.IsDisposed); Assert.IsTrue(generated!.IsDisposed); Assert.IsNull(generated.LogicalParent);
            Assert.AreEqual(0, bar.Items.Count); Assert.AreEqual(0, source.Subscribers);
        }
    }

    [TestMethod]
    public void DisposingFromOverflowNotificationDoesNotLeaveBorrowedVisualsOrPopup()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var bar = new DrawingToolBar();
        using var first = new DrawingButton { Width = 90, Height = 40 }; using var second = new DrawingButton { Width = 90, Height = 40 };
        bar.Items.Add(first); bar.Items.Add(second); scene.Children.Add(bar); scene.Arrange(new Rect(0, 0, 400, 200)); scene.OnLoaded();
        bar.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingToolBar.HasOverflowItems) && bar.HasOverflowItems) bar.Dispose(); };
        Layout(bar, 120); Assert.IsTrue(bar.IsDisposed); Assert.AreEqual(0, bar.Items.Count);
        foreach (var item in new[] { first, second }) { Assert.IsFalse(item.IsDisposed); Assert.IsNull(item.VisualParent); Assert.IsNull(item.LogicalParent); }
    }

    [TestMethod]
    public void KeyboardOverflowUsesSceneFocusAndCloseRestoresTheStrip()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var bar = new DrawingToolBar();
        using var first = new DrawingButton { Width = 90, Height = 40 }; using var second = new DrawingButton { Width = 90, Height = 40 };
        bar.Items.Add(first); bar.Items.Add(second); scene.Children.Add(bar); scene.Arrange(new Rect(0, 0, 400, 200)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        Layout(bar, 160); Assert.IsTrue(first.Focus());
        var open = new KeyEventArgs(Key.Down, ModifierKeys.Alt); scene.OnKeyDown(open); Assert.IsTrue(open.Handled); Assert.IsTrue(bar.IsOverflowOpen); Assert.AreSame(second, scene.FocusedElement);
        var close = new KeyEventArgs(Key.Escape); scene.OnKeyDown(close); Assert.IsFalse(bar.IsOverflowOpen); Assert.AreSame(first, scene.FocusedElement);
    }

    [TestMethod]
    public void CollectionUpdatesWhilePopupIsOpenKeepSurvivingVisualsAndReleaseOnlyRemovedCommands()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var bar = new DrawingToolBar();
        var source = new Source(new object(), new object(), new object()); var factories = 0;
        bar.ItemTemplate = new DrawingDataTemplate(_ => { factories++; return new DrawingButton { Width = 90, Height = 40 }; });
        bar.ItemsSource = source; scene.Children.Add(bar); scene.Arrange(new Rect(0, 0, 400, 240)); scene.OnLoaded();
        Layout(bar, 160); bar.IsOverflowOpen = true; var survivor = bar.Items[2]; var removed = bar.Items[1];
        var mountedEnumerations = source.Enumerations;
        source.Data.RemoveAt(1); Layout(bar, 160); Assert.IsTrue(removed.IsDisposed); Assert.IsTrue(bar.IsOverflowOpen);
        Assert.AreSame(survivor, bar.OverflowItems[0]); Assert.IsInstanceOfType<DrawingToolBarOverflowPresenter>(survivor.VisualParent);
        source.Data.Insert(0, new object()); Layout(bar, 160); Assert.AreEqual(4, factories); Assert.AreEqual(mountedEnumerations, source.Enumerations);
        source.Data.Clear(); Layout(bar, 160); Assert.IsFalse(bar.IsOverflowOpen); Assert.IsFalse(bar.HasOverflowItems); Assert.IsTrue(survivor.IsDisposed);
    }

    [TestMethod]
    public void OverflowMeasurementTracksHiddenCommandsWithoutSubscribingToTheirRenderOnlyChanges()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var bar = new DrawingToolBar();
        using var first = new DrawingButton { Width = 90, Height = 40 }; using var second = new DrawingButton { Width = 90, Height = 40 };
        bar.Items.Add(first); bar.Items.Add(second); scene.Children.Add(bar); scene.Arrange(new Rect(0, 0, 400, 200));
        Layout(bar, 160); Assert.IsTrue(bar.HasOverflowItems);
        second.Width = 30; Layout(bar, 160); Assert.IsFalse(bar.HasOverflowItems);
        DrawingToolBar.SetOverflowMode(second, DrawingToolBarOverflowMode.Always); Layout(bar, 160); Assert.IsTrue(bar.HasOverflowItems);
        second.IsVisible = false; Layout(bar, 160); Assert.IsFalse(bar.HasOverflowItems);
        Assert.ThrowsExactly<InvalidOperationException>(() => bar.SetValue(DrawingToolBar.HasOverflowItemsProperty, true));
    }

    [TestMethod]
    public void SharedXamlExampleUsesGeneratedTemplateCommandAndAttachedPolicyBindings()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        var page = new RenderSampleCommands(); scene.Children.Add(page); scene.Arrange(new Rect(0, 0, 700, 500)); scene.OnLoaded();
        try
        {
            var bar = page.DataCommands; Assert.AreEqual(5, bar.Items.Count);
            Assert.AreEqual(DrawingToolBarOverflowMode.Never, DrawingToolBar.GetOverflowMode((DrawingElement)bar.Items[0]));
            Assert.AreEqual(DrawingToolBarOverflowMode.Always, DrawingToolBar.GetOverflowMode((DrawingElement)bar.Items[4]));
            var initial = bar.Items.ToArray(); Layout(bar, 340); Assert.IsTrue(bar.HasOverflowItems);
            ((DrawingButton)bar.Items[1]).OnClick(); StringAssert.Contains(page.Status.Text!, "打开");
            page.AddTool.OnClick(); Assert.AreEqual(6, bar.Items.Count);
            page.MoveTool.OnClick(); Assert.AreSame(initial[0], bar.Items[5]);
            page.ResizeTool.OnClick(); Layout(bar, 620); Assert.AreEqual(1, bar.OverflowItems.Count);
            page.RemoveTool.OnClick(); Assert.AreEqual(5, bar.Items.Count); Assert.IsTrue(initial[0].IsDisposed);
        }
        finally { page.Dispose(); }
    }

    [TestMethod]
    public void CustomTemplateWithoutOverflowPartsFallsBackToInlinePresentation()
    {
        using var bar = new DrawingToolBar(); using var command = new DrawingButton { Width = 90, Height = 40 };
        DrawingToolBar.SetOverflowMode(command, DrawingToolBarOverflowMode.Always); bar.Items.Add(command);
        bar.Template = new DrawingControlTemplate(_ => new DrawingToolBarPresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root));
        Layout(bar, 100); Assert.IsFalse(bar.HasOverflowItems); Assert.IsInstanceOfType<DrawingToolBarPresenter>(command.VisualParent);
        bar.IsOverflowOpen = true; Assert.IsFalse(bar.IsOverflowOpen);
        bar.Template = null; Assert.IsFalse(command.IsDisposed); Assert.IsNull(command.VisualParent);
    }
}
