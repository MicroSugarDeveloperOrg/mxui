using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>A mounted scene with the Ant Design theme, a software raster and a frame clock that only the test advances.</summary>
internal sealed class ThemedSceneHarness : IDisposable
{
    private readonly IDisposable _theme;
    private readonly IRenderSurfaceRenderer _renderer;
    private readonly Surface _surface;
    private long _frame;

    internal MxuiApplication App { get; } = new Application();
    internal DrawingScene Scene { get; }

    internal ThemedSceneHarness(IDrawingContext drawing, double width = 1100, double height = 1000, double scale = 1)
    {
        Scene = new DrawingScene(App) { RequestedThemeVariant = ThemeVariant.Light };
        _theme = AntDesignStyles.Attach(Scene);
        _surface = new(drawing, new Size(width, height), scale);
        _renderer = Scene.CreateRenderer();
        _renderer.Attach(_surface);
        _renderer.Resize(_surface.Info);
        Scene.OnLoaded();
        Scene.OnGotFocus(EventArgs.Empty);
    }

    internal void Resize(double width, double height)
    {
        _surface.SetSize(new Size(width, height));
        _renderer.Resize(_surface.Info);
    }

    /// <summary>Lays out every root in the viewport, then renders one frame after <paramref name="milliseconds"/>.</summary>
    internal void Paint(double milliseconds = 0)
    {
        var size = _surface.Info.LogicalSize;
        foreach (var root in Scene.Children.ToArray())
        {
            root.Measure(size.Width, size.Height);
            root.Arrange(new Rect(size));
        }
        Render(milliseconds);
    }

    /// <summary>Renders one frame and leaves layout to the scene.</summary>
    internal void Render(double milliseconds = 0) =>
        _renderer.Render(new(++_frame, TimeSpan.Zero, TimeSpan.FromMilliseconds(milliseconds)));

    internal static Point Center(DrawingElement element)
    {
        var point = new Point(element.LayoutRect.Width / 2, element.LayoutRect.Height / 2);
        for (IDrawingElement? node = element; node is DrawingElement current; node = node.VisualParent)
            point = new(point.X + current.LayoutRect.X, point.Y + current.LayoutRect.Y);
        return point;
    }

    internal void Move(Point point) => Scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = point.X, Y = point.Y });

    internal void Click(DrawingElement target)
    {
        var point = Center(target);
        Move(point);
        Scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = point.X, Y = point.Y, Button = MouseButton.Left });
        Scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = point.X, Y = point.Y, Button = MouseButton.Left });
    }

    public void Dispose()
    {
        _renderer.Detach();
        _theme.Dispose();
        Scene.Dispose();
    }

    private sealed class Application : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    private sealed class Surface(IDrawingContext drawing, Size size, double scale) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; private set; } = Describe(size, scale);
        internal void SetSize(Size value) => Info = Describe(value, scale);
        private static RenderSurfaceInfo Describe(Size value, double scale) => new(value, (int)(value.Width * scale), (int)(value.Height * scale), scale, scale, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new Session(drawing);
        private sealed class Session(IDrawingContext context) : IDrawingSession
        {
            public IDrawingContext Context => context;
            public void Dispose() { }
        }
    }
}
