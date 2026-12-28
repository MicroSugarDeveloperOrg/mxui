using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class StepsInteractionTests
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
        static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        static DrawingStepsPresenter Presenter(DrawingSteps steps) => steps.TemplateNameScope!.Get<DrawingStepsPresenter>("PART_ItemsPresenter");
        static Point Center(DrawingElement element)
        {
            var point = new Point(element.LayoutRect.Width / 2, Math.Min(16, element.LayoutRect.Height / 2));
            for (IDrawingElement? node = element; node is DrawingElement current; node = node.VisualParent) point = new Point(point.X + current.LayoutRect.X, point.Y + current.LayoutRect.Y);
            return point;
        }

        TestSnapshots.Capture(1100, 1200, drawing =>
        {
            using var f = new Fixture(app, drawing);
            using var theme = AntDesignStyles.Attach(f.Scene);
            var vm = new TestModel();
            using var steps = new DrawingSteps { Width = 900, Margin = new Thickness(24), IsResponsive = false,
                ItemSelector = static data => { var item = (StepsExampleItem)data!; return new(item.Title, item.Description, item.SubTitle, Status: item.Status, IsEnabled: item.IsEnabled); }, IsNavigationEnabled = true };
            steps.SetBinding(DrawingSteps.ItemsSourceProperty, new TypedBinding<TestModel, IEnumerable?>(vm, static model => model.Items, nameof(TestModel.Items)));
            steps.SetBinding(DrawingSteps.CurrentIndexProperty, new TypedBinding<TestModel, int>(vm, static model => model.CurrentIndex, nameof(TestModel.CurrentIndex), BindingMode.TwoWay, static (model, index) => model.CurrentIndex = index));
            steps.NavigateCommand = vm.Navigate;
            f.Scene.Children.Add(steps); f.Paint(); var presenter = Presenter(steps);
            Check(steps.CurrentIndex == 1 && ReferenceEquals(steps.CurrentItem, vm.Items[1]) && presenter.Containers.Count == 4, "ViewModel initializes source/current state");
            Check(presenter.Containers[0].Status == StepStatus.Finish && presenter.Containers[1].Status == StepStatus.Process && presenter.Containers[2].Status == StepStatus.Wait, "Functional state inference");
            Check(!steps.RequestNavigation(3) && steps.CurrentIndex == 1 && vm.Invocations == 0, "CanExecute blocks navigation before state changes");
            Check(steps.RequestNavigation(2) && vm.CurrentIndex == 2 && vm.Invocations == 1 && vm.LastRequest?.PreviousIndex == 1 && ReferenceEquals(vm.LastRequest.Item, vm.Items[2]), "User navigation writes back and executes a typed request once");
            vm.CurrentIndex = 0; Check(steps.CurrentIndex == 0 && vm.Invocations == 1, "Programmatic ViewModel updates do not execute user commands");
            vm.AllowLast = true; Check(presenter.Containers[3].CanNavigate, "CanExecuteChanged updates containers");
            vm.Items[2].IsEnabled = false; Check(!steps.RequestNavigation(2) && !presenter.Containers[2].CanNavigate, "Observable item disabling gates input");
            vm.Items[0].Title = "Updated ordinary model"; Check(presenter.Containers[0].Title == vm.Items[0].Title && ReferenceEquals(presenter.Containers[0].DataContext, vm.Items[0]), "Item projection refreshes and preserves original DataContext");
            vm.Items[0].Status = StepStatus.Error; Check(presenter.Containers[0].Status == StepStatus.Error, "Explicit item status overrides inferred status"); vm.Items[0].Status = null;
            steps.Status = StepStatus.Error; Check(presenter.Containers[0].Status == StepStatus.Error, "Owner current status"); steps.Status = StepStatus.Process;
            var firstContainer = presenter.Containers[0]; var current = steps.CurrentItem;
            vm.Items.Move(0, 1); Check(steps.CurrentIndex == 1 && ReferenceEquals(steps.CurrentItem, current) && ReferenceEquals(presenter.Containers[1], firstContainer), "Move retains selected occurrence and container");
            vm.Items.Insert(0, new("Inserted", "Collection notification")); Check(steps.CurrentIndex == 2 && vm.CurrentIndex == 2 && ReferenceEquals(steps.CurrentItem, current), "Insert maps current occurrence and writes index back");
            vm.Items.RemoveAt(0); Check(steps.CurrentIndex == 1 && ReferenceEquals(steps.CurrentItem, current), "Remove before current remaps index");
            var retired = presenter.Containers[1]; vm.Items.RemoveAt(1); Check(retired.IsDisposed && !ReferenceEquals(steps.CurrentItem, current), "Removed container retires while model data remains usable");
            steps.CurrentIndex = vm.Items.Count; Check(steps.CurrentItem is null && presenter.Containers.All(item => item.Status == StepStatus.Finish), "Index at count represents completed flow");
            steps.CurrentIndex = -1; Check(presenter.Containers.All(item => item.Status == StepStatus.Wait), "No current step represents waiting flow");

            using var byItem = new DrawingSteps { Width = 900, Margin = new Thickness(24, 150, 0, 0), IsResponsive = false, IsNavigationEnabled = true };
            var selection = new ItemModel { Current = vm.Items[1] };
            byItem.SetBinding(DrawingSteps.CurrentItemProperty, new TypedBinding<ItemModel, object?>(selection, static model => model.Current, nameof(ItemModel.Current), BindingMode.TwoWay, static (model, item) => model.Current = item));
            byItem.ItemsSource = vm.Items;
            Check(byItem.CurrentIndex == 1 && ReferenceEquals(byItem.CurrentItem, selection.Current), "Item bound before source resolves when data arrives");
            f.Scene.Children.Add(byItem); f.Paint(); byItem.RequestNavigation(0); Check(ReferenceEquals(selection.Current, vm.Items[0]), "CurrentItem navigation writes back");
            selection.Current = vm.Items[2]; Check(byItem.CurrentIndex == 2, "CurrentItem source update navigates programmatically");
            byItem.IsNavigationEnabled = false; Check(!byItem.RequestNavigation(0), "Read-only progress cannot navigate");
            byItem.IsNavigationEnabled = true; byItem.IsEnabled = false; Check(!byItem.RequestNavigation(0), "Disabled control cannot navigate"); byItem.IsEnabled = true;

            steps.CurrentIndex = 0; steps.Focus(); f.Paint();
            steps.OnKeyDown(new KeyEventArgs(Key.Right)); Check(steps.CurrentIndex == 2, "Arrow skips disabled model item");
            steps.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint();
            steps.OnKeyDown(new KeyEventArgs(Key.Right)); Check(steps.CurrentIndex == 0, "RTL key maps to logical order");
            steps.FlowDirection = DrawingFlowDirection.LeftToRight; steps.Orientation = Orientation.Vertical; f.Paint();
            steps.OnKeyDown(new KeyEventArgs(Key.End)); Check(steps.CurrentIndex == 2, "End visits final available step");
            steps.OnKeyDown(new KeyEventArgs(Key.Home)); Check(steps.CurrentIndex == 0, "Home visits first available step");
            steps.Orientation = Orientation.Horizontal; f.Paint();
            var point = Center(presenter.Containers[2]);
            f.Scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = point.X, Y = point.Y });
            f.Scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = point.X, Y = point.Y, Button = MouseButton.Left });
            f.Scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = point.X, Y = point.Y, Button = MouseButton.Left });
            Check(steps.CurrentIndex == 2, "Real pointer navigates through passive item content");
            Check(steps.GetSemanticItem(2)?.SemanticIsSelected == true && steps.GetSemanticItem(1)?.SelectSemantic(true) == false, "Accessibility exposes current state and honors disabled items");
            steps.IsResponsive = true; steps.Width = 400; f.Paint(); Check(presenter.EffectiveOrientation == Orientation.Vertical && steps.Orientation == Orientation.Horizontal, "Responsive layout does not overwrite bound orientation");
            steps.Width = 900; f.Paint(); Check(presenter.EffectiveOrientation == Orientation.Horizontal, "Responsive layout restores horizontal orientation");
            steps.Percent = 10; steps.CurrentIndex = 0; f.Paint(); f.Paint(350);
            var ring = presenter.Containers[0].TemplateNameScope!.Get<AntDesignStepsIndicator>("PART_Indicator");
            steps.Percent = 80; f.Paint(); f.Paint(100); Check(ring.HasProgress && ring.Progress > 10 && ring.Progress < 80, "Percentage transition belongs to the style");
            app.DrawingAnimationsEnabled = false; Check(Math.Abs(ring.Progress - 80) < .001 && !f.Scene.Animations.HasActiveAnimations, "Global animation disable snaps style progress and releases work");
            steps.Percent = 25; f.Paint(); Check(ring.Progress == 25, "Disabled animations apply final values directly"); app.DrawingAnimationsEnabled = true;
            f.Scene.IsReducedMotionPreferred = true; steps.Percent = 60; f.Paint(); Check(ring.Progress == 60, "Reduced motion also suppresses style transitions"); f.Scene.IsReducedMotionPreferred = false;

            var itemCommandCalls = 0; var canItemCommand = false;
            var itemCommand = new Command<object?>(_ => itemCommandCalls++, _ => canItemCommand);
            using var typed = new DrawingSteps { ItemsSource = new[] { new DrawingStep { Title = "Typed item", Command = itemCommand, CommandParameter = "item argument" } }, IsNavigationEnabled = true, IsResponsive = false };
            Check(!typed.RequestNavigation(0), "Item command has its own gate"); canItemCommand = true; itemCommand.RaiseCanExecuteChanged();
            Check(typed.RequestNavigation(0) && itemCommandCalls == 1, "Item command executes once");
            var root = new DrawingStepsPresenter();
            steps.Template = new DrawingControlTemplate(_ => root, context => context.RegisterName("PART_ItemsPresenter", context.Root)); f.Paint();
            Check(presenter.IsDisposed && ReferenceEquals(steps.CurrentItem, vm.Items[0]) && root.Containers.Count == vm.Items.Count, "Replacing owner template releases old presenter and preserves functional state");
            var externalPresenter = new ExternalPresenter();
            using (var external = new DrawingSteps { ItemsSource = new[] { "One", "Two" }, IsNavigationEnabled = true,
                Template = new DrawingControlTemplate(_ => externalPresenter, context => context.RegisterName("PART_ItemsPresenter", context.Root)) })
            {
                f.Scene.Children.Add(external); f.Paint();
                var context = externalPresenter.Context!;
                Check(context.GetState(0).Info.Title == "One" && context.RequestNavigation(1) && external.CurrentIndex == 1, "Independent presenter consumes public context and navigation");
                f.Scene.Children.Remove(external); external.Dispose();
                Check(!context.IsActive && !context.RequestNavigation(0), "Retired third-party presenter context cannot mutate its former owner");
            }
            var observed = new ObservedItem();
            using (var observedControl = new DrawingSteps { ItemsSource = new[] { observed }, ItemSelector = static item => new(((ObservedItem)item!).Title), NavigateCommand = vm.Navigate })
            {
                Check(observed.Handlers == 1, "Source item has one owner subscription");
                observedControl.ItemsSource = Array.Empty<object>(); Check(observed.Handlers == 0, "Replacing source unsubscribes old items");
                observedControl.ItemsSource = new[] { observed }; observedControl.Dispose();
                Check(observed.Handlers == 0, "Disposal unsubscribes borrowed models");
            }
            using (var custom = new DrawingScene(null))
            {
                custom.Resources[typeof(DrawingSteps)] = new DrawingControlTheme(typeof(DrawingSteps), template: new DrawingControlTemplate(
                    _ => new DrawingStepsPresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root)));
                custom.Resources[typeof(DrawingStepsItem)] = new DrawingControlTheme(typeof(DrawingStepsItem), template: new DrawingControlTemplate(
                    _ => new DrawingContentPresenter(), context => context.PresentContent((DrawingContentPresenter)context.Root)));
                using var thirdParty = new DrawingSteps { ItemsSource = new[] { "A", "B" }, IsNavigationEnabled = true };
                custom.Children.Add(thirdParty); thirdParty.Measure(600, 150); thirdParty.Arrange(new Rect(0, 0, 600, 150));
                Check(thirdParty.RequestNavigation(1) && Presenter(thirdParty).Containers[1].IsCurrent, "Core-only third-party templates function without Ant Design resources");
            }
            Check(!typeof(DrawingSteps).Assembly.GetReferencedAssemblies().Any(reference => reference.Name!.EndsWith(".Styles", StringComparison.Ordinal)), "Core cannot reference style library");

            f.Scene.Children.Clear();
            using var page = new RenderSampleSteps { Width = 1000, Margin = new Thickness(24) }; f.Scene.Children.Add(page);
            f.Scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");

            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                f.Scene.RequestedThemeVariant = variant; f.Paint(); f.Paint(350);

            }
            page.Model.Rename.Execute(null); Check(Presenter(page.Workflow).Containers[0].Title == page.Model.Items[0].Title, "Sample rename is model-driven");
            page.Model.Add.Execute(null); Check(Presenter(page.Workflow).Containers.Count == page.Model.Items.Count, "Sample collection update is model-driven");
            for (var i = 0; i < 5; i++) { page.Model.CurrentIndex = i % 3; f.Paint(16); }
        });
    }

    sealed class TestModel : INotifyPropertyChanged
    {
        public ObservableCollection<StepsExampleItem> Items { get; } = new() { new("One", "First"), new("Two", "Second"), new("Three", "Third"), new("Four", "Fourth") };
        private int _index = 1; private bool _allow;
        public int CurrentIndex { get => _index; set { if (_index == value) return; _index = value; PropertyChanged?.Invoke(this, new(nameof(CurrentIndex))); } }
        public bool AllowLast { get => _allow; set { _allow = value; Navigate.RaiseCanExecuteChanged(); } }
        public int Invocations { get; private set; }
        public DrawingStepNavigationRequest? LastRequest { get; private set; }
        public Command<DrawingStepNavigationRequest> Navigate { get; }
        public TestModel() { Navigate = new(request => { Invocations++; LastRequest = request; }, request => request.Index < 3 || _allow); }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
    sealed class ItemModel : INotifyPropertyChanged
    {
        private object? _current;
        public object? Current { get => _current; set { if (ReferenceEquals(value, _current)) return; _current = value; PropertyChanged?.Invoke(this, new(nameof(Current))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
    sealed class ObservedItem : INotifyPropertyChanged
    {
        public string Title => "Observed model";
        public int Handlers { get; private set; }
        private PropertyChangedEventHandler? _changed;
        public event PropertyChangedEventHandler? PropertyChanged { add { _changed += value; Handlers++; } remove { _changed -= value; Handlers--; } }
    }
    sealed class ExternalPresenter : DrawingPanel, IDrawingStepsPresenter
    {
        public IDrawingStepsPresentationContext? Context { get; private set; }
        public Orientation EffectiveOrientation => Context?.Owner.Orientation ?? Orientation.Horizontal;
        public IDisposable Attach(IDrawingStepsPresentationContext context) { Context = context; return new Lease(this); }
        public void Synchronize() { }
        public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => null;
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
        public RenderSurfaceInfo Info { get; set; } = new(new Size(1100, 1200), 1100, 1200, 1, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new Session(drawing);
        private sealed class Session(IDrawingContext context) : IDrawingSession { public IDrawingContext Context => context; public void Dispose() { } }
    }
}
