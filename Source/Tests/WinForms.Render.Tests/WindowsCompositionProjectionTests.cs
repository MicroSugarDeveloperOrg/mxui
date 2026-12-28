using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.NativeWindows;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>3D phase 4 on DirectComposition: a projected layer read back from the DWM-composed screen matches the shared
/// projection (IndependentCompositionProjection, the same homography as Rotate3DTransform) in edge positions and direction.</summary>
[TestClass, DoNotParallelize]
public sealed class WindowsCompositionProjectionTests
{
    private const int Width = 80, Height = 60;

    [TestMethod, TestCategory("Foreground")]
    [DataRow(true, 40d)] [DataRow(true, -40d)] [DataRow(false, 40d)] [DataRow(false, -35d)]
    public void StaticProjectionMatchesTheSharedHomography(bool axisY, double angle)
    {
        using var fixture = new Fixture();
        var layer = fixture.CreatePattern();
        layer.SetValue(CompositionVisual.CenterPointXProperty, Width / 2d); layer.SetValue(CompositionVisual.CenterPointYProperty, Height / 2d);
        layer.SetValue(CompositionVisual.PerspectiveDepthProperty, 200);
        layer.SetValue(axisY ? CompositionVisual.RotationAngleYProperty : CompositionVisual.RotationAngleXProperty, angle);
        var shot = fixture.Capture();
        var homography = IndependentCompositionProjection.Compute(axisY ? 0 : angle, axisY ? angle : 0, 200, new Point(Width / 2d, Height / 2d));
        fixture.AssertMatches(shot, homography, axisY ? "AngleY " + angle : "AngleX " + angle);
        // Input follows the presented homography: the layer reports exactly the projection it composes.
        Assert.IsTrue(((IIndependentCompositionPresentedProjectionCapabilities)layer).SupportsPresentedProjections);
        Assert.IsTrue(SpinWait.SpinUntil(() => ((IIndependentCompositionPresentationLayer)layer).TryGetPresentation(out var p) && p.Projection is not null, 2000), "A presented projection sample.");
        ((IIndependentCompositionPresentationLayer)layer).TryGetPresentation(out var presented);
        foreach (var corner in new[] { new Point(0, 0), new Point(Width, 0), new Point(0, Height), new Point(Width, Height) })
        {
            Assert.IsTrue(presented.Projection!.Value.TryTransformPoint(corner, out var shown)); Assert.IsTrue(homography.TryTransformPoint(corner, out var expected));
            Assert.AreEqual(fixture.Bounds.X + expected.X, shown.X, 1e-3); Assert.AreEqual(fixture.Bounds.Y + expected.Y, shown.Y, 1e-3);
        }
    }

    [TestMethod, TestCategory("Foreground")]
    public void NativeAngleCurveHoldsTheFinalProjectionAndCancelRestoresTheFlatLayer()
    {
        using var fixture = new Fixture();
        var layer = fixture.CreatePattern();
        var center = new Point(Width / 2d, Height / 2d);
        var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(new(new IndependentDoubleAnimation[]
        {
            new(CompositionVisual.RotationAngleYProperty, 0, 45, TimeSpan.FromMilliseconds(150), holdFinalValue: true),
            new(CompositionVisual.RotationAngleXProperty, 0, 0, TimeSpan.FromMilliseconds(150), holdFinalValue: true),
            new(CompositionVisual.PerspectiveDepthProperty, 200, 200, TimeSpan.FromMilliseconds(150), holdFinalValue: true),
            new(CompositionVisual.CenterPointXProperty, center.X, center.X, TimeSpan.FromMilliseconds(150), holdFinalValue: true),
            new(CompositionVisual.CenterPointYProperty, center.Y, center.Y, TimeSpan.FromMilliseconds(150), holdFinalValue: true),
        }, new IndependentCompositionBaseline[]
        {
            new(CompositionVisual.RotationAngleYProperty, 0), new(CompositionVisual.RotationAngleXProperty, 0),
            new(CompositionVisual.PerspectiveDepthProperty, 200), new(CompositionVisual.CenterPointXProperty, center.X), new(CompositionVisual.CenterPointYProperty, center.Y),
        }));
        Assert.IsTrue(SpinWait.SpinUntil(() => { fixture.Pump(); fixture.Drain(); return group.IsCompleted; }, 5000), "The native curve completes.");
        fixture.AssertMatches(fixture.Capture(), IndependentCompositionProjection.Compute(0, 45, 200, center), "held 45°");
        group.Dispose();
        fixture.AssertMatches(fixture.Capture(), IndependentCompositionProjection.Compute(0, 0, 200, center), "restored flat");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly Form _window;
        private readonly Host _host;
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _callbacks = new();
        internal readonly WindowsIndependentCompositionFeature Feature;
        internal readonly double Scale;
        internal readonly Rect Bounds = new(40, 40, Width, Height);
        internal Fixture()
        {
            if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM unavailable.");
            _window = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, TopMost = true, BackColor = System.Drawing.Color.Black,
                StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(60, 60) };
            Scale = _window.DeviceDpi / 96d;
            _window.ClientSize = new System.Drawing.Size((int)Math.Round(160 * Scale), (int)Math.Round(140 * Scale));
            _window.Show(); Pump();
            // Windows does not always keep a background process in front. Measuring another program's window proves nothing.
            if (!WindowsCompositionHandoverTests.BringToFront(_window)) { _window.Dispose(); Assert.Inconclusive("The test window is covered on this desktop."); }
            _host = new Host(new RenderSurfaceInfo(new Size(160, 140), _window.ClientSize.Width, _window.ClientSize.Height, Scale, Scale, 1));
            Feature = new(_host, _window.Handle, Paint, _callbacks.Enqueue);
        }
        // Top half red, bottom half blue (premultiplied BGRA), so orientation and the projected edges are visible.
        private static byte[] Paint(RenderSurfaceInfo info, Action<IDrawingContext> _)
        {
            var pixels = new byte[checked(info.PixelWidth * info.PixelHeight * 4)];
            for (var y = 0; y < info.PixelHeight; y++)
                for (var x = 0; x < info.PixelWidth; x++)
                {
                    var i = (y * info.PixelWidth + x) * 4; var top = y < info.PixelHeight / 2;
                    pixels[i] = (byte)(top ? 0 : 255); pixels[i + 2] = (byte)(top ? 255 : 0); pixels[i + 3] = 255;
                }
            return pixels;
        }
        internal IIndependentCompositionLayer CreatePattern() => Feature.CreateLayer(Bounds, _ => { });
        internal void Pump() { for (var i = 0; i < 5; i++) { Application.DoEvents(); Thread.Sleep(10); } }
        internal void Drain() { while (_callbacks.TryDequeue(out var callback)) callback(); }
        internal System.Drawing.Bitmap Capture()
        {
            for (var i = 0; i < 4; i++) { DwmFlush(); Pump(); }
            // CopyFromScreen consumes device pixels, while a DPI-unaware test host
            // receives virtualized client dimensions and screen coordinates.
            const int extendedFrameBounds = 9; // DWMWA_EXTENDED_FRAME_BOUNDS
            Marshal.ThrowExceptionForHR(DwmGetWindowAttribute(
                _window.Handle, extendedFrameBounds, out var physical, Marshal.SizeOf<NativeBounds>()));
            var shot = new System.Drawing.Bitmap(physical.Right - physical.Left, physical.Bottom - physical.Top);
            using (var graphics = System.Drawing.Graphics.FromImage(shot))
                graphics.CopyFromScreen(physical.Left, physical.Top, 0, 0, shot.Size);

            // Express the readback in the same coordinate space as the fixture's homography.
            if (shot.Size == _window.ClientSize) return shot;
            using (shot)
            {
                var normalized = new System.Drawing.Bitmap(_window.ClientSize.Width, _window.ClientSize.Height);
                using var graphics = System.Drawing.Graphics.FromImage(normalized);
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                graphics.DrawImage(shot, new System.Drawing.Rectangle(System.Drawing.Point.Empty, normalized.Size));
                return normalized;
            }
        }
        /// <summary>Compares the projected left/right (or top/bottom) edge positions and lengths of the colored quad with the
        /// homography in device pixels, within 2 px plus edge antialiasing.</summary>
        internal void AssertMatches(System.Drawing.Bitmap shot, DrawingProjectiveTransform layer, string label)
        {
            using var _ = shot;
            Point Map(double x, double y)
            {
                Assert.IsTrue(layer.TryTransformPoint(new Point(x, y), out var p));
                return new((Bounds.X + p.X) * Scale, (Bounds.Y + p.Y) * Scale);
            }
            var corners = new[] { Map(0, 0), Map(Width, 0), Map(0, Height), Map(Width, Height) };
            bool Ink(int x, int y) { var c = shot.GetPixel(x, y); return c.R > 128 || c.B > 128; }
            int left = int.MaxValue, right = -1, top = int.MaxValue, bottom = -1;
            for (var y = 0; y < shot.Height; y++)
                for (var x = 0; x < shot.Width; x++)
                    if (Ink(x, y)) { left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
            Assert.IsTrue(right >= 0, label + ": nothing composed.");
            var tolerance = 2.5;
            void Near(double expected, double actual, string what) =>
                Assert.IsTrue(Math.Abs(expected - actual) <= tolerance, $"{label}: {what} expected {expected:0.0}, measured {actual:0.0}.");
            Near(corners.Min(p => p.X), left, "left"); Near(corners.Max(p => p.X), right + 1, "right");
            Near(corners.Min(p => p.Y), top, "top"); Near(corners.Max(p => p.Y), bottom + 1, "bottom");
            // Edge lengths decide the direction (which side approaches the viewer).
            int Run(int x, bool vertical)
            {
                var count = 0;
                for (var i = 0; i < (vertical ? shot.Height : shot.Width); i++) if (vertical ? Ink(x, i) : Ink(i, x)) count++;
                return count;
            }
            // Only edges that stay axis-aligned can be measured along a pixel column / row: a Y rotation keeps the left and
            // right edges vertical, an X rotation keeps the top and bottom edges horizontal.
            if (Math.Abs(corners[0].X - corners[2].X) < .5)
            {
                Near(corners[2].Y - corners[0].Y, Run((int)Math.Ceiling(corners[0].X + 2), true), "left edge height");
                Near(corners[3].Y - corners[1].Y, Run((int)Math.Floor(corners[1].X - 3), true), "right edge height");
            }
            if (Math.Abs(corners[0].Y - corners[1].Y) < .5)
            {
                Near(corners[1].X - corners[0].X, Run((int)Math.Ceiling(corners[0].Y + 2), false), "top edge width");
                Near(corners[3].X - corners[2].X, Run((int)Math.Floor(corners[2].Y - 3), false), "bottom edge width");
            }
            // Orientation: red stays above blue.
            var middle = (int)((corners[0].X + corners[3].X) / 2);
            var firstRed = Enumerable.Range(0, shot.Height).First(y => Ink(middle, y));
            Assert.IsTrue(shot.GetPixel(middle, firstRed + 2).R > 128, label + ": red is on top.");
        }
        public void Dispose() { Feature.Dispose(); _host.Dispose(); _window.Dispose(); }
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeBounds { public int Left, Top, Right, Bottom; }

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out NativeBounds value, int size);

        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    }
    private sealed class Host(RenderSurfaceInfo info) : IRenderSurfaceHost, IRenderSurface
    {
        public IRenderSurface Surface => this; public IPlatformView PlatformView => null!;
        public bool IsVisible { get; private set; } = true; public bool IsAvailable => IsVisible;
        public RenderSurfaceInfo Info => info;
        public event EventHandler? StateChanged; public event EventHandler? Frame { add { } remove { } }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => null;
        public void SetFrame(Rect rect) { } public void RequestFrame() { } public void CancelFrame() { }
        public void Dispose() { if (!IsVisible) return; IsVisible = false; StateChanged?.Invoke(this, EventArgs.Empty); }
    }
}
