using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class TimelineInteractionTests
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
    public void SelectionBindingMotionAndLifetime()
    {
        static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        static DrawingTimelinePresenter Presenter(DrawingTimeline owner) => owner.TemplateNameScope!.Get<DrawingTimelinePresenter>("PART_ItemsPresenter");
        static AntDesignTimelineIndicator Indicator(DrawingTimelineItem item) => item.TemplateNameScope!.Get<AntDesignTimelineIndicator>("PART_Indicator");

        TestSnapshots.Capture(1100, 1400, drawing =>
        {
            using var f = new Fixture(app, drawing);
            using var theme = AntDesignStyles.Attach(f.Scene);
            var vm = new TimelineExampleModel();
            using var timeline = new DrawingTimeline { Width = 900, Margin = new Thickness(24), ItemSelector = static data => {
                var item = (TimelineExampleItem)data!; return new(item.Content, Color: item.Color, IsLoading: item.IsLoading); } };
            timeline.SetBinding(DrawingTimeline.ItemsSourceProperty, new TypedBinding<TimelineExampleModel, IEnumerable?>(vm, static value => value.Items, nameof(TimelineExampleModel.Items)));
            timeline.SetBinding(DrawingTimeline.IsReversedProperty, new TypedBinding<TimelineExampleModel, bool>(vm, static value => value.IsReversed, nameof(TimelineExampleModel.IsReversed)));
            f.Scene.Children.Add(timeline); f.Paint(); var presenter = Presenter(timeline);
            Check(presenter.Containers.Count == 3 && ReferenceEquals(presenter.Containers[0].DataContext, vm.Items[0]), "Ordinary model binding and original DataContext");
            var first = presenter.Containers[0]; vm.Items[0].Content = "Model notification";
            Check(ReferenceEquals(first, presenter.Containers[0]) && first.Text == "Model notification", "Item notifications retain occurrence");
            vm.Items.Move(0, 1); Check(ReferenceEquals(presenter.Containers[1], first), "Move reuses original occurrence");
            vm.IsReversed = true; Check(presenter.Containers[0].SourceIndex == 2 && presenter.Containers[2].IsLast, "Bound reverse preserves source indexes and displayed tail");
            vm.Items.Add(vm.Items[0]); Check(presenter.Containers.Count == 4 && !ReferenceEquals(presenter.Containers[0], presenter.Containers[3]), "Repeated source object gets independent containers");
            var removed = presenter.Containers[0]; vm.Items.RemoveAt(3);
            Check(presenter.Containers.Count == 3 && presenter.Containers.Count(item => ReferenceEquals(item.Item, vm.Items[0])) == 1, "Removing duplicate occurrence settles");
            vm.IsReversed = false; vm.Items.Remove(first.Item as TimelineExampleItem ?? throw new InvalidOperationException());
            Check(first.IsDisposed, "Removed occurrence is disposed");
            timeline.ItemsSource = Array.Empty<object>(); Check(presenter.Containers.Count == 0, "Empty source removes generated containers");
            var typed = new DrawingTimelineEntry { Content = "Observable typed data", Title = "09:00", Color = TimelineColor.Success };
            timeline.ItemSelector = null; timeline.ItemsSource = new[] { typed };
            typed.Content = "Updated typed data"; Check(presenter.Containers[0].Text == "Updated typed data", "Optional BindableObject data notifications");
            timeline.TitleWidth = -1; Check(timeline.TitleWidth == 0, "Invalid metric is rejected");
            timeline.TitleWidth = 140; timeline.Mode = TimelineMode.Alternate;
            timeline.ItemsSource = new[] { new DrawingTimelineInfo("One", "09:00"), new DrawingTimelineInfo(new string('x', 300), "10:00"), new DrawingTimelineInfo("Three", Placement: TimelinePlacement.Start) };
            f.Paint();
            var nodes = presenter.Containers.Select(Indicator).ToArray();
            var axes = presenter.Containers.Select(item => item.TemplateNameScope!.Get<DrawingTimelineLayout>("PART_Layout")).ToArray();
            Check(presenter.Containers[1].Placement == TimelinePlacement.End && presenter.Containers[2].Placement == TimelinePlacement.Start, "Alternate placement and explicit override");
            Check(Math.Abs(nodes[0].LayoutRect.X - nodes[1].LayoutRect.X) < .01 && presenter.Containers[1].DesiredSize.Height > presenter.Containers[0].DesiredSize.Height, "Fixed common rail and long-text wrapping");
            timeline.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint();
            Check(Math.Abs(nodes[0].LayoutRect.X - nodes[1].LayoutRect.X) < .01 && nodes[0].LayoutRect.X > 700, "RTL mirrors the logical start lane consistently");
            timeline.FlowDirection = DrawingFlowDirection.LeftToRight; timeline.TitleWidth = 0; timeline.Orientation = Orientation.Horizontal; f.Paint();
            Check(Math.Abs(nodes[0].LayoutRect.Y - nodes[1].LayoutRect.Y) < .01 && presenter.Containers[1].LayoutRect.X > presenter.Containers[0].LayoutRect.X, "Horizontal alternate rail has shared height");

            var customItem = new TimelineExampleItem("Custom original model");
            timeline.Orientation = Orientation.Vertical; timeline.Mode = TimelineMode.Start;
            timeline.ItemsSource = new[] { customItem }; timeline.ItemSelector = static data => new(((TimelineExampleItem)data!).Content, Icon: "☆");
            timeline.ItemTemplate = new DrawingDataTemplate(data => new DrawingButton { Content = "Command action", Command = ((TimelineExampleItem)data!).Open });
            timeline.TitleTemplate = new DrawingDataTemplate(data => new DrawingTextBlock { Text = "Label: " + ((TimelineExampleItem)data!).Content });
            timeline.IconTemplate = new DrawingDataTemplate(data => new DrawingTextBlock { Text = data?.ToString() }); f.Paint();
            var content = presenter.Containers[0].TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
            Check(content.PresentedContent is DrawingButton && ReferenceEquals(((DrawingElement)content.PresentedContent).DataContext, customItem), "ItemTemplate receives original model");
            ((DrawingButton)content.PresentedContent!).Command!.Execute(null); Check(customItem.Content.StartsWith("已查看：", StringComparison.Ordinal), "Template command remains model driven");
            timeline.ItemTemplate = null; timeline.TitleTemplate = null; timeline.IconTemplate = null;
            var visual = new DrawingTextBlock { Text = "Borrowed visual" }; timeline.ItemSelector = null; timeline.ItemsSource = new[] { new DrawingTimelineInfo(visual) }; f.Paint();
            Check(ReferenceEquals(presenter.Containers[0].TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter").PresentedContent, visual), "Visual content is projected");
            timeline.ItemsSource = new[] { new DrawingTimelineInfo("Loading", IsLoading: true), new DrawingTimelineInfo("Next") }; f.Paint();
            Check(!visual.IsDisposed && visual.VisualParent is null, "Borrowed content is detached without disposal"); visual.Dispose();
            var loading = Indicator(presenter.Containers[0]); Check(loading.IsAnimating, "Loading subscribes shared frame clock");
            app.DrawingAnimationsEnabled = false; f.Paint(); Check(!loading.IsAnimating, "Global animation disable releases loading frame work");
            app.DrawingAnimationsEnabled = true; f.Paint(); Check(loading.IsAnimating, "Global animation enable resumes loading");
            f.Scene.IsReducedMotionPreferred = true; f.Paint(); Check(!loading.IsAnimating, "Reduced motion suppresses loading"); f.Scene.IsReducedMotionPreferred = false;
            timeline.IsVisible = false; f.Paint(); Check(!loading.IsAnimating, "Hidden ancestor cancels loading work");
            timeline.IsVisible = true; f.Paint(); Check(loading.IsAnimating, "Shown ancestor restarts loading on paint");
            var oldPresenter = presenter; var external = new ExternalPresenter();
            timeline.Template = new DrawingControlTemplate(_ => external, context => context.RegisterName("PART_ItemsPresenter", context.Root)); f.Paint();
            var retiredContext = external.Context!; Check(oldPresenter.IsDisposed && !loading.IsAnimating && loading.IsDisposed, "Template replacement retires animation and containers");
            Check(retiredContext.IsActive && retiredContext.GetState(0).Info.IsLoading, "Custom public presenter receives functional state");
            timeline.Template = new DrawingControlTemplate(_ => new DrawingTimelinePresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root)); f.Paint();
            Check(!retiredContext.IsActive && retiredContext.Count == 0, "Retired presenter context becomes inactive");
            try { _ = retiredContext.Owner; throw new InvalidOperationException("Retired context leaked its owner"); } catch (ObjectDisposedException) { }

            var observed = new ObservedItem();
            using (var owner = new DrawingTimeline { ItemsSource = new[] { observed }, ItemSelector = static _ => new("Observed") })
            { Check(observed.Handlers == 1, "Single model observer"); owner.ItemsSource = null; Check(observed.Handlers == 0, "Source replacement releases observer"); owner.ItemsSource = new[] { observed }; owner.Dispose(); Check(observed.Handlers == 0, "Disposal releases observer"); }
            using (var scene = new DrawingScene(null))
            {
                scene.Resources[typeof(DrawingTimeline)] = new DrawingControlTheme(typeof(DrawingTimeline), template: new DrawingControlTemplate(_ => new DrawingTimelinePresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root)));
                scene.Resources[typeof(DrawingTimelineItem)] = new DrawingControlTheme(typeof(DrawingTimelineItem), template: new DrawingControlTemplate(_ => new DrawingContentPresenter(), context => context.PresentContent((DrawingContentPresenter)context.Root)));
                using var independent = new DrawingTimeline { ItemsSource = new[] { "A", "B" } }; scene.Children.Add(independent);
                independent.Measure(600, 300); independent.Arrange(new Rect(0, 0, 600, 300));
                Check(Presenter(independent).Containers.Count == 2 && Presenter(independent).Containers[1].Text == "B", "Third-party templates work without Ant Design resources");
            }
            Check(!typeof(DrawingTimeline).Assembly.GetReferencedAssemblies().Any(reference => reference.Name!.EndsWith(".Styles", StringComparison.Ordinal)), "Core cannot depend on Styles");

            f.Scene.Children.Clear(); using var page = new RenderSampleTimeline { Width = 1000, Margin = new Thickness(24) }; f.Scene.Children.Add(page);
            f.Scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");

            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            { f.Scene.RequestedThemeVariant = variant; f.Paint(); f.Paint(160);  }
            page.Model.Add.Execute(null); Check(Presenter(page.History).Containers.Count == page.Model.Items.Count, "Sample add uses model collection");
            for (var i = 0; i < 5; i++) { page.Model.Rename.Execute(null); f.Paint(16); }
        });
    }

    sealed class ObservedItem : INotifyPropertyChanged
    {
        public int Handlers { get; private set; }
        private PropertyChangedEventHandler? _changed;
        public event PropertyChangedEventHandler? PropertyChanged { add { _changed += value; Handlers++; } remove { _changed -= value; Handlers--; } }
    }
    sealed class ExternalPresenter : DrawingPanel, IDrawingTimelinePresenter
    {
        public IDrawingTimelinePresentationContext? Context { get; private set; }
        public IDisposable Attach(IDrawingTimelinePresentationContext context) { Context = context; return new Lease(this); }
        public void Synchronize() { }
        private sealed class Lease(ExternalPresenter owner) : IDisposable { public void Dispose() => owner.Context = null; }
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
        }
        public void Paint(double milliseconds = 0)
        {
            using (RenderPerformanceDiagnostics.Begin("Smoke.Layout", "Full sample"))
                foreach (var root in Scene.Children.ToArray()) { root.Measure(Surface.Info.LogicalSize.Width, Surface.Info.LogicalSize.Height); root.Arrange(new Rect(Surface.Info.LogicalSize)); }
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
}
