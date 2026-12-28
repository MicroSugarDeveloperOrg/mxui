using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DomNativeControlContractTests
{
    [TestMethod]
    public void NativeScrollUsesTheExistingViewportAndRejectsUnsupportedGeometryOrInput()
    {
        var presenter = new DrawingScrollContentPresenter();
        using var viewer = new DrawingScrollViewer
        {
            Content = new DrawingBorder { Height = 1200, Width = 160 },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Template = new DrawingControlTemplate(_ => presenter,
                context => context.RegisterName("PART_ContentPresenter", context.Root))
        };
        viewer.Measure(300, 200); viewer.Arrange(new Rect(0, 0, 300, 200));
        Assert.AreSame(viewer, DomNativeControlPolicy.NativeScrollOwner(presenter));
        Assert.IsTrue(viewer.SetSemanticScrollPercent(-1, 50));
        Assert.AreEqual(500, viewer.VerticalOffset, .001);
        Assert.AreSame(viewer, DomNativeControlPolicy.NativeScrollOwner(presenter));
        viewer.IsEnabled = false; Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(presenter));
        viewer.IsEnabled = true; viewer.VerticalSnapPointsType = SnapPointsType.Mandatory;
        Assert.AreSame(viewer, DomNativeControlPolicy.NativeScrollOwner(presenter));
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        viewer.VerticalSnapPointsType = SnapPointsType.None; presenter.ClipToBounds = false;
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(presenter));
        presenter.ClipToBounds = true; viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(presenter));
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Assert.AreSame(viewer, DomNativeControlPolicy.NativeScrollOwner(presenter));
        viewer.Content = new DrawingTextBox { Height = 1200, Text = "Fixed native editor" };
        viewer.Measure(300, 200); viewer.Arrange(new Rect(0, 0, 300, 200));
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(presenter), "Fixed editor peers cannot drift from independently scrolled ink.");
        viewer.Content = new DrawingBorder { Height = 1200, MinWidth = 900 };
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        viewer.Measure(300, 200); viewer.Arrange(new Rect(0, 0, 300, 200));
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(presenter));
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        viewer.Content = new DrawingBorder { Height = 2_000_000, Width = 160 };
        viewer.Measure(300, 200); viewer.Arrange(new Rect(0, 0, 300, 200));
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(presenter), "Large logical ranges retain Drawing instead of browser CSS clamping.");
    }

    [TestMethod]
    public void BrowserInputKeepsInteractiveAndUnknownSubtreesOnDrawing()
    {
        var presenter = new DrawingScrollContentPresenter();
        using var viewer = new DrawingScrollViewer { Content = new DrawingBorder { Height = 1200 },
            Template = new DrawingControlTemplate(_ => presenter,
                c => c.RegisterName("PART_ContentPresenter", c.Root)) };
        void Arrange() { viewer.Measure(300, 200); viewer.Arrange(new Rect(0, 0, 300, 200)); }
        Arrange(); Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter, out var completeContent));
        Assert.IsTrue(completeContent);
        foreach (var content in new DrawingElement[] { new DrawingSlider { Height = 1200 }, new UnknownScrollContent { Height = 1200 } })
        {
            viewer.Content = content; Arrange();
            Assert.AreSame(viewer, DomNativeControlPolicy.NativeScrollOwner(presenter), "The existing browser range still maps.");
            Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(presenter), "Input stays on the Drawing path.");
        }
        viewer.Content = new DrawingButton { Height = 1200, ClickMode = ClickMode.Press }; Arrange();
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        var menu = new DrawingMenu { Height = 1200, Mode = DrawingMenuMode.Inline, IsNavigationEnabled = true };
        menu.Items.Add(new DrawingMenuItem { Header = "Navigation" });
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(viewer);
        viewer.Content = menu; Arrange();
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
        menu.Mode = DrawingMenuMode.Horizontal; Arrange();
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(presenter));
    }

    private sealed class UnknownScrollContent : DrawingBorder { }

    [TestMethod]
    public void MixedScrollAncestryDoesNotSplitABrowserGestureAcrossTwoInputOwners()
    {
        var innerPart = new DrawingScrollContentPresenter();
        var outerPart = new DrawingScrollContentPresenter();
        using var inner = new DrawingScrollViewer { Height = 600, Content = new DrawingBorder { Height = 1200 },
            Template = new DrawingControlTemplate(_ => innerPart, c => c.RegisterName("PART_ContentPresenter", c.Root)) };
        using var outer = new DrawingScrollViewer { Content = inner,
            Template = new DrawingControlTemplate(_ => outerPart, c => c.RegisterName("PART_ContentPresenter", c.Root)) };
        outer.Measure(300, 200); outer.Arrange(new Rect(0, 0, 300, 200));
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(outerPart));
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(innerPart));
        outer.VerticalSnapPointsType = SnapPointsType.Mandatory;
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(outerPart));
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(innerPart));
    }

    [TestMethod]
    public void NativeScrollPercentKeepsVirtualizedRowsBoundedAndRevealsTheLastItem()
    {
        var presenter = new DrawingScrollContentPresenter();
        using var items = new DrawingVirtualizingItemsControl
        {
            ItemsSource = Enumerable.Range(1, 2000).ToArray(),
            ItemTemplate = new DrawingDataTemplate(item => new DrawingTextBlock { Text = "Item " + item })
        };
        using var viewer = new DrawingScrollViewer
        {
            Items = items, ItemExtent = 40, Overscan = 1,
            Template = new DrawingControlTemplate(_ => presenter,
                context => context.RegisterName("PART_ContentPresenter", context.Root))
        };
        viewer.Measure(300, 280); viewer.Arrange(new Rect(0, 0, 300, 280));
        Assert.AreSame(viewer, DomNativeControlPolicy.NativeScrollOwner(presenter));
        DomNativeControlPolicy.NativeScrollOwnsInput(presenter, out var completeContent);
        Assert.IsFalse(completeContent, "Paint buffering must not pretend unrealized items exist.");
        using var scene = new DrawingScene(); scene.Children.Add(viewer);
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var id = bridge.GetElementId(viewer);
        Assert.IsTrue(bridge.SetScrollPercent(id, -1, 100));
        Assert.AreEqual(79720, viewer.VerticalOffset, .001);
        Assert.IsLessThan(20, items.ItemContainers.Count);
        Assert.IsTrue(items.ItemContainers.Any(item => Equals(item.Item, 2000)));
        scene.Children.Remove(viewer);
        Assert.IsFalse(bridge.SetScrollPercent(id, -1, 0), "A retired DOM viewport cannot move a detached viewer.");
    }

    [TestMethod]
    public void NativeEditorCannotEscapeAnAncestorMaskOrBlendAndReturnsWhenItClears()
    {
        var template = new DrawingControlTemplate(_ => new DrawingTextBoxPresenter(),
            context => context.RegisterName("PART_TextPresenter", context.Root));
        using var box = new DrawingTextBox { Text = "Masked editor", Template = template };
        using var host = new DrawingPanel(); host.Children.Add(box);
        host.Arrange(new Rect(0, 0, 180, 40)); box.Arrange(new Rect(0, 0, 180, 40));
        Assert.IsTrue(DomNativeControlPolicy.CanPresentTextEditor(box));
        host.OpacityMask = new LinearGradientBrush(Colors.Black, Colors.Transparent);
        Assert.IsFalse(DomNativeControlPolicy.CanPresentTextEditor(box));
        host.OpacityMask = null; host.BlendMode = DrawingBlendMode.Multiply;
        Assert.IsFalse(DomNativeControlPolicy.CanPresentTextEditor(box));
        host.BlendMode = DrawingBlendMode.SourceOver;
        Assert.IsTrue(DomNativeControlPolicy.CanPresentTextEditor(box));
    }

    [TestMethod]
    public void NativeEditorAcceptsAxisScalingAndRectangularClippingWhileVisible()
    {
        var template = new DrawingControlTemplate(_ => new DrawingTextBoxPresenter(),
            context => context.RegisterName("PART_TextPresenter", context.Root));
        using var box = new DrawingTextBox { Text = "Clipped editor", Template = template };
        using var host = new DrawingPanel { ClipToBounds = true };
        host.Children.Add(box);
        host.Arrange(new Rect(0, 0, 120, 48));
        box.Arrange(new Rect(0, 0, 150, 36));
        box.RenderTransform = new DrawingTransform(1.25, 0, 0, 1.1, 24, 0);
        Assert.IsTrue(DomNativeControlPolicy.CanPresentTextEditor(box));
        box.RenderTransform = new DrawingTransform(1.25, 0, 0, 1.1, 500, 0);
        Assert.IsFalse(DomNativeControlPolicy.CanPresentTextEditor(box));
        box.RenderTransform = DrawingTransform.Rotation(.25);
        Assert.IsFalse(DomNativeControlPolicy.CanPresentTextEditor(box));
    }

    [TestMethod]
    public void TextEditorWithTemplateScrollHostKeepsDrawingInkAndReturnsToNativeAfterTemplateChange()
    {
        var plain = new DrawingControlTemplate(_ => new DrawingTextBoxPresenter(),
            context => context.RegisterName("PART_TextPresenter", context.Root));
        using var box = new DrawingTextBox { Text = "40 lines", Width = 180, Height = 80, Template = plain };
        box.Arrange(new Rect(0, 0, 180, 80));
        Assert.IsTrue(DomNativeControlPolicy.CanPresentTextEditor(box));
        box.Template = new DrawingControlTemplate(_ => new DrawingScrollViewer { Content = new DrawingTextBoxPresenter() }, context =>
        {
            context.RegisterName("PART_ScrollViewer", context.Root);
            context.RegisterName("PART_TextPresenter", ((DrawingScrollViewer)context.Root).Content!);
        });
        box.Arrange(new Rect(0, 0, 180, 80));
        Assert.IsNotNull(box.ScrollViewer);
        Assert.IsFalse(DomNativeControlPolicy.CanPresentTextEditor(box), "An HTML editor must not bypass template scroll offsets.");
        box.Template = plain; box.Arrange(new Rect(0, 0, 180, 80));
        Assert.IsNull(box.ScrollViewer);
        Assert.IsTrue(DomNativeControlPolicy.CanPresentTextEditor(box));
    }

    [TestMethod]
    public void HostedRichEditorUsesTheTemplateViewportInsideAUniformViewbox()
    {
        var presenter = new DrawingTextBoxPresenter();
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = presenter };
        using var box = new DrawingTextBox
        {
            RichText = new RichTextDocument(new[] { new RichTextRun("Styled\ntext") }),
            AcceptsReturn = true, Width = 180, Height = 80,
            Template = new DrawingControlTemplate(_ => viewer, context =>
            {
                context.RegisterName("PART_ScrollViewer", viewer);
                context.RegisterName("PART_TextPresenter", presenter);
            })
        };
        using var viewbox = new DrawingViewbox { Child = box, Stretch = ImageStretch.Uniform };
        viewbox.Measure(360, 160); viewbox.Arrange(new Rect(0, 0, 360, 160));

        Assert.IsFalse(DomNativeControlPolicy.CanPresentRichEditor(box), "The native slot belongs to the presenter.");
        Assert.IsTrue(DomNativeControlPolicy.TryGetScrollingEditorInsets(box, presenter, out _));
        box.ParagraphOptions = new TextParagraphOptions(Justify: true);
        Assert.IsTrue(DomNativeControlPolicy.TryGetScrollingEditorInsets(box, presenter, out _));
        Assert.IsTrue(DomNativeControlPolicy.InteractiveTemplateBranch(box, out var interactive));
        Assert.IsTrue(interactive);
        box.ParagraphOptions = null;
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Assert.IsFalse(DomNativeControlPolicy.TryGetScrollingEditorInsets(box, presenter, out _));
    }

    [TestMethod]
    public void PasswordRevealUsesDrawingInkWithoutUnmaskingSemanticOrClipboardState()
    {
        var template = new DrawingControlTemplate(_ => new DrawingTextBoxPresenter(),
            context => context.RegisterName("PART_TextPresenter", context.Root));
        using var box = new DrawingTextBox { Text = "Demo123", Template = template };
        box.Arrange(new Rect(0, 0, 180, 40));
        Assert.IsTrue(DomNativeControlPolicy.CanPresentTextEditor(box));
        box.IsPassword = true;
        foreach (var revealed in new[] { false, true, false })
        {
            box.IsPasswordRevealed = revealed;
            Assert.IsFalse(DomNativeControlPolicy.CanPresentTextEditor(box));
            Assert.IsTrue(box.SemanticTextState.IsPassword);
            Assert.AreEqual(new string(box.PasswordChar, box.Text.Length), box.SemanticTextState.Text);
            box.Selection = new(0, box.Text.Length);
            Assert.IsFalse(box.CanCopy);
            Assert.IsFalse(box.IsDataExportAllowed);
        }
        box.IsPassword = false;
        Assert.IsTrue(DomNativeControlPolicy.CanPresentTextEditor(box));
        Assert.AreEqual(box.Text, box.SemanticTextState.Text);
    }

    [TestMethod]
    public void NativeIdentityDoesNotBuildSnapshotAndMatchesLaterPublication()
    {
        using var scene = new DrawingScene();
        using var button = new SemanticProbe { Width = 60, Height = 30 };
        scene.Children.Add(button); button.Arrange(new Rect(0, 0, 60, 30));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var id = bridge.GetElementId(button);
        Assert.IsGreaterThan(0, id); Assert.AreEqual(0, button.SemanticReads);
        Assert.AreEqual(id, bridge.Snapshot().Single().Id);
        scene.Children.Remove(button); Assert.AreEqual(0, bridge.GetElementId(button));
        scene.Children.Add(button); Assert.AreEqual(id, bridge.GetElementId(button));
        button.IsVisible = false; Assert.AreEqual(0, bridge.GetElementId(button));
        button.IsVisible = true; button.IsSemanticVisible = false; Assert.AreEqual(0, bridge.GetElementId(button));
        button.IsSemanticVisible = true;
        bridge.SetRoot(null); bridge.SetRoot(scene);
        Assert.AreNotEqual(id, bridge.GetElementId(button), "A new root lease cannot adopt a stale peer identity.");
        bridge.Dispose(); Assert.AreEqual(0, bridge.GetElementId(button));
    }

    [TestMethod]
    public void NativeButtonRejectsNestedInteractiveContentAndCustomButtonBehavior()
    {
        using var button = new DrawingButton();
        using var passive = new DrawingPanel(); button.Children.Add(passive);
        using var text = new DrawingTextBlock { Text = "Passive theme content" }; passive.Children.Add(text);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(button));
        text.Focusable = true; Assert.IsFalse(DomNativeControlPolicy.IsSupported(button));
        text.Focusable = false;
        text.IsSelectable = true; Assert.IsFalse(DomNativeControlPolicy.IsSupported(button));
        text.IsSelectable = false;
        using var access = new DrawingAccessText { Text = "_Access key label" }; passive.Children.Add(access);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(button));
        using var nested = new DrawingButton { Focusable = false }; passive.Children.Add(nested);
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(button), "A nested button remains interactive even when it is not a tab stop.");
        nested.IsSemanticVisible = false;
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(button), "Hiding an interactive child from accessibility does not make it passive.");
        nested.IsVisible = false; Assert.IsTrue(DomNativeControlPolicy.IsSupported(button));
        passive.IsHitTestVisible = false;
        // Passive template parts do not suppress the owner's hit target.
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(button));
        button.IsHitTestVisible = false; Assert.IsFalse(DomNativeControlPolicy.IsSupported(button));
        using var repeat = new DrawingRepeatButton(); Assert.IsTrue(DomNativeControlPolicy.IsSupported(repeat));
        using var custom = new SemanticProbe(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(custom));
    }

    [TestMethod]
    public void NativeContainerPreservesTemplateInkAndIsAbsentFromSnapshots()
    {
        using var scene = new DrawingScene(); using var panel = new DrawingPanel { Background = Brushes.Blue };
        using var child = new InkProbe(); panel.Children.Add(child); scene.Children.Add(panel);
        panel.Arrange(new Rect(10, 5, 50, 40)); child.Arrange(new Rect(0, 0, 10, 10));
        var surface = new Surface(panel); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            CollectionAssert.AreEqual(new[] { "begin", "ink", "ink", "end" }, surface.Context.Events);
            Assert.AreEqual(0, surface.Context.NativeDepth); Assert.AreEqual(0, surface.Context.StateDepth);
            surface.Context.Events.Clear();
            scene.PaintSubtreeSnapshot(surface.Context, panel, new Rect(0, 0, 50, 40));
            CollectionAssert.AreEqual(new[] { "ink", "ink" }, surface.Context.Events);
            Assert.AreEqual(0, surface.Context.NativeDepth); Assert.AreEqual(0, surface.Context.StateDepth);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void NativeViewportBufferPaintsNearbySourceWithoutChangingOrdinaryCullingOrLayout()
    {
        using var scene = new DrawingScene(); using var panel = new DrawingPanel { ClipToBounds = true };
        using var visible = new InkProbe(); using var buffered = new InkProbe(); using var far = new InkProbe();
        scene.Children.Add(panel); panel.Children.Add(visible); panel.Children.Add(buffered); panel.Children.Add(far);
        panel.Arrange(new Rect(0, 0, 300, 200)); visible.Arrange(new Rect(0, 20, 10, 10));
        buffered.Arrange(new Rect(0, 300, 10, 10)); far.Arrange(new Rect(0, 700, 10, 10));
        var surface = new Surface(panel); surface.Context.PaintBounds = new Rect(0, -200, 300, 600);
        var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(2, surface.Context.Events.Count(e => e == "ink"));
            Assert.AreEqual(new Rect(0, 300, 10, 10), buffered.LayoutRect);
            surface.Context.PaintBounds = null; surface.Context.Events.Clear();
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, surface.Context.Events.Count(e => e == "ink"), "Other scopes keep normal clipping/culling.");
            Assert.AreEqual(0, surface.Context.NativeDepth); Assert.AreEqual(0, surface.Context.StateDepth);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void RetainedOwnInkStillVisitsChildrenAndSnapshotsDrawFreshContent()
    {
        using var scene = new DrawingScene(); using var panel = new DrawingPanel { Background = Brushes.Blue };
        using var child = new InkProbe(); panel.Children.Add(child); scene.Children.Add(panel);
        panel.Arrange(new Rect(0, 0, 100, 80)); child.Arrange(new Rect(0, 0, 10, 10));
        var surface = new Surface(panel); surface.Context.RetainOwn = true;
        var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); surface.Context.Events.Clear();
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, surface.Context.ContentReplays);
            Assert.AreEqual(1, surface.Context.Events.Count(e => e == "ink"), "Children still paint while parent own ink is reused.");
            surface.Context.Events.Clear(); scene.PaintSubtreeSnapshot(surface.Context, panel, new Rect(0, 0, 100, 80));
            Assert.AreEqual(2, surface.Context.Events.Count(e => e == "ink")); Assert.AreEqual(1, surface.Context.ContentReplays);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void NativeContainerBalancesWhenCustomTemplatePainterThrows()
    {
        using var scene = new DrawingScene(); using var panel = new DrawingPanel();
        using var child = new InkProbe { Throw = true }; panel.Children.Add(child); scene.Children.Add(panel);
        panel.Arrange(new Rect(0, 0, 50, 40)); child.Arrange(new Rect(0, 0, 10, 10));
        var surface = new Surface(panel); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)));
            CollectionAssert.AreEqual(new[] { "begin", "end" }, surface.Context.Events);
            Assert.AreEqual(0, surface.Context.NativeDepth); Assert.AreEqual(0, surface.Context.StateDepth);
        }
        finally { renderer.Detach(); }
    }

    private sealed class SemanticProbe : DrawingButton
    {
        internal int SemanticReads;
        public override DrawingSemanticRole SemanticRole { get { SemanticReads++; return base.SemanticRole; } }
    }
    private sealed class InkProbe : DrawingElement
    {
        internal bool Throw;
        protected override void OnDraw(IDrawingContext context)
        {
            if (Throw) throw new InvalidOperationException("Test painter failure");
            context.FillRectangle(new Rect(0, 0, 10, 10), Colors.Red);
        }
    }
    private sealed class Surface(IDrawingElement target) : IRenderSurface, IDrawingSurfaceFeature
    {
        internal readonly Context Context = new(target);
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(400, 200), 400, 200, 1, 0);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new Session(Context);
        private sealed class Session(Context context) : IDrawingSession
        { public IDrawingContext Context => context; public void Dispose() { } }
    }
    private sealed class Context(IDrawingElement target) : IDrawingNativeControlPresentationContext, IDrawingRetainedContentPresentationContext
    {
        internal readonly List<string> Events = new();
        internal int NativeDepth, StateDepth;
        internal Rect? PaintBounds;
        internal bool RetainOwn;
        internal int ContentReplays;
        private long? _contentVersion;
        public IDrawingContentRecording? BeginElementContent(IDrawingElement element, IDrawingPath? clip, out bool reused)
        {
            reused = false;
            if (!RetainOwn || !ReferenceEquals(element, target) || element is not IDrawingRenderRevision revision) return null;
            if (_contentVersion == revision.DrawingContentVersion) { reused = true; ContentReplays++; return null; }
            return new ContentRecord(this, revision);
        }
        private sealed class ContentRecord(Context context, IDrawingRenderRevision revision) : IDrawingContentRecording
        {
            private readonly long _version = revision.DrawingContentVersion;
            private bool _complete;
            public void Complete() => _complete = true;
            public void Dispose() { if (_complete && revision.DrawingContentVersion == _version) context._contentVersion = _version; }
        }
        public IDisposable? BeginNativeControl(IDrawingElement element)
        {
            if (!ReferenceEquals(element, target)) return null;
            NativeDepth++; Events.Add("begin"); return new NativeScope(this);
        }
        private sealed class NativeScope(Context context) : IDrawingNativeViewportPresentationScope
        { public Rect? ContentPaintBounds => context.PaintBounds;
          public void Dispose() { context.NativeDepth--; context.Events.Add("end"); } }
        public IDrawingState Save() { StateDepth++; return new State(this); }
        private sealed class State(Context context) : IDrawingState
        { public void Dispose() => context.StateDepth--; }
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillRectangle(Rect bounds, Color color) => Events.Add("ink");
        public void FillEllipse(Rect bounds, Color color) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
    }
}
