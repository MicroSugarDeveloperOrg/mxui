extern alias GalleryFeature;

using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using GalleryFeature::MicroSugar.Mxui.GallerySample;
using GalleryFeature::MicroSugar.Mxui.GallerySample.ViewModels;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed partial class DrawingGalleryDamageContractTests
{
    [TestMethod]
    public void FoldedSidebarKeepsItsModeDuringNativeMeasurementWithTheKeyboardOpen()
    {
        TestAppContext.EnsureInitialized();
        using var window = new Window();
        var environment = new WindowLayoutFeatureContractTests.EnvironmentHandler(window);
        using var scene = new DrawingScene(null) { Window = window, NativeContentOrigin = Point.Zero, AnimationsEnabled = false };
        scene.Styles.Add(new AntDesignTheme());
        var model = new GalleryWindowViewModel(compact: true);
        var shell = new GalleryShell();
        shell.Attach(model);
        scene.Content = new DrawingInputPaneAvoidance { Child = shell };
        scene.OnLoaded();
        var sidebar = shell.Children.OfType<DrawingBorder>().Single(child => child.StyleClasses.Contains("gallery-sider"));
        var sidebarLayout = (DrawingGrid)sidebar.Child!;
        var rule = sidebarLayout.Children.OfType<DrawingBorder>().Single();
        var menuViewport = sidebarLayout.Children.OfType<DrawingScrollViewer>().Single();
        var content = shell.Children.OfType<DrawingInputPaneAvoidance>().Single();

        void Layout(Rect bounds)
        {
            scene.Measure(bounds.Width, bounds.Height);
            scene.Arrange(bounds);
            scene.UpdateLayout();
        }

        var inner = new Rect(0, 0, 900, 700);
        var keyboard = new Rect(0, 450, 900, 250);
        var snapshot = new WindowEnvironmentSnapshot(inner, inner, inputPaneOcclusion: keyboard, isInputPaneVisible: true);
        environment.Publish(snapshot);
        Layout(inner);
        Assert.IsTrue(model.IsNavigationCollapsed);

        var hinge = new WindowLayoutFeature(new Rect(450, 0, 0, 700), WindowDivisionAxis.Vertical, Posture: WindowFoldPosture.HalfOpened);
        environment.Publish(snapshot.WithLayoutFeatures([hinge]));
        Layout(inner);
        Assert.IsFalse(model.IsNavigationCollapsed);
        Assert.IsTrue(sidebar.IsVisible);
        Assert.AreEqual(450d, content.LayoutRect.Left);
        Assert.AreEqual(content.LayoutRect.Width, Adaptive.GetViewportWidth(content));
        Assert.AreEqual(sidebar.LayoutRect.Width, rule.LayoutRect.Right);
        Assert.IsTrue(menuViewport.LayoutRect.Right >= rule.LayoutRect.Left - 8);

        for (var pass = 0; pass < 3; pass++)
        {
            shell.Measure(double.PositiveInfinity, double.PositiveInfinity);
            Assert.IsFalse(model.IsNavigationCollapsed);
            Assert.IsTrue(double.IsNaN(model.NavigationMenuWidth));
            Layout(inner);
        }

        environment.Publish(snapshot.WithLayoutFeatures([hinge with { Division = null, Posture = WindowFoldPosture.Flat }]));
        Layout(inner);
        Assert.IsTrue(model.IsNavigationCollapsed);
        Assert.AreEqual(sidebar.LayoutRect.Right, content.LayoutRect.Left);
        Assert.IsTrue(content.LayoutRect.Width > hinge.Bounds.Left);
        Assert.AreEqual(inner.Right, content.LayoutRect.Right);

        var cover = new Rect(0, 0, 420, 700);
        environment.Publish(new WindowEnvironmentSnapshot(cover, cover));
        Layout(cover);
        Assert.IsTrue(model.IsNavigationCollapsed);
        Assert.IsFalse(sidebar.IsVisible);
    }

    [TestMethod]
    public void SwitchWithDisabledMotionSettlesWithoutRequestingIdleFrames()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene { AnimationsEnabled = false };
        scene.Styles.Add(new AntDesignTheme());
        using var toggle = new DrawingSwitch { Width = 44, Height = 22 };
        scene.Content = toggle;
        var host = new DamageSurfaceHost();
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        void PublishDamage(object? sender, EventArgs args)
        {
            if (!scene.HasPendingDamage) controller.InvalidateContinuation();
            else if (scene.PendingDamage is { } damage) controller.InvalidateVisual(damage);
            else controller.InvalidateVisual();
        }
        scene.Invalidated += PublishDamage;
        try
        {
            scene.OnLoaded();
            for (var i = 0; i < 5; i++) host.RenderPending(controller);
            Assert.IsFalse(host.HasPendingFrame, "A settled switch does not request another frame.");

            toggle.IsChecked = true;
            Assert.IsTrue(host.HasPendingFrame, "The new checked state needs one redraw.");
            for (var i = 0; i < 5; i++) host.RenderPending(controller);
            Assert.AreEqual(1d, toggle.TemplateNameScope!.Get<AntDesignSwitchPresenter>("PART_Switch").ThumbPosition);
            Assert.IsFalse(host.HasPendingFrame, "Painting the checked switch leaves the surface idle.");
        }
        finally { scene.Invalidated -= PublishDamage; }
    }

    // Adapted text elements and other measure-affecting row properties enter
    // the general layout path, including when there is no warm native shaper.
    private sealed class MeasureChangingLabel : DrawingTextBlock { }

    [TestMethod]
    public void EqualSizeLabelInScrolledListDamagesOnlyItsRowAndLargerTextStillReflows()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene { AnimationsEnabled = false };
        scene.Styles.Add(new AntDesignTheme());
        using var list = new DrawingStack { Orientation = Orientation.Vertical };
        using var viewer = new DrawingScrollViewer { Content = list, Width = 260, Height = 260 };
        using var label = new MeasureChangingLabel { Text = "AAAA", HorizontalAlignment = HorizontalAlignment.Left };
        list.Children.Add(new DrawingTextBlock { Text = "Before" });
        list.Children.Add(label);
        list.Children.Add(new DrawingTextBlock { Text = "After" });
        scene.Content = viewer;
        var host = new DamageSurfaceHost { Info = new(new(500, 400), 500, 400, 1, 1) };
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        EventHandler publishDamage = (_, _) =>
        {
            if (!scene.HasPendingDamage) controller.InvalidateContinuation();
            else if (scene.PendingDamage is { } damage) controller.InvalidateVisual(damage);
            else controller.InvalidateVisual();
        };
        scene.Invalidated += publishDamage;
        try
        {
            scene.OnLoaded();
            for (var i = 0; i < 5; i++) host.RenderPending(controller);
            Assert.IsFalse(label.DesiredSize.IsEmpty);
            var before = label.LayoutRect;

            label.Text = "BBBB";
            host.RenderPending(controller);

            Assert.AreEqual(before, label.LayoutRect);
            Assert.IsNotNull(host.RenderedDamage);
            Assert.IsTrue(host.RenderedDamage.Value.Width <= before.Width + 4 &&
                host.RenderedDamage.Value.Height <= before.Height + 4,
                $"Expected the unchanged row's ink, got {host.RenderedDamage} for {before}.");

            label.Text = "A longer label";
            for (var i = 0; i < 3; i++) host.RenderPending(controller);
            Assert.IsTrue(label.LayoutRect.Width > before.Width);
            Assert.IsTrue(label.DesiredSize.Width > before.Width);
        }
        finally { scene.Invalidated -= publishDamage; }
    }

    [TestMethod]
    public void EqualSizeTimelineLabelsKeepNativeDamageLocalWithDefaultAndCustomTemplates()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene { AnimationsEnabled = false };
        scene.Styles.Add(new AntDesignTheme());
        var entry = new DrawingTimelineEntry { Content = "AAAA" };
        var entries = new[] { entry, new DrawingTimelineEntry { Content = "Next" } };
        using var standard = new DrawingTimeline { ItemsSource = entries, Width = 320 };
        using var custom = new DrawingTimeline
        {
            ItemsSource = entries,
            Width = 320,
            ItemTemplate = new DrawingDataTemplate(data =>
            {
                var text = new DrawingTextBlock();
                text.SetBinding(DrawingTextBlock.TextProperty,
                    new MicroSugar.Mxui.Data.TypedBinding<DrawingTimelineEntry, string>(
                        (DrawingTimelineEntry)data!, static source => (string)source.Content!, nameof(DrawingTimelineEntry.Content)));
                return text;
            })
        };
        using var stack = new DrawingStack { Children = { standard, custom } };
        using var viewer = new DrawingScrollViewer { Content = stack };
        scene.Content = viewer;
        var host = new DamageSurfaceHost { Info = new(new(640, 480), 640, 480, 1, 1) };
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        void PublishDamage(object? sender, EventArgs args)
        {
            if (scene.PendingDamage is { } damage) controller.InvalidateVisual(damage);
            else if (scene.HasPendingDamage) controller.InvalidateVisual();
            else controller.InvalidateContinuation();
        }
        scene.Invalidated += PublishDamage;
        try
        {
            scene.OnLoaded();
            for (var pass = 0; pass < 5; pass++) host.RenderPending(controller);

            var defaultItem = standard.TemplateNameScope!.Get<DrawingTimelinePresenter>("PART_ItemsPresenter").Containers[0];
            var customItem = custom.TemplateNameScope!.Get<DrawingTimelinePresenter>("PART_ItemsPresenter").Containers[0];
            var originalDefault = defaultItem.LayoutRect;
            var originalCustom = customItem.LayoutRect;
            entry.Content = "BBBB";
            host.RenderPending(controller);

            Assert.AreEqual(originalDefault, defaultItem.LayoutRect);
            Assert.AreEqual(originalCustom, customItem.LayoutRect);
            Assert.AreEqual("BBBB", defaultItem.Text);
            Assert.AreEqual("BBBB", customItem.Text);
            Assert.AreEqual("BBBB", defaultItem.TemplateNameScope!.Get<DrawingTextBlock>("PART_Text").Text);
            var customPresenter = customItem.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
            Assert.AreEqual("BBBB", ((DrawingTextBlock)customPresenter.PresentedContent!).Text);
            Assert.IsNotNull(host.RenderedDamage, "Equal-size text should keep existing pixels outside its affected rows.");
            Assert.IsTrue(host.RenderedDamage.Value.Width < 360 && host.RenderedDamage.Value.Height < 150,
                $"The equal-size replacement invalidated unrelated layout at {host.RenderedDamage}.");
        }
        finally { scene.Invalidated -= PublishDamage; }
    }


    [TestMethod]
    public void TimelineUpdatesItsSemanticNameWhenTheTemplateDoesNotDrawTheEntryText()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene { AnimationsEnabled = false };
        scene.Styles.Add(new AntDesignTheme());
        var entry = new DrawingTimelineEntry { Content = "Before" };
        using var timeline = new DrawingTimeline
        {
            ItemsSource = new[] { entry },
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Width = 16, Height = 16 })
        };
        scene.Content = timeline;
        var host = new DamageSurfaceHost { Info = new(new(640, 480), 640, 480, 1, 1) };
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        using var semantics = new DrawingSemanticBridge(() => { });
        semantics.SetRoot(scene);
        scene.OnLoaded();
        for (var pass = 0; pass < 5; pass++) host.RenderPending(controller);
        string Name() => semantics.Snapshot().Single(node => node.Role == DrawingSemanticRole.ListItem).Name.Trim();
        Assert.AreEqual("Before", Name());

        entry.Content = "After";
        Assert.AreEqual("After", Name());
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void StepsTitleUsesItsProjectionOrRemeasuresAnOpaqueTemplate(bool opaqueTemplate, bool presentUnrelatedContent)
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene { AnimationsEnabled = false };
        scene.Styles.Add(new AntDesignTheme());
        if (opaqueTemplate)
            scene.Resources[typeof(DrawingStepsItem)] = new DrawingControlTheme(typeof(DrawingStepsItem),
                template: new DrawingControlTemplate(
                    owner => new TextMeasuringTemplateRoot(() => ((DrawingStepsItem)owner).Title,
                        presentUnrelatedContent ? new DrawingContentPresenter { OwnsProjectedTextMeasure = true } : null),
                    context =>
                    {
                        if (((TextMeasuringTemplateRoot)context.Root).Presenter is { } presenter)
                            context.PresentContent(presenter);
                    }));
        var step = new DrawingStep { Title = "AAAA" };
        using var steps = new DrawingSteps { ItemsSource = new[] { step }, Width = 320 };
        if (presentUnrelatedContent)
            steps.ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Width = 16, Height = 16 });
        using var viewer = new DrawingScrollViewer { Content = steps };
        scene.Content = viewer;
        var host = new DamageSurfaceHost { Info = new(new(640, 480), 640, 480, 1, 1) };
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        void PublishDamage(object? sender, EventArgs args)
        {
            if (scene.PendingDamage is { } damage) controller.InvalidateVisual(damage);
            else if (scene.HasPendingDamage) controller.InvalidateVisual();
            else controller.InvalidateContinuation();
        }
        scene.Invalidated += PublishDamage;
        try
        {
            scene.OnLoaded();
            for (var pass = 0; pass < 5; pass++) host.RenderPending(controller);
            var item = steps.TemplateNameScope!.Get<DrawingStepsPresenter>("PART_ItemsPresenter").Containers[0];
            if (opaqueTemplate)
            {
                var root = (TextMeasuringTemplateRoot)item.TemplateRoot!;
                var originalWidth = root.DesiredSize.Width;
                Assert.AreEqual(32d, originalWidth);
                var presented = root.Presenter?.PresentedContent;
                if (presentUnrelatedContent) Assert.IsNotNull(presented);
                step.Title = "A much longer label";
                Assert.IsFalse(root.IsMeasureValid, "An untracked title must invalidate its template's cached measure.");
                for (var pass = 0; pass < 4; pass++) host.RenderPending(controller);
                Assert.AreEqual("A much longer label", item.Title);
                Assert.AreEqual("A much longer label".Length * 8d, root.DesiredSize.Width);
                if (presentUnrelatedContent) Assert.AreSame(presented, root.Presenter!.PresentedContent);
                return;
            }

            var label = item.TemplateNameScope!.Get<DrawingTextBlock>("PART_Title");
            var initial = label.DesiredSize;
            Assert.IsTrue(initial.Width > 0);
            step.Title = "BBBB";
            host.RenderPending(controller);
            Assert.AreEqual("BBBB", item.Title);
            Assert.AreEqual("BBBB", label.Text);
            Assert.AreEqual(initial, label.DesiredSize);

            step.Title = "A much longer label";
            for (var pass = 0; pass < 4; pass++) host.RenderPending(controller);
            Assert.IsTrue(label.DesiredSize.Width > initial.Width,
                "A property whose text metrics changed still needs a new measure.");
        }
        finally { scene.Invalidated -= PublishDamage; }
    }

    [TestMethod]
    public void TimelineRemeasuresACustomControlTemplateWithUnrelatedBorrowedPresentation()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene { AnimationsEnabled = false };
        scene.Styles.Add(new AntDesignTheme());
        scene.Resources[typeof(DrawingTimelineItem)] = new DrawingControlTheme(typeof(DrawingTimelineItem),
            template: new DrawingControlTemplate(
                owner => new TextMeasuringTemplateRoot(() => ((DrawingTimelineItem)owner).EntryContent as string,
                    new DrawingContentPresenter()),
                context => context.PresentContent(((TextMeasuringTemplateRoot)context.Root).Presenter!)));
        var entry = new DrawingTimelineEntry { Content = "AAAA" };
        using var timeline = new DrawingTimeline
        {
            ItemsSource = new[] { entry },
            ItemTemplate = new DrawingDataTemplate(_ => new DrawingBorder { Width = 16, Height = 16 })
        };
        scene.Content = timeline;
        scene.OnLoaded();
        var viewport = new Rect(0, 0, 640, 480);
        scene.Measure(viewport.Width, viewport.Height);
        scene.Arrange(viewport);
        var item = timeline.TemplateNameScope!.Get<DrawingTimelinePresenter>("PART_ItemsPresenter").Containers[0];
        var root = (TextMeasuringTemplateRoot)item.TemplateRoot!;
        var icon = root.Presenter!.PresentedContent;
        Assert.IsNotNull(icon);
        Assert.AreEqual(32d, root.DesiredSize.Width);

        const string replacement = "A much longer event";
        entry.Content = replacement;
        Assert.IsFalse(root.IsMeasureValid, "Borrowing a model does not give the presenter ownership of the control template's layout.");
        scene.Measure(viewport.Width, viewport.Height);
        scene.Arrange(viewport);
        Assert.AreEqual(replacement.Length * 8d, root.DesiredSize.Width);
        Assert.AreSame(icon, root.Presenter.PresentedContent);
    }

    private sealed class TextMeasuringTemplateRoot : DrawingPanel
    {
        private readonly Func<string?> _text;
        public DrawingContentPresenter? Presenter { get; }

        public TextMeasuringTemplateRoot(Func<string?> text, DrawingContentPresenter? presenter)
        {
            _text = text;
            Presenter = presenter;
            if (presenter is not null) Children.Add(presenter);
        }

        protected override Size MeasureOverride(Size constraint)
        {
            Presenter?.Measure(constraint.Width, constraint.Height);
            return new(Math.Min(constraint.Width, (_text()?.Length ?? 0) * 8), Math.Min(constraint.Height, 18));
        }

        protected override void ArrangeOverride(Size size) => Presenter?.Arrange(new Rect(size));
    }


    [TestMethod]
    public void RetainedSoftwareContinuationSkipsAnUnchangedTargetAndStillDrawsDamage()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var part = new DrawingBorder { Background = Brushes.Blue, Width = 80, Height = 40 };
        scene.Content = part;
        var host = new DamageSurfaceHost { CanSkipPaint = true };
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        scene.OnLoaded();
        host.RenderPending(controller);
        var submitted = host.DrawingSessions;
        Assert.IsTrue(submitted > 0);
        Assert.IsFalse(scene.HasPendingDamage);

        controller.InvalidateContinuation();
        host.RenderPending(controller);
        Assert.AreEqual(submitted, host.DrawingSessions, "An empty continuation must not acquire the retained canvas.");

        controller.InvalidateContinuation();
        part.Background = Brushes.Red;
        var damage = scene.PendingDamage;
        Assert.IsNotNull(damage);
        controller.InvalidateVisual(damage.Value);
        host.RenderPending(controller);
        Assert.AreEqual(++submitted, host.DrawingSessions);
        Assert.AreEqual(damage, host.RenderedDamage);

        controller.InvalidateVisual();
        host.RenderPending(controller);
        Assert.AreEqual(++submitted, host.DrawingSessions, "An explicit full redraw still paints.");

        host.CanSkipPaint = false;
        controller.InvalidateContinuation();
        host.RenderPending(controller);
        Assert.AreEqual(++submitted, host.DrawingSessions, "An unavailable retained target still paints.");
    }

    private sealed class DeferredHost : DamageSurfaceHost, IRenderSurfaceDamageFeature { }
    private sealed class DisplayLinkHost : DamageSurfaceHost, IRenderSurfaceFrameClockFeature
    {
        public string FrameClock => "display-link";
        public bool IsDisplaySynchronized => true;
        public Exception? SynchronizationError => null;
    }

    private sealed class PaintHost : DamageSurfaceHost, IRenderSurfaceExposeHost
    {
        public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
        internal void Expose(Rect visible) => Exposed?.Invoke(this, new(visible, visible));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeferredContinuationSkipsIdleAndAcquiresLateDamageInSameFrame(bool directDamage)
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene();
        using var part = new DrawingBorder { Width = 50, Height = 20, Background = Brushes.Blue };
        scene.Content = part;
        DamageSurfaceHost host = directDamage ? new DisplayLinkHost() : new DeferredHost();
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        scene.OnLoaded();
        host.RenderPending(controller);
        var count = host.DrawingSessions;
        controller.InvalidateContinuation();
        host.RenderPending(controller);
        Assert.AreEqual(count, host.DrawingSessions);
        using var request = scene.RequestAnimationFrame(_ => part.Background = Brushes.Red);
        controller.InvalidateContinuation();
        host.RenderPending(controller);
        Assert.AreEqual(count + 1, host.DrawingSessions);
        Assert.IsTrue(host.RenderedDamage is { Width: > 0 and < 1280, Height: > 0 and < 800 });
    }

    [TestMethod]
    public void ClippedAnimationRequestsOneVisiblePixelUntilAFrameCallbackNeedsTheSurface()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene();
        using var clip = new DrawingCanvas { ClipToBounds = true };
        using var part = new DrawingBorder { Width = 40, Height = 20, Background = Brushes.Blue };
        DrawingCanvas.SetLeft(part, 2000);
        clip.Children.Add(part);
        scene.Content = clip;
        var host = new PaintHost { Info = new(new(640, 400), 1280, 800, 2, 1) };
        using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer() };
        scene.OnLoaded();
        scene.Invalidated += (_, _) => { if (!scene.HasPendingDamage) controller.InvalidateContinuation(); };
        host.Expose(new Rect(40, 30, 600, 370));
        host.RenderPending(controller);
        using var animation = scene.Animations.Start(part, DrawingElement.OpacityProperty,
            new DrawingDoubleTimeline(1, 0, TimeSpan.FromSeconds(4)));
        host.RenderPending(controller);
        Assert.IsTrue(host.HasPendingFrame);
        Assert.IsFalse(scene.HasPendingDamage);
        Assert.AreEqual(new Rect(40, 30, .5, .5), host.LastDamage);
        using var callback = scene.RequestAnimationFrame(_ => part.Background = Brushes.Red);
        Assert.IsNull(host.LastDamage);
    }
}
