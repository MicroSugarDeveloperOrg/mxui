using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingTemplateLayoutRuntimeTests
{
    private sealed class Item(string name) : INotifyPropertyChanged
    {
        private PropertyChangedEventHandler? _changed;
        internal int Observers;
        internal string Name = name;
        public event PropertyChangedEventHandler? PropertyChanged
        { add { _changed += value; Observers++; } remove { _changed -= value; Observers--; } }
        internal void Rename(string name) { Name = name; _changed?.Invoke(this, new(nameof(Name))); }
    }
    private class Surface : IRenderSurface, IDrawingDataTemplateLayoutFeature, IDrawingSurfaceFeature
    {
        internal bool Reject;
        internal bool RetainDensity;
        public IDrawingSession BeginDraw() => throw new NotSupportedException("Layout-only surface.");
        internal Action? BeforeReturn;
        internal readonly List<Presentation> Presentations = new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(1200, 800), 1200, 800, 1, 0);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingDataTemplateLayoutPresentation? TryCreate(DrawingDataTemplateLayoutPlan plan, IReadOnlyList<IDrawingElement> nodes, object? item)
        {
            if (Reject) return null;
            var presentation = new Presentation((Item)item!, ((DrawingElement)nodes[0]).FontSize)
                { RetainOnDensityChange = RetainDensity, Foreground = (nodes[0] as DrawingTextBlock)?.Foreground };
            Presentations.Add(presentation); BeforeReturn?.Invoke(); return presentation;
        }
    }
    private class PrototypeSurface : Surface, IDrawingDataTemplateLayoutPrototypeFeature
    {
        internal readonly List<(object Identity, long Version)> Snapshots = new();
        public IDrawingDataTemplateLayoutPresentation? TryCreate(DrawingDataTemplateLayoutPlan plan,
            IReadOnlyList<IDrawingElement> nodes, object? item, object identity, long version)
        {
            Snapshots.Add((identity, version));
            return base.TryCreate(plan, nodes, item);
        }
    }
    private sealed class UpdatingPrototypeSurface : PrototypeSurface, IDrawingDataTemplateLayoutPrototypeUpdateFeature
    {
        internal int Updates;
        internal bool Decline, ThrowUpdate;
        public bool TryUpdate(IDrawingDataTemplateLayoutPresentation presentation, DrawingDataTemplateLayoutPlan plan,
            IReadOnlyList<IDrawingElement> nodes, object? item, object identity, long version)
        {
            if (ThrowUpdate) throw new InvalidOperationException("injected prototype update failure");
            if (Decline || ((Presentation)presentation).FontSize != ((DrawingElement)nodes[0]).FontSize) return false;
            Updates++; ((Presentation)presentation).Foreground = ((DrawingTextBlock)nodes[0]).Foreground; return true;
        }
    }
    private sealed class Presentation(Item item, double fontSize) : IDrawingDataTemplateLayoutPresentation, IDrawingDataTemplateLayoutValueUpdates, IDrawingDataTemplateLayoutDensityBehavior
    {
        public bool RetainOnDensityChange { get; init; }
        internal string Text = item.Name;
        internal readonly double FontSize = fontSize;
        internal bool Disposed;
        internal bool DeclineUpdate;
        internal Brush? Foreground;
        internal int Measures;
        public bool TryUpdate(object? item) { if (DeclineUpdate) return false; Update(item); return true; }
        public void Update(object? item) => Text = ((Item)item!).Name;
        public Size Measure(Size constraint) { Measures++; return new(Math.Min(200, constraint.Width), 30); }
        public void Draw(IDrawingContext context, Size size) { }
        public void Dispose() => Disposed = true;
    }

    [TestMethod]
    public void PaintOnlyPrototypeUpdatesRetainLeasesWithoutMeasureWhileGeometryAndDeclinesRetireThem()
    {
        var surface = new UpdatingPrototypeSurface();
        using var fixture = new Fixture(surface); fixture.Scene.OnLoaded(); fixture.Layout();
        var original = surface.Presentations.ToArray(); var measures = original.Select(p => p.Measures).ToArray();
        var root = (DrawingTextBlock)fixture.Control.ItemContainers[0].TemplateRoot!;
        root.SetStyleValue(DrawingTextBlock.ForegroundProperty, Brushes.Red);
        foreach (var container in fixture.Control.ItemContainers.Skip(1))
            Assert.IsFalse(((IDrawingRenderPreparation)container.TemplateRoot!).PrepareRender(new NativeContext()));
        fixture.Layout();
        Assert.AreEqual(2, surface.Updates); Assert.AreEqual(2, surface.Presentations.Count);
        for (var i = 0; i < original.Length; i++)
        { Assert.IsFalse(original[i].Disposed); Assert.AreSame(Brushes.Red, original[i].Foreground); Assert.AreEqual(measures[i], original[i].Measures); }
        using (DrawingStyles.BeginUpdate())
        { root.SetStyleValue(DrawingTextBlock.ForegroundProperty, Brushes.Blue); root.SetStyleValue(DrawingElement.FontSizeProperty, 27d); }
        fixture.Layout(); Assert.IsTrue(original.All(p => p.Disposed));
        Assert.IsTrue(surface.Presentations.TakeLast(2).All(p => p.FontSize == 27d));
        var beforeDecline = surface.Presentations.TakeLast(2).ToArray(); surface.Decline = true;
        root.SetStyleValue(DrawingTextBlock.ForegroundProperty, Brushes.Green);
        foreach (var container in fixture.Control.ItemContainers.Skip(1))
            Assert.IsTrue(((IDrawingRenderPreparation)container.TemplateRoot!).PrepareRender(new NativeContext()));
        fixture.Layout(); Assert.IsTrue(beforeDecline.All(p => p.Disposed));
        Assert.IsTrue(surface.Presentations.TakeLast(2).All(p => p.Measures > 0));
    }
    [TestMethod]
    public void FailedPrototypeUpdateKeepsItsLeaseAndCanRetry()
    {
        var surface = new UpdatingPrototypeSurface();
        using var fixture = new Fixture(surface); fixture.Scene.OnLoaded(); fixture.Layout();
        var original = surface.Presentations[0]; var proxy = (IDrawingRenderPreparation)fixture.Control.ItemContainers[1].TemplateRoot!;
        var root = (DrawingTextBlock)fixture.Control.ItemContainers[0].TemplateRoot!;
        root.SetStyleValue(DrawingTextBlock.ForegroundProperty, Brushes.Red); surface.ThrowUpdate = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => proxy.PrepareRender(new NativeContext()));
        Assert.IsFalse(original.Disposed); surface.ThrowUpdate = false;
        Assert.IsFalse(proxy.PrepareRender(new NativeContext())); Assert.AreSame(Brushes.Red, original.Foreground);
    }
    private sealed class Fixture : IDisposable
    {
        internal int Factories;
        internal readonly Item[] Items;
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingItemsControl Control;
        internal Fixture(IRenderSurface? surface, int count = 3)
        {
            Items = Enumerable.Range(0, count).Select(index => new Item("item " + index)).ToArray();
            var template = new DrawingDataTemplate(item => { Factories++; return new DrawingTextBlock { Theme = null, Height = 30, Text = ((Item)item!).Name }; });
            template.LayoutPlan = new([new(-1, typeof(DrawingTextBlock))],
                [new(0, DrawingTextBlock.TextProperty, item => ((Item)item!).Name)]);
            Control = new() { Theme = null, ItemTemplate = template };
            Scene.Content = Control;
            ((IDrawingLayoutSurfaceContent)Scene).SetLayoutSurface(surface);
            Control.ItemsSource = Items;
        }
        internal void Layout() { Scene.Measure(1200, 800); Scene.Arrange(new(0, 0, 1200, 800)); }
        public void Dispose() { Control.Dispose(); Scene.Dispose(); }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void DensityOnlyRetainsOptedInPresentationsWhileGenerationAndExplicitReleaseRetireThem(bool retain)
    {
        var surface = new Surface { RetainDensity = retain };
        using var fixture = new Fixture(surface);
        var renderer = fixture.Scene.CreateRenderer(); renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info); fixture.Layout();
            var leases = surface.Presentations.ToArray(); Assert.AreEqual(2, leases.Length);
            renderer.Resize(new(new Size(1200, 800), 2400, 1600, 2, 0));
            Assert.AreEqual(!retain, leases[0].Disposed);
            fixture.Layout();
            Assert.AreEqual(retain ? 2 : 4, surface.Presentations.Count);
            fixture.Items[1].Rename("after zoom"); Assert.AreEqual("after zoom", surface.Presentations[^2].Text);
            var current = surface.Presentations.TakeLast(2).ToArray();
            renderer.Resize(new(new Size(1200, 800), 2400, 1600, 2, 1));
            Assert.IsTrue(current.All(p => p.Disposed)); fixture.Layout();
            current = surface.Presentations.TakeLast(2).ToArray(); fixture.Scene.ReleaseDrawingResources();
            Assert.IsTrue(current.All(p => p.Disposed));
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void OptionalPrototypeReuseIsScopedVersionedAndKeepsItemBindingsLive()
    {
        var surface = new PrototypeSurface();
        using var fixture = new Fixture(surface); fixture.Scene.OnLoaded(); fixture.Layout();
        Assert.AreEqual(2, surface.Snapshots.Count);
        var initial = surface.Snapshots[0];
        Assert.AreEqual(initial, surface.Snapshots[1]);
        Assert.AreEqual("item 1", surface.Presentations[0].Text);
        Assert.AreEqual("item 2", surface.Presentations[1].Text);
        fixture.Items[1].Rename("bound update");
        Assert.AreEqual("bound update", surface.Presentations[0].Text);
        ((DrawingTextBlock)fixture.Control.ItemContainers[0].TemplateRoot!).SetStyleValue(DrawingElement.FontSizeProperty, 27d);
        fixture.Layout();
        Assert.AreSame(initial.Identity, surface.Snapshots.Last().Identity);
        Assert.IsGreaterThan(initial.Version, surface.Snapshots.Last().Version);
        Assert.AreEqual(27d, surface.Presentations.Last().FontSize);
        using var other = new Fixture(surface); other.Layout();
        Assert.AreNotSame(initial.Identity, surface.Snapshots.Last().Identity);
    }

    [TestMethod]
    public void NativeHostSkipsOldFactoriesAndDetachesTheSingleItemObserver()
    {
        var surface = new Surface();
        using var fixture = new Fixture(surface);
        Assert.AreEqual(1, fixture.Factories, "Only the first item creates the real styled prototype before measure.");
        fixture.Scene.OnLoaded(); fixture.Layout();
        Assert.AreEqual(1, fixture.Factories);
        Assert.AreEqual(2, surface.Presentations.Count);
        Assert.AreEqual(1, fixture.Items[1].Observers);
        fixture.Items[1].Rename("updated");
        Assert.AreEqual("updated", surface.Presentations[0].Text);
        fixture.Scene.OnUnloaded();
        Assert.AreEqual(0, fixture.Items[1].Observers);
        Assert.IsTrue(surface.Presentations.All(presentation => presentation.Disposed));
    }

    [TestMethod]
    public void MissingOrRejectingNativeFeatureExecutesEveryOriginalFactory()
    {
        foreach (var surface in new Surface?[] { null, new() { Reject = true } })
        {
            using var fixture = new Fixture(surface);
            fixture.Layout(); Assert.AreEqual(3, fixture.Factories);
            foreach (var container in fixture.Control.ItemContainers.Skip(1))
            {
                Assert.IsInstanceOfType<DrawingTextBlock>(container.TemplateRoot);
                Assert.IsNull(container.TemplateRoot!.LogicalParent);
                Assert.AreSame(container, container.TemplateRoot.TemplatedParent);
                Assert.IsGreaterThan(0d, container.TemplateRoot.DesiredSize.Height);
            }
        }
    }

    [TestMethod]
    public void OffscreenDrawingPreparationMaterializesTheAuthoritativeTree()
    {
        using var fixture = new Fixture(new Surface()); fixture.Layout();
        TestSnapshots.Capture(1200, 800, drawingContext =>
        {
            var preparation = (IDrawingRenderPreparation)fixture.Control.ItemContainers[1].TemplateRoot!;
            Assert.IsTrue(preparation.PrepareRender(drawingContext));
            Assert.AreEqual(2, fixture.Factories);
            Assert.IsFalse(preparation.PrepareRender(drawingContext));
        });
    }

    [TestMethod]
    public void AllocationWidthNotificationsRetainUnchangedPassivePresentations()
    {
        var surface = new Surface();
        using var fixture = new Fixture(surface, count: 120);
        fixture.Scene.OnLoaded(); fixture.Layout();
        var leases = surface.Presentations.ToArray();
        var invalidations = 0;
        using var diagnostics = RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.Stage == "Template.Layout.Invalidate") invalidations++; });
        foreach (var width in new[] { 1000d, 1200d, 900d, 1200d })
        {
            Adaptive.SetViewportWidth(fixture.Scene, width);
            fixture.Layout();
        }
        Assert.AreEqual(0, invalidations, "Allocation is an adaptive input; unchanged passive CSS values must not invalidate every sibling.");
        Assert.AreEqual(leases.Length, surface.Presentations.Count);
        Assert.IsTrue(leases.All(presentation => !presentation.Disposed));
        Assert.AreEqual(1200d, Adaptive.GetViewportWidth((DrawingElement)fixture.Control.ItemContainers[0].TemplateRoot!));
    }

    [TestMethod]
    public void ThemeSelectionAloneRetainsPassiveValuesWhileResolvedStyleChangesInvalidateThem()
    {
        var surface = new Surface();
        using var fixture = new Fixture(surface);
        fixture.Scene.RequestedThemeVariant = ThemeVariant.Light;
        fixture.Scene.OnLoaded(); fixture.Layout();
        var leases = surface.Presentations.ToArray();
        fixture.Scene.RequestedThemeVariant = ThemeVariant.Dark; fixture.Layout();
        fixture.Scene.RequestedThemeVariant = ThemeVariant.Light; fixture.Layout();
        Assert.AreEqual(leases.Length, surface.Presentations.Count, "Theme selection with identical resolved CSS must retain the presentation.");
        Assert.IsTrue(leases.All(presentation => !presentation.Disposed));
        var prototype = (DrawingTextBlock)fixture.Control.ItemContainers[0].TemplateRoot!;
        prototype.SetStyleValue(DrawingElement.FontSizeProperty, 25d); fixture.Layout();
        Assert.IsTrue(leases.All(presentation => presentation.Disposed));
        Assert.AreEqual(25d, surface.Presentations.Last().FontSize);
    }

    [TestMethod]
    public void SettledPrototypeAndSharedStyleChangesRevalidateBeforeReusingNativeValues()
    {
        var surface = new Surface();
        using var fixture = new Fixture(surface); fixture.Layout();
        var prototype = (DrawingTextBlock)fixture.Control.ItemContainers[0].TemplateRoot!;
        prototype.SetStyleValue(DrawingElement.FontSizeProperty, 25d); fixture.Layout();
        Assert.AreEqual(1, fixture.Factories);
        Assert.IsTrue(surface.Presentations.Take(2).All(presentation => presentation.Disposed));
        Assert.AreEqual(25d, surface.Presentations.Last().FontSize);
        fixture.Control.Styles.Add(new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingTextBlock>(),
            [new(DrawingTextBlock.ForegroundProperty, new SolidColorBrush(Colors.Red))])]));
        fixture.Layout(); Assert.AreEqual(1, fixture.Factories);
        fixture.Control.Styles.Add(new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingTextBlock>().And(DrawingStyleSelector.ForState("hover")),
            [new(DrawingElement.OpacityProperty, .5)])]));
        fixture.Layout(); Assert.AreEqual(3, fixture.Factories);
    }

    [TestMethod]
    public void UnmatchedDynamicRulesRejectSharingWhileUnrelatedTypesDoNot()
    {
        using var root = new DrawingTextBlock { Theme = null };
        var types = new[] { typeof(DrawingTextBlock) };
        using var unrelated = new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.ForState("hover")),
            [new(DrawingElement.OpacityProperty, .5)])]).AttachScope(root);
        Assert.IsTrue(DrawingTemplateLayoutStyles.CanShare(root, types, []));
        using var state = new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingTextBlock>().And(DrawingStyleSelector.ForState("hover")),
            [new(DrawingElement.OpacityProperty, .5)])]).AttachScope(root);
        Assert.IsFalse(DrawingTemplateLayoutStyles.CanShare(root, types, []));
    }

    [TestMethod]
    public void UnknownStyleAndCustomPassiveSubclassPreserveOrdinaryFactories()
    {
        using var fixture = new Fixture(new Surface());
        fixture.Control.Styles.Add(new OpaqueStyle()); fixture.Layout();
        Assert.AreEqual(3, fixture.Factories);
        using var custom = new CustomText();
        Assert.IsFalse(DrawingTemplateLayoutStyles.CanShare(custom, [typeof(CustomText)], []));
    }

    [TestMethod]
    public void HostMigrationReleasesBorrowedPresentationAndSoftwareNeedsTheRealFactory()
    {
        var initial = new Surface();
        using var fixture = new Fixture(initial); fixture.Layout();
        var proxy = fixture.Control.ItemContainers[1].TemplateRoot!;
        var preparation = (IDrawingRenderPreparation)proxy;
        var replacement = new Surface();
        ((IDrawingLayoutSurfaceContent)fixture.Scene).SetLayoutSurface(replacement);
        Assert.IsTrue(preparation.PrepareRender(new NativeContext()));
        Assert.IsTrue(initial.Presentations[0].Disposed);
        Assert.AreEqual(1, replacement.Presentations.Count);
        Assert.AreEqual(1, fixture.Factories);
        ((IDrawingLayoutSurfaceContent)fixture.Scene).SetLayoutSurface(null);
        Assert.IsTrue(preparation.PrepareRender(new NativeContext()));
        Assert.IsTrue(replacement.Presentations[0].Disposed);
        Assert.AreEqual(2, fixture.Factories);
    }

    [TestMethod]
    public void UnsupportedPrototypeMutationAndRetirementFallBackForEveryDeferredItem()
    {
        using var fixture = new Fixture(new Surface()); fixture.Layout();
        var prototype = (DrawingTextBlock)fixture.Control.ItemContainers[0].TemplateRoot!;
        prototype.RenderTransform = DrawingTransform.Scaling(2, 2);
        fixture.Layout();
        Assert.AreEqual(3, fixture.Factories);

        using var other = new Fixture(new Surface()); other.Layout();
        other.Control.ItemContainers[0].Dispose();
        other.Layout();
        Assert.AreEqual(3, other.Factories);
    }

    [TestMethod]
    public void CreatingAnUnregisteredOpaqueStyleCollectionAfterAcceptanceCannotEscapeTheGuard()
    {
        using var fixture = new Fixture(new Surface()); fixture.Layout();
        var prototype = (DrawingTextBlock)fixture.Control.ItemContainers[0].TemplateRoot!;
        prototype.Styles.Add(new OpaqueStyle());
        fixture.Layout(); Assert.AreEqual(3, fixture.Factories);
    }

    [TestMethod]
    public void ScopedPrototypesDoNotShareStyleValuesBetweenSeparateItemsControls()
    {
        var count = 0;
        var template = new DrawingDataTemplate(item => { count++; return new DrawingTextBlock { Theme = null, Text = (string)item! }; })
        { LayoutPlan = new([new(-1, typeof(DrawingTextBlock))], [new(0, DrawingTextBlock.TextProperty, item => item)]) };
        using var scene = new DrawingScene(null);
        using var first = new DrawingItemsControl { Theme = null, ItemTemplate = template, FontSize = 12 };
        using var second = new DrawingItemsControl { Theme = null, ItemTemplate = template, FontSize = 24 };
        scene.Children.Add(first); scene.Children.Add(second);
        ((IDrawingLayoutSurfaceContent)scene).SetLayoutSurface(new Surface());
        first.ItemsSource = new[] { "a", "b" }; second.ItemsSource = new[] { "c", "d" };
        Assert.AreEqual(2, count);
        var planTypes = new[] { typeof(DrawingTextBlock) };
        Assert.IsTrue(DrawingTemplateLayoutStyles.CanShare(first.ItemContainers[0].TemplateRoot!, planTypes, []));
        Assert.AreEqual(12d, ((DrawingTextBlock)first.ItemContainers[0].TemplateRoot!).FontSize);
        Assert.AreEqual(24d, ((DrawingTextBlock)second.ItemContainers[0].TemplateRoot!).FontSize);
    }

    [TestMethod]
    public void ALocalPrototypeEditDoesNotBecomeAnUnrelatedItemsAppearance()
    {
        using var fixture = new Fixture(new Surface()); fixture.Layout();
        ((DrawingTextBlock)fixture.Control.ItemContainers[0].TemplateRoot!).Width = 400;
        fixture.Layout();
        Assert.AreEqual(3, fixture.Factories);
        foreach (var container in fixture.Control.ItemContainers.Skip(1))
            Assert.IsTrue(double.IsNaN(((DrawingTextBlock)container.TemplateRoot!).Width));
    }

    [TestMethod]
    public void PositionalSelectorFallbackKeepsOriginalRootLogicalOrdinal()
    {
        using var fixture = new Fixture(new Surface());
        fixture.Control.Styles.Add(new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingTextBlock>()
            .And(DrawingStyleSelector.NthChild(0, 1)), [new(DrawingElement.OpacityProperty, .5)])]));
        fixture.Layout();
        Assert.AreEqual(3, fixture.Factories);
        foreach (var container in fixture.Control.ItemContainers)
        {
            Assert.IsInstanceOfType<DrawingTextBlock>(container.TemplateRoot);
            Assert.IsNull(container.TemplateRoot!.LogicalParent);
            Assert.AreEqual(1d, ((DrawingTextBlock)container.TemplateRoot).Opacity);
        }
    }

    [TestMethod]
    public void ScopedResourceUpdatesKeepNativeFactoryBudgetAndRefreshSettledValues()
    {
        var surface = new Surface();
        using var fixture = new Fixture(surface);
        fixture.Control.Resources["size"] = 20d;
        fixture.Control.Styles.Add(new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingTextBlock>(),
            [new(DrawingElement.FontSizeProperty, new DrawingStyleResourceReference("size"))])]));
        fixture.Layout();
        Assert.AreEqual(1, fixture.Factories);
        Assert.AreEqual(20d, surface.Presentations.Last().FontSize);
        fixture.Control.Resources["size"] = 28d;
        fixture.Layout();
        Assert.AreEqual(1, fixture.Factories);
        Assert.AreEqual(28d, surface.Presentations.Last().FontSize);
    }

    [TestMethod]
    public void InvisibleHitRegionsAndComplexPropertiesStayWithTheOriginalFactory()
    {
        using var text = new DrawingTextBlock { Theme = null, IsHitTestVisible = false };
        Assert.IsFalse(DrawingTemplateLayoutStyles.CanShare(text, [typeof(DrawingTextBlock)], []));
        text.IsHitTestVisible = true;
        text.FlowDirection = DrawingFlowDirection.RightToLeft;
        Assert.IsFalse(DrawingTemplateLayoutStyles.CanShare(text, [typeof(DrawingTextBlock)], []));
        text.FlowDirection = DrawingFlowDirection.LeftToRight;
        text.IsSelectable = true;
        Assert.IsFalse(DrawingTemplateLayoutStyles.CanShare(text, [typeof(DrawingTextBlock)], []));
    }

    [TestMethod]
    public void AnExplicitOrdinarySurfaceNeverCreatesDeferredRoots()
    {
        using var fixture = new Fixture(new OrdinarySurface());
        Assert.AreEqual(3, fixture.Factories, "A known non-layout surface executes the unchanged factory before measure.");
        Assert.IsTrue(fixture.Control.ItemContainers.All(container => container.TemplateRoot?.GetType() == typeof(DrawingTextBlock)));
    }

    [TestMethod]
    public void LateMountAndStableAncestryNotificationsDoNotRetireAcceptedIslands()
    {
        var surface = new Surface(); using var fixture = new Fixture(surface); fixture.Layout();
        fixture.Scene.OnLoaded(); fixture.Scene.OnAncestryChanged(); fixture.Layout();
        Assert.AreEqual(1, fixture.Factories);
        Assert.IsFalse(surface.Presentations.Last().Disposed);
    }

    [TestMethod]
    public void ReconfiguredNativeScopesObserveCurrentCollectionsAndReleaseOldOnes()
    {
        using var fixture = new Fixture(new Surface()); fixture.Layout();
        var oldScope = new DrawingStyleScope();
        fixture.Scene.SetNativeStyleScopes([oldScope]); fixture.Layout();
        Assert.AreEqual(1, fixture.Factories);
        var active = new DrawingStyleScope();
        fixture.Scene.SetNativeStyleScopes([active]); fixture.Layout();
        oldScope.Styles.Add(new OpaqueStyle()); fixture.Layout();
        Assert.AreEqual(1, fixture.Factories, "A retired source must not poison current eligibility.");
        active.Styles.Add(new OpaqueStyle()); fixture.Layout();
        Assert.AreEqual(3, fixture.Factories, "A newly introduced opaque source still requires original factories.");
    }

    [TestMethod]
    public void RealCompiledSolidBackgroundCanShareThirteenSettledNodes()
    {
        static DrawingBorder Border() => new() { Theme = null };
        static DrawingGrid Grid() => new() { Theme = null };
        static DrawingTextBlock Text() => new() { Theme = null, Text = "sample" };
        using var root = Border(); var card = Border(); root.Child = card; card.StyleClasses.Add("card");
        var main = Grid(); card.Child = main;
        var header = Border(); main.Children.Add(header);
        var heading = Grid(); header.Child = heading;
        heading.Children.Add(Text());
        var status = Border(); heading.Children.Add(status); status.Child = Text();
        main.Children.Add(Border());
        var body = Border(); main.Children.Add(body); var content = Grid(); body.Child = content;
        content.Children.Add(Text()); content.Children.Add(Text());
        root.Resources["surface"] = new SolidColorBrush(Colors.Red);
        var sheet = DrawingCssMotionContractTests.Compile("DrawingBorder.card { background: resource(surface); }");
        using var styles = sheet.AttachScope(root);
        var nodes = DrawingTemplateLayoutStyles.Collect(root);
        Assert.AreEqual(13, nodes.Length);
        Assert.IsTrue(DrawingTemplateLayoutStyles.CanShare(root, nodes.Select(node => node.GetType()).ToArray(), []));
    }

    [TestMethod]
    [DataRow("background:red; background-origin:content-box;")]
    [DataRow("background:red; background-clip:padding-box;")]
    [DataRow("background:red; background-position:10px 0;")]
    [DataRow("background:red; background-size:10px 10px;")]
    [DataRow("background:linear-gradient(red,blue);")]
    public void NonDefaultOrComplexCompiledBackgroundDoesNotBypassTheGuard(string declaration)
    {
        using var root = new DrawingBorder { Theme = null };
        using var styles = DrawingCssMotionContractTests.Compile("DrawingBorder { " + declaration + " }").AttachScope(root);
        Assert.IsFalse(DrawingTemplateLayoutStyles.CanShare(root, [typeof(DrawingBorder)], []));
    }

    [TestMethod]
    public void UnknownBackgroundFactoryIsRejectedEvenWhenItsCurrentValueIsSolid()
    {
        using var root = new DrawingBorder { Theme = null };
        using var styles = new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingBorder>(),
            [new(DrawingElement.BackgroundProperty, new SolidFactory())])]).AttachScope(root);
        Assert.IsInstanceOfType<SolidColorBrush>(root.Background);
        Assert.IsFalse(DrawingTemplateLayoutStyles.CanShare(root, [typeof(DrawingBorder)], []));
    }

    [TestMethod]
    public void OneStyleTransactionPublishesOnePrototypeInvalidationWithFinalResources()
    {
        var surface = new Surface(); using var fixture = new Fixture(surface);
        fixture.Control.Resources["size"] = 20d;
        fixture.Control.Styles.Add(new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingTextBlock>(),
            [new(DrawingElement.FontSizeProperty, new DrawingStyleResourceReference("size"))])]));
        fixture.Layout(); var invalidations = 0;
        using var diagnostics = RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Template.Layout.Invalidate") invalidations++; });
        using (DrawingStyles.BeginUpdate())
        {
            fixture.Control.Resources["size"] = 21d;
            fixture.Control.Resources["size"] = 22d;
            fixture.Control.Resources["size"] = 23d;
        }
        Assert.AreEqual(1, invalidations);
        fixture.Layout(); Assert.AreEqual(23d, surface.Presentations.Last().FontSize);
        Assert.AreEqual(1, fixture.Factories);
    }

    [TestMethod]
    public void LeavingTheSceneDiscardsQueuedBroadcastsBeforeStyleWithdrawal()
    {
        var surface = new Surface(); using var fixture = new Fixture(surface, 200);
        fixture.Control.Resources["size"] = 20d;
        fixture.Control.Styles.Add(new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingTextBlock>(),
            [new(DrawingElement.FontSizeProperty, new DrawingStyleResourceReference("size"))])]));
        fixture.Scene.OnLoaded(); fixture.Layout();
        var invalidations = 0; var damage = 0;
        using var diagnostics = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.Stage == "Template.Layout.Invalidate") invalidations++;
            if (sample.Stage == "Scene.Damage.Record") damage++;
        });
        using (DrawingStyles.BeginUpdate())
        {
            fixture.Control.Resources["size"] = 24d;
            fixture.Scene.Content = null;
        }
        Assert.AreEqual(0, invalidations, "Retiring a whole scope must not fan each withdrawing setter out to every old item.");
        Assert.IsTrue(surface.Presentations.All(presentation => presentation.Disposed));
        Assert.AreEqual(0, fixture.Items[1].Observers);
        Assert.AreEqual(1, fixture.Factories);
        Console.WriteLine($"200-item native scope exit: prototype broadcasts={invalidations}, scene damage records={damage}.");
    }

    [TestMethod]
    public void EqualNodeTypesAndCountsDoNotPermitStaleParentIndices()
    {
        var factories = 0; var surface = new Surface();
        var template = new DrawingDataTemplate(_ =>
        {
            factories++;
            var grid = new DrawingGrid { Theme = null };
            grid.Children.Add(new DrawingBorder { Theme = null, Child = new DrawingTextBlock { Theme = null, Text = "inside" } });
            grid.Children.Add(new DrawingTextBlock { Theme = null, Text = "outside" });
            return grid;
        })
        {
            // The same preorder type sequence, but the two text parents are reversed.
            LayoutPlan = new([new(-1, typeof(DrawingGrid)), new(0, typeof(DrawingBorder)),
                new(0, typeof(DrawingTextBlock)), new(1, typeof(DrawingTextBlock))], [])
        };
        using var scene = new DrawingScene(null);
        using var control = new DrawingItemsControl { Theme = null, ItemTemplate = template };
        scene.Content = control; ((IDrawingLayoutSurfaceContent)scene).SetLayoutSurface(surface);
        control.ItemsSource = new[] { new Item("one"), new Item("two") };
        Assert.AreEqual(1, factories);
        scene.Measure(1200, 800); scene.Arrange(new(0, 0, 1200, 800));
        Assert.AreEqual(2, factories);
        Assert.AreEqual(0, surface.Presentations.Count);
        Assert.IsTrue(control.ItemContainers.All(container => container.TemplateRoot?.GetType() == typeof(DrawingGrid)));
    }

    [TestMethod]
    public void ReentrantItemDisposalRetiresTheUncommittedNativeLeaseAndObserver()
    {
        var surface = new Surface(); using var fixture = new Fixture(surface);
        fixture.Scene.OnLoaded();
        surface.BeforeReturn = () => { surface.BeforeReturn = null; fixture.Control.ItemContainers[1].Dispose(); };
        fixture.Layout();
        Assert.IsTrue(surface.Presentations[0].Disposed);
        Assert.AreEqual(0, fixture.Items[1].Observers, "Native creation must not resubscribe after the item's Dispose completed.");
        Assert.IsTrue(fixture.Control.ItemContainers[1].IsDisposed);
    }

    [TestMethod]
    public void ResourceChangesInsideNativeCreationCannotMarkAnOldSnapshotCurrent()
    {
        var surface = new Surface(); using var fixture = new Fixture(surface);
        var proxy = fixture.Control.ItemContainers[1].TemplateRoot!;
        surface.BeforeReturn = () =>
        {
            surface.BeforeReturn = null;
            ((DrawingTextBlock)fixture.Control.ItemContainers[0].TemplateRoot!).SetStyleValue(DrawingElement.FontSizeProperty, 27d);
        };
        fixture.Layout();
        var first = surface.Presentations[0];
        Assert.AreNotEqual(27d, first.FontSize);
        ((IDrawingRenderPreparation)proxy).PrepareRender(new NativeContext());
        Assert.IsTrue(first.Disposed);
        Assert.AreEqual(27d, surface.Presentations.Last().FontSize);
        Assert.AreEqual(1, fixture.Factories);
    }

    private sealed class OrdinarySurface : IRenderSurface
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(1200, 800), 1200, 800, 1, 0);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => null;
    }
    private sealed class SolidFactory : IBindableValueFactory
    { public object Evaluate(BindableObject target, BindableProperty property) => new SolidColorBrush(Colors.Red); }

    [TestMethod]
    public void TwoHundredPassiveItemsExecuteOneFactoryOnAcceptingHost()
    {
        var surface = new Surface();
        var started = System.Diagnostics.Stopwatch.StartNew();
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        using var fixture = new Fixture(surface, 200); fixture.Layout();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.AreEqual(1, fixture.Factories);
        Assert.AreEqual(199, surface.Presentations.Count);
        Assert.AreEqual(200, fixture.Control.ItemContainers.Count);
        Console.WriteLine($"200 passive items: factory={fixture.Factories}, islands={surface.Presentations.Count}, elapsed={started.Elapsed.TotalMilliseconds:F2}ms, allocated={allocated}B (desktop contract harness, not Gallery performance acceptance).");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void BoundDimensionsAndSpacingCanShareAConservativeStyledPrototype(bool browserLayout)
    {
        var surface = new Surface(); using var scene = new DrawingScene(null);
        var count = 0;
        var template = new DrawingDataTemplate(item =>
        { count++; return new DrawingBorder { Theme = null, Width = 200, Padding = new Thickness(8) }; });
        template.LayoutPlan = new([new(-1, typeof(DrawingBorder))],
            [new(0, DrawingElement.WidthProperty, _ => 200d), new(0, DrawingContentPresenter.PaddingProperty, _ => new Thickness(8))]);
        using var control = new DrawingItemsControl { Theme = null, ItemTemplate = template };
        scene.Content = control; ((IDrawingLayoutSurfaceContent)scene).SetLayoutSurface(browserLayout ? surface : null);
        control.ItemsSource = new[] { new Item("first"), new Item("second") }; scene.OnLoaded();
        scene.Measure(1200, 800); scene.Arrange(new(0, 0, 1200, 800));
        Assert.AreEqual(browserLayout ? 1 : 2, count);
        Assert.AreEqual(browserLayout ? 1 : 0, surface.Presentations.Count);
    }

    [TestMethod]
    public void DeclinedLiveValueMaterializesOnlyItsItemAndReleasesTheNativeLease()
    {
        var surface = new Surface(); using var fixture = new Fixture(surface);
        fixture.Scene.OnLoaded(); fixture.Layout();
        var lease = surface.Presentations[0]; lease.DeclineUpdate = true;
        fixture.Items[1].Rename("requires ordinary template"); fixture.Layout();
        Assert.AreEqual(2, fixture.Factories); Assert.IsTrue(lease.Disposed);
        Assert.AreEqual(0, fixture.Items[1].Observers);
        Assert.IsInstanceOfType<DrawingTextBlock>(fixture.Control.ItemContainers[1].TemplateRoot);
        Assert.AreEqual("requires ordinary template", ((DrawingTextBlock)fixture.Control.ItemContainers[1].TemplateRoot!).Text);
        Assert.IsFalse(surface.Presentations[1].Disposed, "A sibling keeps its independent accepted presentation.");
    }

    private sealed class NativeContext : IDrawingContext, IDrawingDataTemplateLayoutDrawingContext
    {
        public IDrawingState Save() => new State();
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) { }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State : IDrawingState { public void Dispose() { } }
    }
    private sealed class CustomText : DrawingTextBlock { }
    private sealed class OpaqueStyle : IDrawingStyle
    {
        public DrawingResourceDictionary? Resources => null;
        public IDisposable Attach(IDrawingElement root, bool applicationScope = false, int scopeDepth = 0) => new Lease();
        private sealed class Lease : IDisposable { public void Dispose() { } }
    }
}
