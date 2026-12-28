using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomScrollPolicyCacheContractTests
{
    private static DrawingScrollViewer Viewer(IDrawingElement content, out DrawingScrollContentPresenter presenter)
    {
        var part = presenter = new DrawingScrollContentPresenter();
        var viewer = new DrawingScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Template = new DrawingControlTemplate(_ => part, c => c.RegisterName("PART_ContentPresenter", c.Root)) };
        Arrange(viewer);
        return viewer;
    }
    private static void Arrange(DrawingScrollViewer viewer)
    { viewer.Measure(300, 200); viewer.Arrange(new Rect(0, 0, 300, 200)); }

    [TestMethod]
    public void LongWrapUsesSegmentedViewportWithResizeAndSnapHandoff()
    {
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsSource = Enumerable.Range(0, 40_000).ToArray(),
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingWrapPanel
            {
                ItemWidth = 100, ItemHeight = 128
            }),
            ItemTemplate = new DrawingDataTemplate(item => new DrawingTextBlock { Text = item?.ToString() })
        };
        var presenter = new DrawingScrollContentPresenter();
        using var viewer = new DrawingScrollViewer
        {
            Items = items, ItemExtent = 128d, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Template = new DrawingControlTemplate(_ => presenter, c => c.RegisterName("PART_ContentPresenter", c.Root))
        };
        Arrange(viewer);
        Assert.AreSame(items, DomNativeControlPolicy.NativeStackScrollItems(presenter, out _, out _));
        viewer.ScrollTo(1_100_000.5);
        Arrange(viewer);
        Assert.AreEqual(viewer.VerticalOffset, items.VerticalOffset, .01);
        Assert.IsLessThan(24, items.ItemContainers.Count);
        var originalStart = items.RealizationStart;
        viewer.Measure(400, 200); viewer.Arrange(new Rect(0, 0, 400, 200));
        Assert.IsTrue(items.TryGetStackScrollState(false, out _));
        Assert.AreNotEqual(originalStart, items.RealizationStart);
        Assert.AreSame(items, DomNativeControlPolicy.NativeStackScrollItems(presenter, out _, out _));
        viewer.SnapInterval = new Point(0, 128);
        Assert.AreSame(items, DomNativeControlPolicy.NativeStackScrollItems(presenter, out _, out _));
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollCanOwnGestures(viewer));
        viewer.SnapInterval = default;
        Assert.AreSame(items, DomNativeControlPolicy.NativeStackScrollItems(presenter, out _, out _));
        var label = items.ItemTemplate;
        items.ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBox { Text = "Editable tile" });
        Arrange(viewer);
        Assert.IsNull(DomNativeControlPolicy.NativeStackScrollItems(presenter, out _, out _));
        items.ItemTemplate = label;
        Arrange(viewer);
        Assert.AreSame(items, DomNativeControlPolicy.NativeStackScrollItems(presenter, out _, out _));

        using var scene = new DrawingScene(null) { Content = viewer };
        scene.OnLoaded();
        scene.Measure(300, 200);
        scene.Arrange(new Rect(0, 0, 300, 200));
        scene.UpdateLayout();
        Assert.IsTrue(scene.AllowsNativeViewportScroll());
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse)
        { X = 20, Y = 24, Button = MouseButton.Left, PointerId = 12 });
        Assert.IsFalse(scene.AllowsNativeViewportScroll());
        scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse)
        { X = 20, Y = 24, Button = MouseButton.Left, PointerId = 12 });
        Assert.IsTrue(scene.AllowsNativeViewportScroll());
    }

    [TestMethod]
    public void HorizontalItemsSourceEditInvalidatesTheCommittedWindowAtTheSameExtent()
    {
        var source = new System.Collections.ObjectModel.ObservableCollection<int>(Enumerable.Range(0, 200));
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsSource = source,
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Orientation = Orientation.Horizontal }),
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Width = 64, Height = 32 })
        };
        var presenter = new DrawingScrollContentPresenter();
        using var viewer = new DrawingScrollViewer
        { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            ItemExtent = 64, Items = items, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Template = new DrawingControlTemplate(_ => presenter, c => c.RegisterName("PART_ContentPresenter", c.Root))
        };
        Arrange(viewer);
        Assert.AreSame(items, DomNativeControlPolicy.NativeStackScrollItems(presenter, out var list, out _));
        Assert.IsNull(list);
        Assert.IsTrue(items.TryGetStackScrollState(true, out var first));
        var width = viewer.ScrollableWidth;

        source[0] = -1;
        Arrange(viewer);
        Assert.AreEqual(width, viewer.ScrollableWidth, 0.01);
        Assert.IsTrue(items.TryGetStackScrollState(true, out var after));
        Assert.IsGreaterThan(first.ItemsRevision, after.ItemsRevision);
        Assert.IsLessThan(12, items.ItemContainers.Count);
    }

    [TestMethod]
    public void LongVerticalStackUsesTheSegmentedPolicyAndRetiresAfterSourceShrink()
    {
        var source = new System.Collections.ObjectModel.ObservableCollection<int>(Enumerable.Range(0, 24_000));
        var template = new DrawingDataTemplate(_ => new DrawingBorder { Height = 48 });
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsSource = source,
            ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel()),
            ItemTemplate = template
        };
        var presenter = new DrawingScrollContentPresenter();
        using var viewer = new DrawingScrollViewer
        {
            ItemExtent = 64, Items = items, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            FlowDirection = DrawingFlowDirection.RightToLeft,
            Template = new DrawingControlTemplate(_ => presenter, c => c.RegisterName("PART_ContentPresenter", c.Root))
        };
        Arrange(viewer);
        Assert.AreEqual(1_536_000d, viewer.ExtentHeight);
        Assert.AreSame(items, DomNativeControlPolicy.NativeStackScrollItems(presenter, out var list, out _));
        Assert.IsNull(list);
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(presenter));

        viewer.ScrollTo(0, 1_240_000.25);
        Arrange(viewer);
        Assert.IsTrue(items.TryGetStackScrollState(false, out var first));
        Assert.AreEqual(1_240_000.25, first.Offset);
        Assert.IsGreaterThan(19_000, items.RealizationStart);
        Assert.IsLessThan(12, items.ItemContainers.Count);

        source[items.RealizationStart] = -1;
        Arrange(viewer);
        Assert.AreEqual(1_536_000d, viewer.ExtentHeight);
        Assert.IsTrue(items.TryGetStackScrollState(false, out var after));
        Assert.IsGreaterThan(first.ItemsRevision, after.ItemsRevision);
        Assert.AreEqual(first.Offset, after.Offset);

        items.ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBox { Height = 34 });
        Arrange(viewer);
        Assert.IsNull(DomNativeControlPolicy.NativeStackScrollItems(presenter, out _, out _));
        items.ItemTemplate = template;
        items.ItemsSource = Enumerable.Range(0, 80).ToArray();
        Arrange(viewer);
        Assert.IsNull(DomNativeControlPolicy.NativeStackScrollItems(presenter, out _, out _));
        Assert.AreSame(viewer, DomNativeControlPolicy.NativeScrollOwner(presenter));
        Assert.AreEqual(viewer.ScrollableExtent, viewer.VerticalOffset);
        Assert.IsTrue(items.TryGetStackScrollState(false, out var shortRange));
        Assert.AreEqual(viewer.VerticalOffset, shortRange.Offset);
    }

    [TestMethod]
    public void SpatialViewportKeepsAStableScrollRevisionAndRetiresSameExtentEdits()
    {
        var source = new System.Collections.ObjectModel.ObservableCollection<int>(Enumerable.Range(0, 500));
        using var items = new DrawingSpatialItemsControl
        {
            ItemsSource = source, Layout = DrawingSpatialLayout.UniformGrid, Columns = 20, ItemWidth = 60, ItemHeight = 32,
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Width = 50, Height = 26 })
        };
        using var viewer = Viewer(items, out var presenter);
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        Arrange(viewer);
        Assert.AreSame(items, DomNativeControlPolicy.NativeSpatialScrollItems(presenter));
        Assert.IsNull(DomNativeControlPolicy.NativeAxisScrollOwner(presenter));
        var revision = items.ScrollLayoutRevision;
        viewer.ScrollTo(64.25, 83.5);
        Assert.AreEqual(revision, items.ScrollLayoutRevision);
        Assert.AreEqual(new Rect(64.25, 83.5, 300, 200), items.Viewport);
        Assert.IsLessThan(100, items.ItemContainers.Count);

        var extent = items.Extent;
        source[200] = -1;
        Arrange(viewer);
        Assert.AreEqual(extent, items.Extent);
        Assert.IsGreaterThan(revision, items.ScrollLayoutRevision);

        items.Layout = DrawingSpatialLayout.Wrap;
        Arrange(viewer);
        Assert.AreSame(items, DomNativeControlPolicy.NativeSpatialScrollItems(presenter));
        Assert.AreEqual(0, viewer.ScrollableWidth, 0.01);
        Assert.AreEqual(0, viewer.HorizontalOffset, 0.01);

        items.ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBox { Height = 26 });
        Arrange(viewer);
        Assert.IsNull(DomNativeControlPolicy.NativeSpatialScrollItems(presenter));
        items.ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Height = 26 });
        Arrange(viewer);
        Assert.AreSame(items, DomNativeControlPolicy.NativeSpatialScrollItems(presenter));

        viewer.VerticalSnapPointsType = SnapPointsType.Mandatory;
        Assert.AreSame(items, DomNativeControlPolicy.NativeSpatialScrollItems(presenter));
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollCanOwnGestures(viewer));
    }

    [TestMethod]
    public void SingleAxisSpatialLayoutsFollowTheEnabledAxisAndClearThePreviousOffset()
    {
        using var items = new DrawingSpatialItemsControl
        {
            ItemsSource = Enumerable.Range(0, 500).ToArray(), Layout = DrawingSpatialLayout.Horizontal,
            ItemWidth = 60, ItemHeight = 32, ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Height = 26 })
        };
        using var viewer = Viewer(items, out var presenter);
        Assert.IsNull(DomNativeControlPolicy.NativeSpatialScrollItems(presenter));

        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        Arrange(viewer);
        Assert.AreSame(items, DomNativeControlPolicy.NativeSpatialScrollItems(presenter));
        Assert.AreEqual(29700d, viewer.ScrollableWidth);
        Assert.AreEqual(0d, viewer.ScrollableExtent);
        viewer.ScrollTo(16400.25, 0);
        Assert.AreEqual(new Rect(16400.25, 0, 300, 200), items.Viewport);
        Assert.IsLessThan(16, items.ItemContainers.Count);

        var revision = items.ScrollLayoutRevision;
        items.Layout = DrawingSpatialLayout.Vertical;
        Arrange(viewer);
        Assert.AreSame(items, DomNativeControlPolicy.NativeSpatialScrollItems(presenter));
        Assert.IsGreaterThan(revision, items.ScrollLayoutRevision);
        Assert.AreEqual(0d, viewer.HorizontalOffset);
        Assert.AreEqual(0d, viewer.ScrollableWidth);
        Assert.AreEqual(15800d, viewer.ScrollableExtent);
        viewer.ScrollTo(0, 14800.5);
        Assert.AreEqual(new Rect(0, 14800.5, 300, 200), items.Viewport);
        Assert.IsLessThan(16, items.ItemContainers.Count);

        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Arrange(viewer);
        Assert.IsNull(DomNativeControlPolicy.NativeSpatialScrollItems(presenter));
        items.Layout = DrawingSpatialLayout.Horizontal;
        Arrange(viewer);
        Assert.AreSame(items, DomNativeControlPolicy.NativeSpatialScrollItems(presenter));
        Assert.AreEqual(0d, viewer.VerticalOffset);
    }

    [TestMethod]
    public void OrdinaryHorizontalViewportRejectsNestedAndEditorContentAndRecovers()
    {
        var content = new DrawingStack { MinWidth = 900 };
        content.Children.Add(new DrawingBorder { Height = 650 });
        using var viewer = Viewer(content, out var presenter);
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        Arrange(viewer);
        Assert.AreSame(viewer, DomNativeControlPolicy.NativeAxisScrollOwner(presenter));
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Arrange(viewer);
        Assert.AreSame(viewer, DomNativeControlPolicy.NativeAxisScrollOwner(presenter));

        var editor = new DrawingTextBox { Height = 40 };
        content.Children.Add(editor);
        Arrange(viewer);
        Assert.IsNull(DomNativeControlPolicy.NativeAxisScrollOwner(presenter));
        content.Children.Remove(editor);

        var nested = new DrawingScrollViewer { Height = 80, Content = new DrawingBorder { Height = 300 } };
        content.Children.Add(nested);
        Arrange(viewer);
        Assert.IsNull(DomNativeControlPolicy.NativeAxisScrollOwner(presenter));
        content.Children.Remove(nested);
        Arrange(viewer);
        Assert.AreSame(viewer, DomNativeControlPolicy.NativeAxisScrollOwner(presenter));

        viewer.ScrollTo(600, 0);
        var published = double.NaN;
        viewer.ScrollChanged += (_, _) => published = viewer.HorizontalOffset;
        viewer.Measure(880, 200);
        viewer.Arrange(new Rect(0, 0, 880, 200));
        Assert.AreEqual(20d, viewer.HorizontalOffset);
        Assert.AreEqual(20d, published, "Clamping only the horizontal axis must publish a position change.");
    }

    [TestMethod]
    public void StableScrollAndPaintReuseBothScansButLiveGeometryStillRejectsInput()
    {
        var content = new DrawingBorder { Height = 1200 };
        using var viewer = Viewer(content, out var presenter);
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter, out var complete)); Assert.IsTrue(complete);
        var scans = 0; var hits = 0;
        using var observer = RenderPerformanceDiagnostics.Subscribe(s =>
        { if (s.Stage.EndsWith(".Scan")) scans++; if (s.Stage.EndsWith(".Hit")) hits++; });
        viewer.SetSemanticScrollPercent(-1, 50);
        content.Background = new SolidColorBrush(Colors.Red); Arrange(viewer);
        for (var i = 0; i < 10; i++) Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        Assert.AreEqual(0, scans); Assert.IsGreaterThan(0, hits);
        presenter.ClipToBounds = false; Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        presenter.ClipToBounds = true; viewer.VerticalSnapPointsType = SnapPointsType.Mandatory;
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
    }

    [TestMethod]
    public void PropertyContributionsInvalidateBeforeReentrantNotificationsAndAfterExceptions()
    {
        var button = new DrawingButton { Height = 1200 };
        using var viewer = Viewer(button, out var presenter);
        bool Owns() => DomNativeControlPolicy.NativeScrollOwnsInput(presenter);
        Assert.IsTrue(Owns());
        var observed = new List<bool>();
        button.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingButton.ClickMode)) observed.Add(Owns()); };
        button.ClickMode = ClickMode.Press; Assert.IsFalse(Owns());
        button.ClearValue(DrawingButton.ClickModeProperty); Assert.IsTrue(Owns());
        var provider = new object();
        button.SetValueFromProvider(DrawingButton.ClickModeProperty, ClickMode.Press, BindableValuePriority.Theme, provider);
        Assert.IsFalse(Owns());
        button.ClearValueFromProvider(DrawingButton.ClickModeProperty, provider); Assert.IsTrue(Owns());
        CollectionAssert.AreEqual(new[] { false, true, false, true }, observed);
        button.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(DrawingButton.ClickMode)) throw new InvalidOperationException("Observer"); };
        Assert.ThrowsExactly<InvalidOperationException>(() => button.ClickMode = ClickMode.Press);
        Assert.IsFalse(Owns(), "A committed write remains invalidated even when notification throws.");
    }

    [TestMethod]
    public void BindingWritesResetAndRemovalRetireCachedInputResults()
    {
        var button = new DrawingButton { Height = 1200 };
        using var viewer = Viewer(button, out var presenter);
        var binding = new DelayedBinding(); button.SetBinding(DrawingButton.ClickModeProperty, binding);
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        button.SetValueFromBinding(DrawingButton.ClickModeProperty, ClickMode.Press, binding);
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        button.ResetValueFromBinding(DrawingButton.ClickModeProperty, binding);
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        button.SetValueFromBinding(DrawingButton.ClickModeProperty, ClickMode.Press, binding);
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        button.ClearBinding(DrawingButton.ClickModeProperty);
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
    }

    [TestMethod]
    public void VisibilitySelectionEditorAndStructuralChangesRefreshCachedAnswers()
    {
        var panel = new DrawingPanel { Height = 1200 };
        var label = new DrawingTextBlock { Text = "Label" }; panel.Children.Add(label);
        using var viewer = Viewer(panel, out var presenter);
        bool Owns() => DomNativeControlPolicy.NativeScrollOwnsInput(presenter);
        Assert.IsTrue(Owns()); label.IsSelectable = true; Assert.IsFalse(Owns());
        label.IsVisible = false; Assert.IsTrue(Owns()); label.IsVisible = true; Assert.IsFalse(Owns());
        label.IsSelectable = false; Assert.IsTrue(Owns());
        var editor = new DrawingTextBox { IsVisible = false }; panel.Children.Add(editor); Assert.IsTrue(Owns());
        editor.IsVisible = true; Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(presenter));
        panel.Children.Remove(editor); Assert.IsTrue(Owns());
        panel.Children.Add(editor); Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(presenter));
        editor.Dispose(); Assert.IsTrue(Owns());
        var custom = new TrackedPart(); panel.Children.Add(custom); Assert.IsFalse(Owns(), "Tracking does not grant native eligibility.");
        DrawingTree.SetTemplatedParent(custom, new DrawingButton()); Assert.IsTrue(Owns());
        DrawingTree.SetTemplatedParent(custom, null); Assert.IsFalse(Owns());
    }

    [TestMethod]
    public void CompletenessTracksItemsAndVirtualizationAndMenuModeIsNotFrozen()
    {
        using var viewer = Viewer(new DrawingBorder { Height = 1200 }, out var presenter);
        DomNativeControlPolicy.NativeScrollOwnsInput(presenter, out var complete); Assert.IsTrue(complete);
        var items = new DrawingVirtualizingItemsControl { ItemsSource = Enumerable.Range(0, 100).ToArray(),
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "Row" }) };
        viewer.Content = null; viewer.Items = items; viewer.ItemExtent = 40; Arrange(viewer);
        DomNativeControlPolicy.NativeScrollOwnsInput(presenter, out complete); Assert.IsFalse(complete);
        viewer.Items = null; viewer.Content = new DrawingBorder { Height = 1200 }; Arrange(viewer);
        DomNativeControlPolicy.NativeScrollOwnsInput(presenter, out complete); Assert.IsTrue(complete);
        var menu = new DrawingMenu { Height = 1200, Mode = DrawingMenuMode.Inline }; viewer.Content = menu; Arrange(viewer);
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        menu.Mode = DrawingMenuMode.Horizontal; Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
    }

    [TestMethod]
    public void HiddenUnknownAndVolatileTrackedPartsStayOnTheScanPath()
    {
        var panel = new DrawingPanel { Height = 1200 };
        var unknown = new UnknownPart { IsVisible = false }; panel.Children.Add(unknown);
        using var viewer = Viewer(panel, out var presenter);
        var scans = 0;
        using var observer = RenderPerformanceDiagnostics.Subscribe(s => { if (s.Stage.EndsWith(".Scan")) scans++; });
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter)); scans = 0;
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter)); Assert.IsGreaterThan(0, scans);
        panel.Children.Remove(unknown);
        var volatilePart = new VolatilePart(); DrawingTree.SetTemplatedParent(volatilePart, new DrawingButton());
        panel.Children.Add(volatilePart);
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter)); scans = 0;
        VolatilePart.Visible = false;
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter)); Assert.IsGreaterThan(0, scans);
        VolatilePart.Visible = true;
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
    }

    [TestMethod]
    public void MetadataPublicationRetiresPreviouslyStableSubtreeResults()
    {
        var part = new MetadataPart { Height = 1200 }; DrawingTree.SetTemplatedParent(part, new DrawingButton());
        part.Children.Add(new DrawingTextBox());
        using var viewer = Viewer(part, out var presenter);
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(presenter));
        var before = DrawingInputPolicyRevision.Current;
        DrawingElement.IsVisibleProperty.OverrideMetadata<MetadataPart, bool>(false);
        Assert.IsGreaterThan(before, DrawingInputPolicyRevision.Current);
        Assert.IsFalse(part.IsVisible);
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        part.IsVisible = true;
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(presenter));
        part.ClearValue(DrawingElement.IsVisibleProperty);
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        var property = BindableProperty.Create<MetadataProbe, bool>("PolicyFactory", false,
            options: BindablePropertyOptions.AffectsInputPolicy);
        before = DrawingInputPolicyRevision.Current;
        property.AddOwner<AdditionalMetadataProbe, bool>(false, defaultValueCreator: _ => true);
        Assert.IsGreaterThan(before, DrawingInputPolicyRevision.Current);
        Assert.IsFalse(property.HasDynamicReadPolicy(typeof(MetadataProbe)));
        Assert.IsTrue(property.HasDynamicReadPolicy(typeof(AdditionalMetadataProbe)));
    }

    private sealed class UnknownPart : DrawingPanel { }
    private sealed class DelayedBinding : BindingBase
    {
        internal override void ValidateTarget(BindableObject target, BindableProperty property) { }
        internal override void Attach(BindableObject target, BindableProperty property) { }
    }
    private sealed class TrackedPart : DrawingPanel, IDrawingInputPolicyTracking
    { public Type InputPolicyStateOwner => typeof(TrackedPart); }
    private sealed class MetadataPart : DrawingPanel, IDrawingInputPolicyTracking
    { public Type InputPolicyStateOwner => typeof(MetadataPart); }
    private sealed class MetadataProbe : BindableObject { }
    private sealed class AdditionalMetadataProbe : BindableObject { }
    private sealed class VolatilePart : DrawingPanel, IDrawingInputPolicyTracking
    {
        public static bool Visible = true;
        static VolatilePart() => IsVisibleProperty.OverrideMetadata<VolatilePart, bool>(true, coerceValue: (_, _) => Visible);
        public Type InputPolicyStateOwner => typeof(VolatilePart);
    }
}
