using System.Collections.ObjectModel;
using System.Diagnostics;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class SegmentedInteractionTests
{
    private readonly MxuiApplication app = TestAppContext.EnsureInitialized();
    private bool previous;

    [TestInitialize]
    public void Initialize()
    {
        previous = app.DrawingAnimationsEnabled;
        app.DrawingAnimationsEnabled = false;
    }

    [TestCleanup]
    public void RestoreMotion() => app.DrawingAnimationsEnabled = previous;

    [TestMethod]
    public void SelectionBindingMotionAndLifetime()
    {
        static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

        Check(!app.DrawingAnimationsEnabled, "Host configuration overrides shared application defaults");
        TestSnapshots.Capture(1100, 1000, drawing =>
        {
            using var f = new Fixture(app, drawing);
            using var theme = AntDesignStyles.Attach(f.Scene);
            using var second = new DrawingScene(app);
            using var segmented = new DrawingSegmented { Margin = new Thickness(24), ItemsSource = new[] { "Daily", "Weekly", "A longer month" } };
            f.Scene.Children.Add(segmented); f.Paint(); segmented.Focus();
            var presenter = segmented.TemplateNameScope!.Get<DrawingSegmentedPresenter>("PART_ItemsPresenter");
            var indicator = segmented.TemplateNameScope.Get<AntDesignSegmentedIndicator>("PART_SelectionIndicator");
            Check(segmented.SelectedIndex == 0 && Equals(segmented.SelectedValue, "Daily") && presenter.Containers.Count == 3, "Initial selection and realization");
            Check(!segmented.AreAnimationsEnabled && !indicator.IsMotionEnabled && !second.AreAnimationsEnabled, "Initial global gate reaches all scopes and template parts");
            app.DrawingAnimationsEnabled = true;
            Check(indicator.IsMotionEnabled && second.AreAnimationsEnabled, "Runtime enable reaches all scenes");
            segmented.SelectedValue = "Weekly"; f.Paint();
            Check(segmented.SelectedIndex == 1 && indicator.IsAnimating, $"Selection starts theme-owned slide: selection={segmented.SelectedIndex}, bounds={presenter.SelectedBounds}, indicator={indicator.LayoutRect}, source={indicator.GetValueSource(DrawingElement.RenderTransformProperty)}, motion={indicator.IsMotionEnabled}");
            f.Paint(80);
            var before = indicator.LayoutRect.X + indicator.RenderTransform.TransformPoint(new Point(0, 0)).X;
            segmented.SelectedIndex = 2; f.Paint();
            var after = indicator.LayoutRect.X + indicator.RenderTransform.TransformPoint(new Point(0, 0)).X;
            Check(Math.Abs(before - after) < .01, "Rapid retargeting preserves the visible slide position");
            f.Paint(350); Check(!indicator.IsAnimating && indicator.RenderTransform.Equals(DrawingTransform.Identity), "Slide releases animation contribution at its destination");
            segmented.SelectedIndex = 0; f.Paint(); Check(indicator.IsAnimating, "Second slide");
            app.DrawingAnimationsEnabled = false;
            Check(!indicator.IsAnimating && indicator.RenderTransform.Equals(DrawingTransform.Identity) && !f.Scene.Animations.HasActiveAnimations, "Disable stops active slide immediately");
            segmented.SelectedIndex = 1; f.Paint(); Check(!indicator.IsAnimating, "Disabled selection snaps");
            app.DrawingAnimationsEnabled = true; f.Paint(); Check(!indicator.IsAnimating, "Enable does not replay a completed selection");
            f.Scene.IsReducedMotionPreferred = true; segmented.SelectedIndex = 2; f.Paint(); Check(!indicator.IsAnimating, "System/local reduced motion still wins");
            f.Scene.IsReducedMotionPreferred = false;

            var clicked = presenter.Containers[0]; var clickPoint = new Point(clicked.LayoutRect.Width / 2, clicked.LayoutRect.Height / 2);
            for (IDrawingElement? node = clicked; node is not null; node = node.VisualParent) clickPoint = new Point(clickPoint.X + node.LayoutRect.X, clickPoint.Y + node.LayoutRect.Y);
            f.Scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = clickPoint.X, Y = clickPoint.Y });
            Check(clicked.StyleStates.Contains("pointerover"), "Pointer hover reaches the passive item container");
            f.Scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = clickPoint.X, Y = clickPoint.Y, Button = MouseButton.Left });
            Check(segmented.SelectedIndex == 0, "Pointer selects and does not require theme input handlers");
            f.Scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = clickPoint.X, Y = clickPoint.Y, Button = MouseButton.Left });

            var options = new ObservableCollection<DrawingSegmentedOption> {
                new() { Value = 1, Label = "One" }, new() { Value = 2, Label = "Disabled", IsEnabled = false }, new() { Value = 3, Label = "Three" } };
            segmented.ItemsSource = options; f.Paint();
            segmented.OnKeyDown(new KeyEventArgs(Key.Right)); Check(segmented.SelectedIndex == 2 && Equals(segmented.SelectedValue, 3), "Keyboard skips disabled options");
            segmented.OnKeyDown(new KeyEventArgs(Key.Right)); Check(segmented.SelectedIndex == 0, "Keyboard wraps");
            segmented.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint();
            segmented.OnKeyDown(new KeyEventArgs(Key.Left)); Check(segmented.SelectedIndex == 2, "RTL physical key maps to logical direction");
            Check(!segmented.SelectSemanticVirtualItem(1, true, false), "Disabled virtual accessibility item cannot select");
            segmented.Orientation = Orientation.Vertical; segmented.OnKeyDown(new KeyEventArgs(Key.Home)); segmented.OnKeyDown(new KeyEventArgs(Key.Down));
            Check(segmented.SelectedIndex == 2, "Vertical keyboard");
            segmented.IsEnabled = false; segmented.OnKeyDown(new KeyEventArgs(Key.Home)); Check(segmented.SelectedIndex == 2, "Disabled group"); segmented.IsEnabled = true;
            options.Move(2, 0); Check(ReferenceEquals(segmented.SelectedItem, options[0]), "Collection move retains selected occurrence");
            options[0].Value = 30; Check(Equals(segmented.SelectedValue, 30), "Selected option value change");
            options[0].Label = "Updated"; f.Paint(); Check(presenter.Containers[0].Item == options[0], "Option presentation refresh");
            options.RemoveAt(0); f.Paint(); Check(segmented.SelectedIndex >= 0 && presenter.Containers.Count == 2, "Collection removal reconciles selection and containers");
            segmented.Orientation = Orientation.Horizontal; segmented.FlowDirection = DrawingFlowDirection.LeftToRight;
            segmented.ItemsSource = new[] { "One", "Two", "Three" }; segmented.IsBlock = true; segmented.Width = 600; f.Paint(); f.Paint(350);
            Check(Math.Abs(presenter.Containers[0].LayoutRect.Width - presenter.Containers[2].LayoutRect.Width) < .01, "Block gives equal slots");
            segmented.IsBlock = false;
            segmented.Width = 100;
            foreach (var direction in new[] { DrawingFlowDirection.LeftToRight, DrawingFlowDirection.RightToLeft })
            {
                segmented.FlowDirection = direction;
                f.Paint();
                Check(presenter.Containers.All(item => item.LayoutRect.Width > 0 && item.LayoutRect.Left >= -.01 &&
                    item.LayoutRect.Right <= presenter.LayoutRect.Width + .01), $"{direction} keeps every compact option inside the track");
            }
            segmented.FlowDirection = DrawingFlowDirection.LeftToRight;
            segmented.IsBlock = true;
            segmented.Width = 600;
            foreach (var (size, height) in new[] { (SegmentedSize.Small, 24d), (SegmentedSize.Medium, 32d), (SegmentedSize.Large, 40d) })
            { segmented.Size = size; f.Paint(); Check(Math.Abs(segmented.LayoutRect.Height - height) < .01, $"{size} height"); }
            segmented.ItemTemplate = new DrawingDataTemplate(_ => new DrawingPanel { Width = 80, Height = 60 }); f.Paint();
            Check(segmented.LayoutRect.Height >= 64, "Custom item templates can grow beyond the standard minimum height");
            segmented.ClearValue(DrawingListBox.ItemTemplateProperty); f.Paint();

            using var badge = new DrawingBadge { Status = BadgeStatus.Processing, Text = "Processing", Margin = new Thickness(24, 120, 0, 0) };
            f.Scene.Children.Add(badge); f.Paint();
            var pulse = badge.TemplateNameScope!.Get<AntDesignBadgeIndicator>("PART_Indicator");
            app.DrawingAnimationsEnabled = false;
            Check(!pulse.IsPulseActive, "Global gate stops existing badge pulse");
            var loading = f.Scene.Messages.Loading("Loading", TimeSpan.Zero); f.Paint();
            Check(!loading.TemplateNameScope!.Get<DrawingMessageIndicator>("PART_Icon").IsAnimationActive, "Global gate stops loading animation");
            var notice = f.Scene.Messages.Success("Functional timeout", TimeSpan.FromMilliseconds(100)); f.Paint(120);
            Check(notice.Completion.IsCompleted && notice.IsDisposed, "Functional message timeout survives visual animation disable"); f.Scene.Messages.DestroyAll();
            app.DrawingAnimationsEnabled = true;
            Check(pulse.IsPulseActive, "Continuous feedback resumes after enable");
            using var target = new DrawingBorder { Width = 40, Height = 40, Background = Brushes.Blue, Margin = new Thickness(300, 120, 0, 0) };
            f.Scene.Children.Add(target); f.Paint();
            using var finite = f.Scene.Animations.Start(target, DrawingElement.OpacityProperty, new DrawingDoubleTimeline(0, .8, TimeSpan.FromSeconds(1)));
            f.Paint(50); app.DrawingAnimationsEnabled = false;
            Check(finite.IsCompleted && Math.Abs(target.Opacity - .8) < .001, "Explicit finite animation reaches final value without a frame");
            using var infinite = f.Scene.Animations.Start(target, DrawingElement.OpacityProperty, new DrawingDoubleTimeline(0, 1, TimeSpan.FromSeconds(1), repeatCount: 0));
            Check(infinite.IsDisposed && !f.Scene.Animations.HasActiveAnimations, "Infinite playback is suppressed while disabled");
            app.DrawingAnimationsEnabled = true;
            using var decoration = f.Scene.Decorations.StartSubtree(target, new[] { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
                new DrawingDoubleKeyframeTimeline(new[] { new DrawingKeyframe<double>(0, .5), new DrawingKeyframe<double>(1, 1) }, TimeSpan.FromSeconds(1), repeatCount: 0)) }, DrawingDecorationMode.SharedOnly);
            Check(!decoration.IsDisposed && f.Scene.Decorations.ActiveCount == 1, "Decoration scheduler owns its animation");
            app.DrawingAnimationsEnabled = false;
            Check(decoration.IsDisposed && f.Scene.Decorations.ActiveCount == 0, "Global gate releases decoration sessions and publications");
            app.DrawingAnimationsEnabled = true; f.Scene.AnimationsEnabled = false;
            Check(!indicator.AreAnimationsEnabled && second.AreAnimationsEnabled, "Per-scene opt-out and app isolation"); f.Scene.AnimationsEnabled = true;
            using (var hidden = new DrawingScene(app))
            {
                using var hiddenTarget = new DrawingBorder(); hidden.Children.Add(hiddenTarget); hidden.OnLoaded();
                using var hiddenAnimation = hidden.Animations.Start(hiddenTarget, DrawingElement.OpacityProperty, new DrawingDoubleTimeline(0, 1, TimeSpan.FromSeconds(1)));
                hidden.OnUnloaded(); app.DrawingAnimationsEnabled = false;
                Check(hiddenAnimation.IsDisposed || hiddenAnimation.IsCompleted, "Global disable also retires animations in an unloaded scene");
                Check(!hidden.Animations.HasActiveAnimations, "An unloaded scene must not retain disabled motion work");
                app.DrawingAnimationsEnabled = true;
            }

            var compositor = f.Scene.Compositor!;
            using var visual = compositor.CreateContainerVisual(); compositor.Root.Children.Add(visual);
            using var compositionTimeline = compositor.CreateDoubleKeyFrameAnimation(); compositionTimeline.Duration = TimeSpan.FromSeconds(1);
            compositionTimeline.InsertKeyFrame(0, 0); compositionTimeline.InsertKeyFrame(1, 100); compositionTimeline.HoldFinalValue = true;
            using var compositionAnimation = visual.StartAnimation(CompositionVisual.OffsetXProperty, compositionTimeline);
            app.DrawingAnimationsEnabled = false;
            Check(compositionAnimation.IsCanceled && visual.OffsetX == 100 && !compositor.HasActiveAnimations, "Global gate retires direct interactive composition and preserves a held endpoint");
            using var suppressedComposition = visual.StartAnimation(CompositionVisual.OffsetXProperty, compositionTimeline);
            Check(suppressedComposition.IsCanceled && !compositor.HasActiveAnimations, "Composition started while disabled cannot request animation frames");
            app.DrawingAnimationsEnabled = true;
            using var transition = new DrawingTransitionContentControl { Width = 180, Height = 80, Content = "First", Margin = new Thickness(24, 200, 0, 0) };
            f.Scene.Children.Add(transition); f.Paint(); transition.Content = "Second"; f.Paint();
            Check(transition.IsTransitioning, "Page transition started");
            var pageCompletions = 0; transition.TransitionCompleted += (_, _) => pageCompletions++;
            app.DrawingAnimationsEnabled = false;
            Check(!transition.IsTransitioning && pageCompletions == 0 && !compositor.HasActiveAnimations, "Global policy cancels page transition silently and shows current content");
            app.DrawingAnimationsEnabled = true;
            using var notification = new DrawingNotification { Content = "Notification", Duration = TimeSpan.Zero };
            notification.Show(segmented); f.Paint(300); notification.Close(false);
            Check(notification.IsClosing, "Notification exit started"); app.DrawingAnimationsEnabled = false;
            Check(!notification.IsClosing && notification.VisualParent is null, "Global disable completes pending popup closure");
            app.DrawingAnimationsEnabled = true;

            var oldPresenter = presenter; var oldIndicator = indicator;
            segmented.Template = new DrawingControlTemplate(_ => new DrawingSegmentedPresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root));
            f.Paint();
            Check(oldPresenter.IsDisposed && oldIndicator.IsDisposed && !oldIndicator.IsAnimating && Equals(segmented.SelectedValue, "One"), "Replacing the theme releases old animation and retains selection");
            using (var custom = new DrawingScene(null))
            {
                custom.Resources[typeof(DrawingSegmented)] = new DrawingControlTheme(typeof(DrawingSegmented), template: new DrawingControlTemplate(
                    _ => new DrawingSegmentedPresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root)));
                custom.Resources[typeof(DrawingSegmentedItem)] = new DrawingControlTheme(typeof(DrawingSegmentedItem), template: new DrawingControlTemplate(
                    _ => new DrawingContentPresenter(), context => context.PresentContent((DrawingContentPresenter)context.Root)));
                using var control = new DrawingSegmented { ItemsSource = new[] { "A", "B" } }; custom.Children.Add(control);
                control.Measure(400, 100); control.Arrange(new Rect(0, 0, 400, 100)); control.SelectedIndex = 1; control.UpdateLayout();
                var layout = control.TemplateNameScope!.Get<DrawingSegmentedPresenter>("PART_ItemsPresenter");
                Check(layout.Containers.Count == 2 && layout.Containers[1].IsSelected && Equals(control.SelectedValue, "B"), "Third-party core-only template operates without Ant Design resources");
                Check(!typeof(DrawingSegmented).Assembly.GetReferencedAssemblies().Any(a => a.Name?.EndsWith(".Styles", StringComparison.Ordinal) == true), "Core assembly must not depend on Styles");
            }
        });
    }

    sealed class Fixture : IDisposable
    {
        public DrawingScene Scene { get; }
        public Surface Surface { get; }
        public IRenderSurfaceRenderer Renderer { get; }
        private long _frame;
        public Fixture(IMxuiApplication app, IDrawingContext drawing)
        {
            Scene = new DrawingScene(app); Surface = new Surface(drawing); Renderer = Scene.CreateRenderer();
            Renderer.Attach(Surface); Renderer.Resize(Surface.Info); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
            // No UI pump in this fixture. Deliver motion completion on the rendering thread.
            Scene.Compositor!.CompletionDispatcher = null; Scene.Animations.CompletionDispatcher = null;
        }
        public void Paint(double milliseconds = 0)
        {
            foreach (var root in Scene.Children.ToArray())
            { root.Measure(Surface.Info.LogicalSize.Width, Surface.Info.LogicalSize.Height); root.Arrange(new Rect(Surface.Info.LogicalSize)); }
            Renderer.Render(new(++_frame, TimeSpan.Zero, TimeSpan.FromMilliseconds(milliseconds)));
        }
        public void Dispose() { Renderer.Detach(); Scene.Dispose(); }
    }
    sealed class Surface(IDrawingContext drawing) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; set; } = new(new Size(800, 600), 800, 600, 1, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new Session(drawing);
        private sealed class Session(IDrawingContext context) : IDrawingSession { public IDrawingContext Context => context; public void Dispose() { } }
    }
}
