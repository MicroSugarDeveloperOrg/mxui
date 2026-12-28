using System.Diagnostics;
using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms.Rendering;
using Size = MicroSugar.Mxui.Size;
using Point = MicroSugar.Mxui.Point;
using Brush = MicroSugar.Mxui.Media.Brush;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;


public partial class AntDesignInputTests
{
    internal sealed class InputRasterFixture : IDisposable, IRenderSurface, IDrawingSurfaceFeature
    {
        public DrawingScene Scene { get; } = new(null) { IsReducedMotionPreferred = true, RequestedThemeVariant = ThemeVariant.Dark };
        public Bitmap Bitmap { get; }
        private readonly Graphics _graphics;
        private readonly IDisposable _styles;
        private readonly IRenderSurfaceRenderer _renderer;
        private readonly object _layoutOwner = new();
        private readonly GdiPathCache _paths = new();
        private readonly DrawingRasterEffectCache _effects = new();
        public DrawingRasterEffectStatistics EffectStatistics => _effects.Statistics;
        private long _frame;
        public RenderSurfaceInfo Info { get; }
        public bool IsAvailable => true;
        private readonly bool _clearSnapshotFrame;

        public InputRasterFixture(bool skia = false, double dpi = 1.25, bool clearSnapshotFrame = false)
        {
            Info = new(new Size(1100, 1400), (int)Math.Round(1100 * dpi), (int)Math.Round(1400 * dpi), dpi, 1);
            _clearSnapshotFrame = clearSnapshotFrame;
            Bitmap = new(Info.PixelWidth, Info.PixelHeight);
            _graphics = Graphics.FromImage(Bitmap); _styles = AntDesignStyles.Attach(Scene);
            Scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");
            _renderer = skia ? Scene.CreateRenderer().UseSecondEngine() : Scene.CreateRenderer();
            _renderer.Attach(this); _renderer.Resize(Info); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
        }
        public void Paint(TimeSpan? delta = null)
        {
            // Content uses the same automatic scene layout as an application.
            // Explicit Children fixtures still exercise low-level positioned drawing.
            if (Scene.Content is null)
                foreach (var root in Scene.Children.ToArray()) { root.Measure(1100, 1400); root.Arrange(new Rect(0, 0, 1100, 1400)); }
            // Match the opaque WinForms host, which fills the paint target before every frame.
            if (_clearSnapshotFrame) _graphics.Clear(System.Drawing.SystemColors.Control);
            _renderer.Render(new(++_frame, TimeSpan.Zero, delta ?? TimeSpan.FromMilliseconds(16)));
        }
        public void ReleaseManualRenderer() => _renderer.Detach();
        public void Click(IDrawingElement element)
        { Pointer(element, PointerPhase.Moved); Pointer(element, PointerPhase.Pressed); Pointer(element, PointerPhase.Released); }
        public void Pointer(IDrawingElement element, PointerPhase phase, double? delta = null)
        {
            double x = element.LayoutRect.Width / 2, y = element.LayoutRect.Height / 2;
            for (var node = element; node is not null; node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
            var args = new PointerEventArgs(phase, PointerDeviceType.Mouse) { X = x, Y = y, Button = MouseButton.Left, DeltaY = delta };
            if (phase == PointerPhase.Moved) Scene.OnPointerMoved(args);
            else if (phase == PointerPhase.Pressed) Scene.OnPointerPressed(args);
            else if (phase == PointerPhase.Released) Scene.OnPointerReleased(args);
            else if (phase == PointerPhase.WheelChanged) Scene.OnPointerWheelChanged(args);
        }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new WinFormsDrawingSession(_graphics, Info, _layoutOwner, () => { }, _effects, pathCache: _paths);
        public void Dispose() { _renderer.Detach(); _styles.Dispose(); Scene.Dispose(); _paths.Dispose(); _graphics.Dispose(); Bitmap.Dispose(); }
    }
}
