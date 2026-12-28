using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class Projection3DSceneContractTests
{
    private sealed class Surface(IDrawingContext drawing) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(200, 200), 200, 200, 1, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new Session(drawing);
        private sealed class Session(IDrawingContext context) : IDrawingSession { public IDrawingContext Context => context; public void Dispose() { } }
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new();
        internal readonly DrawingRectangle Card = new() { Fill = new SolidColorBrush(Colors.Red), Width = 100, Height = 100 };
        private readonly IRenderSurfaceRenderer _renderer;
        internal Fixture(Transform transform, IDrawingContext drawing)
        {
            Card.RenderTransformSource = transform;
            _renderer = Scene.CreateRenderer(); var surface = new Surface(drawing);
            Scene.Children.Add(Card); Scene.Arrange(new Rect(0, 0, 200, 200)); Card.Arrange(new Rect(50, 50, 100, 100));
            _renderer.Attach(surface); _renderer.Resize(surface.Info); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
            Render();
        }
        internal void Render() { _renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); _renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); }
        internal DrawingProjectiveTransform Projection => DrawingPresentation.GetProjection(Card)!.Value;
        /// <summary>Scene point → card-local point through the projection (null when off the plane).</summary>
        internal Point? Local(double x, double y) => Projection.TryUnproject(new Point(x - 50, y - 50), out var local) ? local : null;
        public void Dispose() { _renderer.Detach(); Scene.Dispose(); }
    }

    private static bool Red(byte[] pixels, int x, int y) { var i = (y * 200 + x) * 4; return pixels[i] > 200 && pixels[i + 1] < 60 && pixels[i + 3] > 200; }
    private static bool Empty(byte[] pixels, int x, int y) => pixels[(y * 200 + x) * 4 + 3] < 30;
}
