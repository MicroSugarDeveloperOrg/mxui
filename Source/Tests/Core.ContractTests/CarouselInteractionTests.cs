using System.Collections.ObjectModel;
using System.Diagnostics;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

using MicroSugar.Mxui.DrawControls.Styles.Assists;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class CarouselInteractionTests
{
    private readonly MxuiApplication app = TestAppContext.EnsureInitialized();
    private bool previous;

    [TestInitialize]
    public void Initialize()
    {
        previous = app.DrawingAnimationsEnabled;
        app.DrawingAnimationsEnabled = true;
    }

    [TestCleanup]
    public void RestoreMotion() => app.DrawingAnimationsEnabled = previous;

    [TestMethod]
    public void SelectionBindingMotionAndLifetime() => CheckFrames(ExerciseSelection);

    private void ExerciseSelection(Fixture f)
    {
        static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        static T Part<T>(DrawingTemplatedControl owner, string name) where T : class, IDrawingElement => owner.TemplateNameScope!.Get<T>(name);
        static Point Center(IDrawingElement element)
        { var p = new Point(element.LayoutRect.Width / 2, element.LayoutRect.Height / 2); for (var n = element; n is not null; n = n.VisualParent) p = new(p.X + n.LayoutRect.X, p.Y + n.LayoutRect.Y); return p; }
        static void Click(Fixture f, IDrawingElement element)
        {
            var p = Center(element);
            f.Scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = p.X, Y = p.Y });
            f.Scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = p.X, Y = p.Y, Button = MouseButton.Left });
            f.Scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = p.X, Y = p.Y, Button = MouseButton.Left });
        }

        using var theme = AntDesignStyles.Attach(f.Scene);
        f.Scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");

        using var page = new RenderSampleCarousel { Margin = new Thickness(24) }; f.Scene.Children.Add(page); f.Paint(); f.Paint();
        var carousel = page.Main;
        var presenter = Part<DrawingCarouselPresenter>(carousel, "PART_ItemsPresenter");
        var navigation = Part<DrawingCarouselNavigation>(carousel, "PART_Navigation");
        var viewport = (DrawingCarouselViewport)presenter.VisualParent!;
        Check(carousel.SelectedIndex == 0 && presenter.Slides.Count == 4, "Initial required current slide");
        Check(!carousel.GoToCommand.CanExecute(null) && !carousel.GoToCommand.CanExecute("bad"), "Unset and invalid navigation command parameters are safe");
        Click(f, navigation.Dots[1]);
         f.Paint(16);
        Check(carousel.SelectedIndex == 1 && page.Model.Current == 1 && viewport.IsAnimating, "Real pointer dot, two-way binding and theme scroll");
        f.Paint(234);
        f.CheckFrame(bitmap =>
        {
            Check(bitmap.GetPixel(124, 152) == (54, 77, 121, 255) && bitmap.GetPixel(924, 152) == (19, 92, 99, 255), "Scroll middle frame draws both outgoing and incoming pages, with no blank exit");
        });
        f.Paint(600); Check(!viewport.IsAnimating, "Scroll completes");
        carousel.GoTo(3); f.Paint(); Check(viewport.IsAnimating && Math.Abs(presenter.RenderTransform.OffsetX) > 1500, "Nonadjacent dot navigation keeps scroll instead of falling back to fade"); f.Paint(600);
        page.Model.Current = 2; f.Paint(); Check(carousel.SelectedIndex == 2 && navigation.Dots[2].IsCurrent, "Model updates selection and dots");
        page.Model.ToggleAllowed.Execute(null); Check(!carousel.NextCommand.CanExecute(null) && !carousel.Next(), "Business CanExecute blocks navigation");
        Click(f, navigation.Dots[0]); f.Paint(); Check(carousel.SelectedIndex == 2, "Disabled dot cannot navigate"); page.Model.ToggleAllowed.Execute(null);
        carousel.GoTo(3); f.Paint(600); carousel.Next(); f.Paint(); Check(carousel.SelectedIndex == 0 && presenter.SelectionDelta == 1, "Infinite wrap preserves forward direction");
        carousel.IsInfinite = false; Check(!carousel.PreviousCommand.CanExecute(null), "Finite boundary disables previous"); carousel.IsInfinite = true;
        page.Model.Rename.Execute(null); f.Paint();
        var text = Descendants(presenter.Slides[0]).OfType<DrawingTextBlock>().Single(); Check(text.Text?.StartsWith("MVVM 已更新", StringComparison.Ordinal) == true, "Ordinary item property notification reaches static typed template");
        var retired = presenter.Slides[0]; page.Model.Add.Execute(null); f.Paint(); Check(presenter.Slides.Count == 5 && navigation.Dots.Count == 5 && retired.IsDisposed, "Observable source changes retire generated slides");
        page.Model.Slides.Move(0, 3); f.Paint(); Check(carousel.SelectedItem == page.Model.Slides[3], "Collection move preserves selected occurrence");
        page.Model.Slides.RemoveAt(3); f.Paint(); Check(carousel.SelectedIndex >= 0 && presenter.Slides.Count == 4, "Removal normalizes current");
        carousel.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint(); Check(navigation.Dots[0].LayoutRect.X > navigation.Dots[1].LayoutRect.X, "RTL dot order"); carousel.FlowDirection = DrawingFlowDirection.LeftToRight;
        var originalTemplate = carousel.ItemTemplate; var nestedClicks = 0;
        carousel.ItemTemplate = new DrawingDataTemplate(_ => new DrawingButton { Content = "Nested action", Command = new Command(() => nestedClicks++) }); f.Paint(600);
        var nested = Descendants(presenter.CurrentSlide!).OfType<DrawingButton>().Single(); Click(f, nested); Check(nestedClicks == 1, "Navigation overlay preserves actionable slide content");
        carousel.Next(); f.Paint(600); Check(!nested.IsFocused && !nested.IsInputEnabled, "Retired current slide loses focus and input"); carousel.ItemTemplate = originalTemplate; f.Paint(600);

        var timed = page.Fade; timed.AutoPlayInterval = TimeSpan.FromMilliseconds(200); timed.PauseOnHover = false; timed.PauseOnFocus = false; var before = timed.SelectedIndex;
        f.Paint(100); Check(timed.AutoPlayProgress > 0, "Autoplay progress"); f.Paint(120); Check(timed.SelectedIndex != before, "Shared clock advances automatic current slide");
        app.DrawingAnimationsEnabled = false; before = timed.SelectedIndex; f.Paint(1000); Check(timed.SelectedIndex == before && timed.AutoPlayProgress == 0, "Global motion off stops autoplay and progress");
        Check(timed.Next(), "Manual navigation works with motion off"); f.Paint(); Check(!((DrawingCarouselViewport)Part<DrawingCarouselPresenter>(timed, "PART_ItemsPresenter").VisualParent!).IsAnimating, "Motion off switches immediately");
        app.DrawingAnimationsEnabled = true; timed.IsReducedMotionPreferred = true; before = timed.SelectedIndex; f.Paint(1000); Check(timed.SelectedIndex == before, "Reduced motion pauses automatic playback"); timed.IsReducedMotionPreferred = false;
        timed.IsVisible = false; before = timed.SelectedIndex; f.Paint(1000); Check(timed.SelectedIndex == before, "Hidden carousel stops playback"); timed.IsVisible = true; f.Paint(); f.Paint(250); Check(timed.SelectedIndex != before, "Showing resumes playback without hidden-time catch-up");
        timed.AutoPlay = false;

        using var collapse = new DrawingExpander { Width = 600, Margin = new Thickness(0, 1120, 0, 0), Header = "Header", Content = "Body" }; f.Scene.Children.Add(collapse); f.Paint();
        var header = Part<DrawingBorder>(collapse, "PART_Header"); var icon = Part<AntDesignCollapseIcon>(collapse, "PART_ExpandIcon");
        Check(header.Padding == new Thickness(16, 12) && collapse.Padding == new Thickness(16) && collapse.CornerRadius == new CornerRadius(8), "Ant Design default Collapse metrics");
        var commands = 0; var allowed = true; collapse.ToggleCommand = new Command(() => commands++, () => allowed);
        Click(f, header); f.Paint(250); Check(collapse.IsExpanded && commands == 1 && Math.Abs(icon.Angle - 90) < .01, "Header click uses command and rotates start chevron");
        allowed = false; Click(f, header); Check(collapse.IsExpanded && commands == 1, "Collapse respects CanExecute"); allowed = true;
        collapse.Trigger = DisclosureTrigger.Icon; Click(f, header); Check(collapse.IsExpanded, "Icon-only mode ignores header"); Click(f, icon); Check(!collapse.IsExpanded, "Icon-only mode toggles");
        collapse.ShowExpandIcon = false; Check(!collapse.InvokeSemantic(), "Unavailable icon-only trigger is disabled semantically");
        collapse.ShowExpandIcon = true; collapse.Trigger = DisclosureTrigger.Disabled; Check(!collapse.InvokeSemantic(), "Disabled trigger cannot invoke");
        CollapseAssist.SetSize(collapse, CollapseSize.Small); CollapseAssist.SetVariant(collapse, CollapseVariant.Ghost); f.Paint(); Check(collapse.Padding == new Thickness(12) && collapse.BorderThickness == 0, "Small ghost metrics");
        f.Scene.Children.Remove(collapse);

        var old = presenter;
        carousel.Template = new DrawingControlTemplate(_ => new DrawingCarouselPresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root)); f.Paint();
        Check(old.IsDisposed && old.Slides.Count == 0, "Template replacement releases generated slides and motion");
        carousel.ClearValue(DrawingTemplatedControl.TemplateProperty); f.Paint();
        using (var independent = new DrawingScene(null))
        {
            using var plain = new DrawingCarousel { ItemsSource = new[] { "one", "two" }, Template = new DrawingControlTemplate(_ => new DrawingCarouselPresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root)) };
            independent.Children.Add(plain); plain.Measure(600, 200); plain.Arrange(new Rect(0, 0, 600, 200)); Check(plain.Next() && plain.SelectedIndex == 1, "Third-party Core-only template works without Ant Design");
        }
        Check(!typeof(DrawingCarousel).Assembly.GetReferencedAssemblies().Any(r => r.Name!.EndsWith(".Styles", StringComparison.Ordinal)), "Core has no Styles dependency");

        f.Scene.Children.Remove(page);
        using (var transition = new DrawingTransitionContentControl { Width = 1000, Height = 300, Margin = new Thickness(24), Padding = Thickness.Zero, BorderThickness = 0, CornerRadius = new CornerRadius(8), PageTransition = DrawingPageTransition.Slide, TransitionDuration = TimeSpan.FromMilliseconds(500) })
        {
            using var first = new DrawingBorder { Background = new SolidColorBrush(Color.FromRgb(54, 77, 121)), Child = new DrawingButton { Content = "Old page action", Width = 180, Height = 40, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            using var second = new DrawingBorder { Background = new SolidColorBrush(Color.FromRgb(19, 92, 99)) };
            transition.Content = first; f.Scene.Children.Add(transition); f.Paint();
            var current = Part<DrawingContentPresenter>(transition, "PART_ContentPresenter"); var outgoing = Part<DrawingTransitionLayer>(transition, "PART_OutgoingPresenter");
            transition.Content = second; f.Paint();
            Check(transition.IsTransitioning && outgoing.PresentedContent == first && !first.IsInputEnabled && !first.IsDisposed, "Transition retains outgoing borrowed page with input disabled");
            for (int frame = 0; frame < 10; frame++) f.Paint(25);
            var bounds = transition.LayoutRect;
            var currentX = current.RenderTransform.OffsetX;
            var outgoingX = outgoing.RenderTransform.OffsetX;
            f.CheckFrame(bitmap =>
            {
                var a = bitmap.GetPixel((int)bounds.X + 10, (int)bounds.Y + 26); var b = bitmap.GetPixel((int)bounds.Right - 14, (int)bounds.Y + 26);
                Check(a == (54, 77, 121, 255) && b == (19, 92, 99, 255), $"Transition middle frame keeps old page exiting while new page enters: {a}, {b}, {bounds}, {current.LayoutRect}, {currentX}, {outgoingX}, {bitmap.GetPixel(100,150)}, {bitmap.GetPixel(900,150)}");
            });
            transition.PauseTransition(); f.Paint(100); Check(transition.IsTransitionPaused, "Paired page transition pauses together"); transition.ResumeTransition(); f.Paint(300);
            Check(!transition.IsTransitioning && outgoing.PresentedContent is null && first.VisualParent is null && first.LogicalParent is null && !first.IsDisposed, "Completion releases borrowed old page without disposing it");
            transition.Content = first; f.Paint(100); transition.Content = second; f.Paint(100); Check(transition.Content == second && transition.IsTransitioning, "Rapid A/B/A navigation can reclaim retained borrowed pages");
            app.DrawingAnimationsEnabled = false; f.Paint(); Check(!transition.IsTransitioning && outgoing.PresentedContent is null, "Global motion disable clears outgoing retention"); app.DrawingAnimationsEnabled = true;
            DrawingBorder? generated = null; transition.ContentTemplate = new DrawingDataTemplate(_ => generated = new DrawingBorder()); transition.Content = "model one"; f.Paint(600); var retiring = generated!;
            transition.Content = "model two"; f.Paint(100); Check(!retiring.IsDisposed && outgoing.PresentedContent == retiring, "Generated outgoing template stays alive during exit");
            transition.CompleteTransition(); Check(retiring.IsDisposed && outgoing.PresentedContent is null, "Generated old template is disposed only after exit");
            f.Scene.Children.Remove(transition);
        }
        f.Scene.Children.Add(page); f.Paint(600);

        f.Scene.Children.Remove(page);
        using (var navigationHost = new DrawingNavigationView { Width = 1000, Height = 300, Margin = new Thickness(24), PageTransition = DrawingPageTransition.Slide })
        {
            DrawingBorder? ownedPage = null; navigationHost.Register("one", _ => ownedPage = new DrawingBorder()); navigationHost.Register("two", _ => new DrawingBorder());
            f.Scene.Children.Add(navigationHost); Check(navigationHost.Navigate("one"), "Navigation first factory page"); f.Paint();
            var retiring = ownedPage!; Check(navigationHost.Navigate("two"), "Navigation second factory page"); f.Paint(100);
            Check(!retiring.IsDisposed && navigationHost.IsTransitioning, "Noncached navigation page remains alive during exit");
            navigationHost.CompleteTransition(); Check(retiring.IsDisposed, "Navigation factory ownership disposes evicted page after exit");
            f.Scene.Children.Remove(navigationHost);
        }
        f.Scene.Children.Add(page); f.Paint(600);

        f.Scene.Children.Remove(page);
        Check(f.Scene.Compositor!.LastCallbackError is null && f.Scene.Animations.LastCallbackError is null, "Animation completion callbacks remain valid");
        static IEnumerable<IDrawingElement> Descendants(IDrawingElement root)
        { yield return root; if (root is IDrawingContainer parent) foreach (var child in parent.Children) foreach (var descendant in Descendants(child)) yield return descendant; }
    }

    // Preserve two intermediate frames while keeping all text on the same render host.
    private void CheckFrames(Action<Fixture> exercise)
    {
        var checks = new List<Action<Frame>>();
        var pixels = TestSnapshots.Capture(1100, 3 * 1400, drawing =>
        {
            using var fixture = new Fixture(app, drawing);
            exercise(fixture);
            checks.AddRange(fixture.Checks);
        }).CopyRgba32Pixels();
        Assert.AreEqual(2, checks.Count);
        for (int i = 0; i < checks.Count; i++) checks[i](new Frame(pixels, i));
    }

    private sealed class Frame(byte[] pixels, int index)
    {
        public (byte Red, byte Green, byte Blue, byte Alpha) GetPixel(int x, int y)
        {
            var offset = 4 * ((index * 1400 + y) * 1100 + x);
            return (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
        }
    }

    sealed class Fixture : IDisposable
    {
        public DrawingScene Scene { get; }
        private readonly IDrawingContext _drawing;
        internal readonly List<Action<Frame>> Checks = [];
        internal void CheckFrame(Action<Frame> check) => Checks.Add(check);
        public Surface Surface { get; }
        public IRenderSurfaceRenderer Renderer { get; }
        private long _frame;
        public Fixture(IMxuiApplication app, IDrawingContext drawing)
        {
            _drawing = drawing;
            Scene = new DrawingScene(app); Surface = new Surface(drawing); Renderer = Scene.CreateRenderer();
            Renderer.Attach(Surface); Renderer.Resize(Surface.Info);
            // A console fixture has no UI dispatcher pump. Deliver completion on this render thread.
            Scene.Compositor!.CompletionDispatcher = null; Scene.Animations.CompletionDispatcher = null;
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
        }
        public void Paint(double milliseconds = 0)
        {
            using (RenderPerformanceDiagnostics.Begin("Smoke.Layout", "Full sample"))
                foreach (var root in Scene.Children.ToArray()) { root.Measure(Surface.Info.LogicalSize.Width, Surface.Info.LogicalSize.Height); root.Arrange(new Rect(Surface.Info.LogicalSize)); }
            using var saved = _drawing.Save();
            _drawing.ConcatTransform(DrawingTransform.Translation(0, Checks.Count * 1400));
            _drawing.ClipRectangle(new Rect(0, 0, 1100, 1400));
            using (RenderPerformanceDiagnostics.Begin("Smoke.Render", "Full sample")) Renderer.Render(new(++_frame, TimeSpan.Zero, TimeSpan.FromMilliseconds(milliseconds)));
        }
        public void Dispose() { Renderer.Detach(); Scene.Dispose(); }
    }
    sealed class Surface(IDrawingContext drawing) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; set; } = new(new Size(1100, 1400), 1100, 1400, 1, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new Session(drawing);
        private sealed class Session(IDrawingContext context) : IDrawingSession { public IDrawingContext Context => context; public void Dispose() { } }
    }

    private static class ButtonChecks
    {
        private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static Brush Token(DrawingElement owner, string key) { Check(owner.TryFindResource("antd." + key, out var value), "Missing token " + key); return (Brush)value!; }
        private static T Part<T>(DrawingTemplatedControl owner, string name) where T : class, IDrawingElement => owner.TemplateNameScope!.Get<T>(name);
        private static DrawingButton Button(string classes)
        { var button = new DrawingButton { Content = "Button" }; foreach (var name in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) button.StyleClasses.Add(name); return button; }
        public static void Run(Fixture fixture, MxuiApplication app)
        {

            app.DrawingAnimationsEnabled = false;
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                fixture.Scene.RequestedThemeVariant = variant;
                foreach (var classes in new[] { "", "primary", "dashed", "text", "link", "error", "primary error", "dashed error", "text error", "link error", "ghost", "primary ghost", "error ghost" })
                {
                    using var button = Button(classes); fixture.Scene.Children.Add(button); fixture.Paint();
                    var chrome = Part<AntDesignInteractionBorder>(button, "PART_Container");
                    var caption = Part<DrawingContentPresenter>(button, "PART_ContentPresenter");
                    var flat = classes.Contains("text") || classes.Contains("link"); var ghost = classes.Contains("ghost");
                    var solid = classes.Contains("primary") && !ghost;
                    Check(Equals(chrome.Background, ghost || flat ? Brushes.Transparent : Token(button, solid ? classes.Contains("error") ? "error" : "primary" : "surface")), classes + " normal background");
                    if (classes.Contains("error") && !solid) Check(Equals(caption.Foreground, Token(button, "error")), classes + " danger label");
                    button.IsEnabled = false;
                    button.IsLoading = true; Check(button.Cursor == CursorShape.No, "Disabled cursor wins over loading"); button.IsLoading = false;
                    Check(Equals(chrome.Background, flat || ghost ? Brushes.Transparent : Token(button, "surface-disabled")), classes + " disabled background");
                    Check(Equals(caption.Foreground, Token(button, "text-disabled")), classes + " disabled label");
                    button.IsEnabled = true;
                    button.OnPointerEntered(new(PointerPhase.Entered, PointerDeviceType.Mouse) { X = 10, Y = 10 });
                    if (classes == "text error") Check(Equals(chrome.Background, Token(button, "error-bg-hover")), "Danger text hover surface");
                    fixture.Scene.Children.Remove(button);
                }
            }

            using (var button = Button("primary"))
            {
                fixture.Scene.Children.Add(button); fixture.Paint();
                fixture.Paint(); Check(button.DesiredSize.Height == 32 && button.FontSize == 14 && button.HorizontalAlignment == HorizontalAlignment.Left, "Default metrics and intrinsic width");
                ButtonAssist.SetSize(button, ButtonSize.Small); fixture.Paint(); Check(button.DesiredSize.Height == 24 && button.FontSize == 14 && button.Padding.Left == 7, "Small metrics");
                ButtonAssist.SetSize(button, ButtonSize.Large); fixture.Paint(); Check(button.DesiredSize.Height == 40 && button.FontSize == 16, "Large metrics");
                ButtonAssist.SetShape(button, ButtonShape.Circle); fixture.Paint(); Check(button.DesiredSize.Width == 40 && button.CornerRadius == new CornerRadius(20), "Circle metrics");
                ButtonAssist.SetShape(button, ButtonShape.Default); Check(double.IsNaN(button.Width), "Circle width contribution retires");
                ButtonAssist.SetIsBlock(button, true); Check(button.HorizontalAlignment == HorizontalAlignment.Stretch, "Explicit block");
                button.Height = 55; button.CornerRadius = new CornerRadius(3); ButtonAssist.SetSize(button, ButtonSize.Small);
                Check(button.Height == 55 && button.CornerRadius == new CornerRadius(3), "Local metrics win");
                button.ClearValue(DrawingElement.HeightProperty); button.ClearValue(DrawingElement.CornerRadiusProperty);
                using var left = new DrawingTextBlock { Text = "+" }; ControlAssist.SetInnerLeftContent(button, left);
                fixture.Paint();
                var inline = Part<AntDesignButtonContent>(button, "PART_InlineContent");
                var leading = Part<DrawingContentPresenter>(button, "PART_LeftContentPresenter"); var center = Part<DrawingContentPresenter>(button, "PART_ContentPresenter");
                Check(Math.Abs(center.LayoutRect.X - leading.LayoutRect.Right - 8) < .01, "Icon gap 8");
                ControlAssist.SetInnerLeftContent(button, null); fixture.Paint(); Check(center.LayoutRect.X == 0, "Empty slots leave no gap");
                ControlAssist.SetInnerLeftContent(button, left);
                button.IsLoading = true; fixture.Paint(); Check(!leading.IsVisible && !left.IsDisposed, "Loading replaces borrowed leading icon without disposal");
                var oldChrome = Part<AntDesignInteractionBorder>(button, "PART_Container"); var oldSpinner = Part<AntDesignButtonLoading>(button, "PART_Loading");
                button.Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.RegisterName("PART_ContentPresenter", context.Root));
                fixture.Paint();
                Check(oldChrome.IsDisposed && oldSpinner.IsDisposed && inline.IsDisposed && !left.IsDisposed, "Template retirement releases parts, not user icon");
                Check(double.IsNaN(button.Height) && button.IsLoading, "Template metrics removed while business loading survives");
                fixture.Scene.Children.Remove(button);
            }
            // Functional loading works in a third-party template installation with no Ant Design resources.
            using (var plainScene = new DrawingScene(null))
            using (var plain = new DrawingButton { Content = "Third party", Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.RegisterName("PART_ContentPresenter", context.Root)) })
            {
                var calls = 0; var allowed = true; var command = new Command(() => calls++, () => allowed); plain.Command = command;
                plainScene.Children.Add(plain); plain.Measure(400, 100); plain.Arrange(new Rect(0, 0, 200, 32));
                plain.OnClick(); Check(calls == 1, "Core-only command"); plain.IsLoading = true;
                Check(plain.IsEnabledEffective && !plain.CanActivate && !plain.StyleStates.Contains("disabled") && plain.StyleStates.Contains("loading"), "Loading is separate from disabled");
                plain.OnClick(); plain.OnGotFocus(EventArgs.Empty); plain.OnKeyDown(new(Key.Return)); plain.OnKeyDown(new(Key.Space)); plain.OnKeyUp(new(Key.Space));
                plain.HotKey = new(Key.F2); plain.TryHandleKeyGesture(new(Key.F2)); Check(!plain.InvokeSemantic() && calls == 1, "Loading blocks direct, key, gesture and semantic activation");
                plain.IsLoading = false; allowed = false; command.RaiseCanExecuteChanged(); plain.OnClick(); Check(calls == 1 && !plain.IsEnabledEffective, "CanExecute still gates");
                allowed = true; command.RaiseCanExecuteChanged(); plain.OnClick(); Check(calls == 2, "Command resumes");
            }
            using (var toggle = new DrawingToggleButton { IsLoading = true }) { toggle.OnClick(); Check(toggle.IsChecked == false, "Loading toggle cannot mutate checked value"); }
            using (var control = new DrawingSwitch())
            {
                DrawingButton button = control; button.IsLoading = true;
                Check(control.IsLoading && !control.IsEnabledEffective && !button.CanActivate, "Existing Switch loading policy preserved through base reference");
                control.SetValue(DrawingButton.IsLoadingProperty, false);
                Check(!control.IsLoading && ReferenceEquals(DrawingButton.IsLoadingProperty, DrawingSwitch.IsLoadingProperty), "Switch and button bindings share one loading property identity");
            }

            using var page = new RenderSampleButtons { Margin = new Thickness(24) }; fixture.Scene.Children.Add(page); fixture.Paint();
            var inputBytes = GC.GetTotalAllocatedBytes(true); var inputWatch = Stopwatch.StartNew();
            Click(fixture, page.Submit);
             fixture.Paint();
            Check(page.Model.IsLoading && page.Submit.IsLoading && page.Model.Submissions == 1 && page.Submit.IsEnabledEffective, "Pointer submit drives bound loading without disabling button");
            Click(fixture, page.Submit); page.Submit.OnClick(); Check(page.Model.Submissions == 1, "Repeated submit blocked");
            var spinner = Part<AntDesignButtonLoading>(page.Submit, "PART_Loading");
            Check(!spinner.IsAnimating && spinner.IsVisible, "Global motion disabled leaves a static loading glyph");
            app.DrawingAnimationsEnabled = true; fixture.Paint(16); Check(spinner.IsAnimating, "Global animation enable resumes spinner");
            fixture.Scene.IsReducedMotionPreferred = true; fixture.Paint(); Check(!spinner.IsAnimating && page.Model.IsLoading, "Reduced motion stops rotation, preserves business state");
            fixture.Scene.ClearValue(DrawingElement.IsReducedMotionPreferredProperty); fixture.Paint(16); Check(spinner.IsAnimating, "Motion preference reset resumes");
            page.IsVisible = false; fixture.Paint(16); Check(!spinner.IsAnimating, "Hidden ancestor stops frame subscription");
            page.IsVisible = true; fixture.Paint(16); Check(spinner.IsAnimating, "Shown ancestor resumes on paint");
            page.Model.Complete.Execute(null); fixture.Paint(); Check(!page.Submit.IsLoading && !spinner.IsAnimating, "MVVM completion retires spinner");
            var submitChrome = Part<AntDesignInteractionBorder>(page.Submit, "PART_Container"); page.Submit.OnClick(); fixture.Paint();
            Check(!submitChrome.IsWaveActive, "Loading transition retires click wave"); page.Model.Complete.Execute(null); fixture.Paint();
            fixture.Scene.OnKeyDown(new(Key.Tab)); page.Submit.Focus(); fixture.Paint();
            Check(Part<DrawingFocusAdorner>(page.Submit, "PART_FocusAdorner").IsVisible && submitChrome.BorderThickness == 1, "Keyboard focus adorner without layout border change");
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            { fixture.Scene.RequestedThemeVariant = theme; fixture.Paint(); fixture.Paint(250);  }
            app.DrawingAnimationsEnabled = false; fixture.Paint(); Check(!spinner.IsAnimating, "Final motion cancellation");

        }
        private static void Click(Fixture fixture, IDrawingElement element)
        {
            double x = element.LayoutRect.Width / 2, y = element.LayoutRect.Height / 2;
            for (var node = element; node is not null; node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
            fixture.Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = x, Y = y });
            fixture.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = x, Y = y, Button = MouseButton.Left });
            fixture.Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { X = x, Y = y, Button = MouseButton.Left });
        }
    }

    [TestMethod]
    public void ButtonThemeAndInteraction()
    {
        TestSnapshots.Capture(1100, 1400, drawing =>
        {
            using var fixture = new Fixture(app, drawing);
            using var theme = AntDesignStyles.Attach(fixture.Scene);
            ButtonChecks.Run(fixture, app);
        });
    }

    private static class ExpanderCornerChecks
    {
        public static void Run(Fixture fixture)
        {

            var page = new DrawingStack { Width = 1000, Margin = new Thickness(24), Spacing = 16, VerticalAlignment = VerticalAlignment.Top };
            var cases = new List<(DrawingExpander Expander, DrawingBorder Reference)>();
            var directions = new[] { ExpandDirection.Down, ExpandDirection.Up, ExpandDirection.Left, ExpandDirection.Right };
            page.Children.Add(new DrawingTextBlock { Text = "Expander · 实际展开面板 / 无内容覆盖的参考边框", FontSize = 20 });
            foreach (var direction in directions)
            {
                var index = cases.Count;
                var brush = new SolidColorBrush(Color.FromRgb(220, 32, 180));
                var background = new SolidColorBrush(Color.FromRgb(20, 20, 20));
                var radius = new CornerRadius(index % 2 == 0 ? 8 : 16);
                var expander = new DrawingExpander
                {
                    Width = 480, Height = 148, IsExpanded = true, ExpandDirection = direction, Header = direction.ToString(),
                    Background = background, BorderBrush = brush, BorderThickness = index % 2 == 0 ? 1 : 2, CornerRadius = radius,
                    // Zero padding with opaque user content must not erase the outline either.
                    Padding = index >= 2 ? Thickness.Zero : new Thickness(16),
                    Content = new DrawingBorder { Background = new SolidColorBrush(Color.FromRgb(245, 245, 245)) }
                };
                var reference = new DrawingBorder { Width = 480, Height = 148, Background = background, BorderBrush = brush, BorderThickness = expander.BorderThickness, CornerRadius = radius };
                var row = new DrawingSpace { Spacing = 20 }; row.Children.Add(expander); row.Children.Add(reference); page.Children.Add(row); cases.Add((expander, reference));
            }
            fixture.Scene.Children.Add(page);
            var missing = 0; var expected = 0;
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                fixture.Scene.RequestedThemeVariant = variant; fixture.Paint(); fixture.Paint(250);
                var regions = cases.Select(pair => (actual: Origin(pair.Item1), control: Origin(pair.Item2),
                    width: (int)pair.Item2.LayoutRect.Width, height: (int)pair.Item2.LayoutRect.Height)).ToArray();
                fixture.CheckFrame(bitmap =>
                {
                    foreach (var (actual, control, width, height) in regions)
                    {
                        var lost = 0; var samples = 0;
                        foreach (var right in new[] { false, true }) foreach (var bottom in new[] { false, true })
                            for (var y = 0; y < 24; y++) for (var x = 0; x < 24; x++)
                            {
                                var dx = right ? width - 1 - x : x;
                                var dy = bottom ? height - 1 - y : y;
                                var pixel = bitmap.GetPixel((int)control.X + dx, (int)control.Y + dy);
                                // Only strongly covered border pixels; ignore antialiasing fringes and background ink.
                                if (pixel.Red < 170 || pixel.Blue < 130 || pixel.Green > 60) continue;
                                samples++;
                                var drawn = bitmap.GetPixel((int)actual.X + dx, (int)actual.Y + dy);
                                if (drawn.Red <= drawn.Green + 60 || drawn.Blue <= drawn.Green + 40) lost++;
                            }

                        expected += samples; missing += lost;
                    }
                    if (variant == ThemeVariant.Dark && (expected < 100 || missing != 0))
                        throw new InvalidOperationException($"Expanded corner outline lost {missing}/{expected} reference border pixels.");
                });
            }

            DisposeTree(page); fixture.Scene.Children.Remove(page);
            var examples = new DrawingStack { Width = 1000, Margin = new Thickness(24), Spacing = 16, VerticalAlignment = VerticalAlignment.Top };
            examples.Children.Add(new DrawingTextBlock { Text = "Expander 展开圆角 · 默认主题", FontSize = 24 });
            var panels = new List<DrawingExpander>();
            foreach (var direction in directions)
            {
                var body = new DrawingStack { Spacing = 8 }; body.Children.Add(new DrawingTextBlock { Text = "展开后外框弧线保持连续；内容与外观模板分离。" }); body.Children.Add(new DrawingTextBox { Text = "折叠再展开，输入内容保留。" });
                var panel = new DrawingExpander { Header = $"{direction} / 展开方向", ExpandDirection = direction, IsExpanded = true, Content = body };
                examples.Children.Add(panel); panels.Add(panel);
            }
            fixture.Scene.Children.Add(examples);
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            { fixture.Scene.RequestedThemeVariant = variant; fixture.Paint(); fixture.Paint(250);  }
            DisposeTree(examples); fixture.Scene.Children.Remove(examples);

        }
        private static Point Origin(IDrawingElement element)
        { double x = 0, y = 0; for (var node = element; node is not null; node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; } return new Point(x, y); }
        private static void DisposeTree(IDrawingElement root)
        {
            // Capture before owners retire their templates; borrowed body controls are owned by this fixture.
            var nodes = Snapshot(root).ToArray(); foreach (var node in nodes) if (!node.IsDisposed) node.Dispose();
            static IEnumerable<IDrawingElement> Snapshot(IDrawingElement node)
            { yield return node; if (node is IDrawingContainer parent) foreach (var child in parent.Children) foreach (var nested in Snapshot(child)) yield return nested; }
        }
    }

    [TestMethod]
    public void ExpanderCornerThemeAndInteraction()
    {
        CheckFrames(fixture =>
        {
            using var theme = AntDesignStyles.Attach(fixture.Scene);
            ExpanderCornerChecks.Run(fixture);
        });
    }
}
