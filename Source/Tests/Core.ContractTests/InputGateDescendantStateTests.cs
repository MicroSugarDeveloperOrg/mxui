using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Controls whose IsInputEnabled depends on more than IsEnabled must tell their descendants (content and
/// template parts) when that changes, so the descendants' :disabled styles re-match.</summary>
[TestClass]
public sealed class InputGateDescendantStateTests
{
    private sealed class Host : IDisposable
    {
        public DrawingScene Scene { get; } = new(null);
        private readonly IDisposable _styles;
        public Host(IDrawingElement content)
        {
            _styles = AntDesignStyles.Attach(Scene);
            var stack = new DrawingStack(); stack.Children.Add(content); Scene.Content = stack; Scene.OnLoaded(); Layout();
        }
        public void Layout() { Scene.Measure(600, 400); Scene.Arrange(new Rect(0, 0, 600, 400)); Scene.UpdateLayout(); }
        public void Dispose() { _styles.Dispose(); Scene.Dispose(); }
    }

    private static IEnumerable<DrawingButton> ContentButtons(IDrawingElement root)
    {
        if (root is DrawingButton button) yield return button;
        else if (root is IDrawingContainer container)
            foreach (var child in container.Children)
                foreach (var nested in ContentButtons(child)) yield return nested;
    }

    private sealed class CountingButton : DrawingButton
    {
        public int Notifications { get; private set; }
        protected override void OnEffectiveInputStateChanged()
        {
            Notifications++;
            base.OnEffectiveInputStateChanged();
        }
    }

    private static IDisposable TrackDisabledButtons(DrawingControl owner) =>
        new DrawingStyleSheet([new DrawingStyleRule(
            DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.ForState("disabled")),
            [new DrawingStyleSetter(DrawingElement.OpacityProperty, .5)])]).AttachScope(owner);

    [TestMethod, DataRow(false), DataRow(true)]
    public void AttachedRowsUseCurrentItemStateAfterInsertionAndReattachment(bool tabs)
    {
        var items = new System.Collections.ObjectModel.ObservableCollection<string> { "first" };
        DrawingListBox list = tabs ? new DrawingTabStrip() : new DrawingListBox();
        list.ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingStack { Orientation = Orientation.Horizontal });
        list.ItemsSource = items;
        list.ItemTemplate = new DrawingDataTemplate(value => new CountingButton { Content = value });
        list.ItemEnabledSelector = value => !Equals(value, "off");
        using var host = new Host(list);
        using var styles = TrackDisabledButtons(list);

        void Check()
        {
            host.Layout();
            var rows = list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter").Items!.ItemContainers;
            Assert.AreEqual(items.Count, rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                var button = ContentButtons(rows[i]).Single();
                var enabled = list.IsItemEnabled(i);
                Assert.AreEqual(items[i], button.Content);
                Assert.AreEqual(enabled, button.IsEffectivelyEnabled);
                Assert.AreEqual(enabled ? 1d : .5, button.Opacity, $"{items[i]} at {i}");
            }
        }

        Check();
        items.Add("one"); Check();
        foreach (var value in new[] { "two", "off", "three", "four" }) items.Add(value);
        Check();
        items.Insert(0, "head"); Check();
        items.Remove("one"); Check();
        items.Add("one"); Check();
        var first = ContentButtons(list).OfType<CountingButton>().First();
        var before = first.Notifications;
        list.ItemEnabledSelector = value => !Equals(value, "off");
        Check();
        Assert.AreEqual(before, first.Notifications, "Unchanged input gates must not walk descendants.");
        list.ItemEnabledSelector = null; Check();
        list.ItemEnabledSelector = value => Equals(value, "first"); Check();
    }

    // Keep the row free of theme contributions that would make it ineligible for pooling.
    private sealed class RecyclingList : DrawingListBox
    {
        protected internal override DrawingListBoxItem CreateItemContainer() => new()
        {
            Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(),
                context => context.RegisterName("PART_ContentPresenter", context.Root))
        };
    }

    [TestMethod]
    public void RecycledRowsRefreshTheirChildButtons()
    {
        using var list = new RecyclingList
        {
            Template = new DrawingControlTemplate(_ => new DrawingListBoxPresenter(),
                context => context.RegisterName("PART_ItemsPresenter", context.Root)),
            ItemsSource = Enumerable.Range(0, 100).ToArray(), Height = 96, ItemExtent = 32,
            ItemEnabledSelector = value => (int)value! < 50,
            ItemTemplate = new DrawingDataTemplate(value => new DrawingButton { Content = value })
        };
        using var styles = TrackDisabledButtons(list);
        void Layout()
        {
            list.Measure(210, 96);
            list.Arrange(new Rect(0, 0, 210, 96));
            list.UpdateLayout();
        }
        Layout();
        var rows = list.TemplateNameScope!.Get<DrawingListBoxPresenter>("PART_ItemsPresenter").Items!;
        var initial = rows.ItemContainers.ToArray();
        list.ScrollIntoView(90); Layout();
        Assert.IsTrue(rows.RealizationStart > 50);
        Check(.5);
        list.ScrollIntoView(0); Layout();
        Assert.IsTrue(rows.ItemContainers.Intersect(initial).Any(), "The test must reuse a row.");
        Check(1);

        void Check(double opacity)
        {
            Assert.IsTrue(rows.ItemContainers.Count > 0);
            foreach (var row in rows.ItemContainers)
                Assert.AreEqual(opacity, ContentButtons(row).Single().Opacity);
        }
    }

    [TestMethod]
    public void StepEnabledStateReachesTemplateContent()
    {
        var step = new DrawingStep { Title = "One" };
        var steps = new DrawingSteps { ItemsSource = new[] { step }, ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton()) };
        using var host = new Host(steps);
        using var styles = TrackDisabledButtons(steps);
        Assert.AreEqual(1d, ContentButtons(steps).Single().Opacity);
        step.IsEnabled = false; host.Layout();
        Assert.AreEqual(.5, ContentButtons(steps).Single().Opacity);
        step.IsEnabled = true; host.Layout();
        Assert.AreEqual(1d, ContentButtons(steps).Single().Opacity);
    }

    // Records published :disabled transitions of one control.
    private sealed class DisabledLog
    {
        public readonly List<bool> Changes = new();
        public DisabledLog(DrawingControl control)
            => ((IStyleable)control).StyleChanged += (_, e) => { if (e is DrawingStyleStateChange change && change.Changes("disabled")) Changes.Add(!change.Previous.Contains("disabled")); };
    }

    [TestMethod, DataRow("alert"), DataRow("tag")]
    public void ClosingRepublishesTheCloseButtonState(string kind)
    {
        DrawingControl owner = kind == "alert" ? new DrawingAlert { Header = "Title", IsClosable = true } : new DrawingTag { Content = "Tag", IsClosable = true };
        using var host = new Host(owner);
        var close = DrawingTemplatedControl.EnumerateGeneratedTree(owner).OfType<DrawingButton>().First();
        var log = new DisabledLog(close); host.Layout();
        if (owner is DrawingAlert alert) alert.IsClosed = true; else ((DrawingTag)owner).IsClosed = true;
        host.Layout();
        CollectionAssert.AreEqual(new[] { true }, log.Changes, "A closed " + kind + " disables its close button.");
    }

    [TestMethod]
    public void ClosingPopupRepublishesItsControlsInputState()
    {
        var button = new DrawingButton { Content = "Inside" };
        var anchor = new DrawingButton { Content = "Anchor" };
        using var host = new Host(anchor); host.Scene.AnimationsEnabled = true; host.Scene.IsReducedMotionPreferred = false;
        var box = new DrawingOverlayMessageBox { Title = "t", Content = button, Buttons = MessageBoxButtons.Ok };
        Assert.IsTrue(box.Show(anchor)); host.Layout();
        var log = new DisabledLog(button); host.Layout();
        box.Close(false); host.Layout();
        Assert.IsTrue(box.IsClosing, "The overlay animates its exit.");
        CollectionAssert.AreEqual(new[] { true }, log.Changes, "A closing popup is input-disabled; content it does not own by IsEnabled must still publish :disabled.");
    }

    [TestMethod]
    public void DisablingAStepRepublishesItsItemState()
    {
        var first = new DrawingStep { Title = "One" }; var second = new DrawingStep { Title = "Two" };
        var steps = new DrawingSteps { ItemsSource = new[] { first, second } };
        using var host = new Host(steps);
        var item = DrawingTemplatedControl.EnumerateGeneratedTree(steps).OfType<DrawingStepsItem>().First(i => ReferenceEquals(i.Item, second));
        var log = new DisabledLog(item); host.Layout();
        second.IsEnabled = false; host.Layout();
        CollectionAssert.AreEqual(new[] { true }, log.Changes);
    }
}
