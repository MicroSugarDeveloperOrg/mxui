using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.NativeWindows;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Reads the composed screen while independent playback starts and stops: the element may never be missing.</summary>
[TestClass, DoNotParallelize]
public sealed class WindowsCompositionHandoverTests
{
    [TestMethod, TestCategory("Foreground")]
    [DataRow(false)] [DataRow(true)]
    public void AnElementNeverDisappearsWhenPlaybackStartsStopsOrIsWithdrawn(bool direct2D)
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM unavailable.");
        var work = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        using var form = new QuietForm { FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual, Location = work.Location };
        // Resolve the window DPI on the target monitor before sizing the client in pixels.
        _ = form.Handle;
        var scale = form.DeviceDpi / 96d;
        int Pixels(double dip) => (int)Math.Ceiling(dip * scale);
        form.ClientSize = new System.Drawing.Size(Pixels(320), Pixels(160));
        form.Location = new System.Drawing.Point(work.Right - form.Width - Pixels(20), work.Bottom - form.Height - Pixels(20));
        var bounds = new Rect(40, 40, 60, 40);
        const int travel = 120;
        using var host = direct2D ? WinFormsDirect2D.CreateHost() : new WinFormsRenderSurfaceHost();
        var control = (Control)host.PlatformView.View!; control.Dock = DockStyle.Fill; form.Controls.Add(control);
        using var scene = new DrawingScene(null);
        using var stage = new DrawingBorder { Background = MicroSugar.Mxui.Media.Brushes.White };
        using var target = new DrawingBorder { Background = MicroSugar.Mxui.Media.Brushes.Red, IsHitTestVisible = false };
        // Text ties the layer to the drawing backend of the scene.
        using var text = new DrawingTextBlock { Text = "Text", Foreground = MicroSugar.Mxui.Media.Brushes.Black }; target.Child = text;
        scene.Children.Add(stage); scene.Children.Add(target);
        using var controller = new RenderSurfaceController(host) { Renderer = direct2D ? scene.CreateRenderer().UseGpu2DRender() : scene.CreateRenderer() };
        void Arrange() { stage.Arrange(new Rect(0, 0, 2000, 2000)); target.Arrange(bounds); }
        void Invalidated(object? sender, EventArgs args) => controller.InvalidateVisual();
        scene.Invalidated += Invalidated;
        form.Show(); Arrange(); controller.InvalidateVisual(); Pump(300);
        DrawingComposition.SetRasterization(target, DrawingAnimationRasterization.CachedPixels);
        var move = DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
            new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity), new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Translation(travel, 0)) },
                TimeSpan.FromMilliseconds(600)));

        try
        {
        // The swept bounds stay inside the client even during the resize rounds.
        var sweep = System.Drawing.Rectangle.FromLTRB((int)Math.Floor(bounds.X * scale), (int)Math.Floor(bounds.Y * scale),
            Pixels(bounds.X + bounds.Width + travel), Pixels(bounds.Y + bounds.Height));
        Assert.IsTrue(control.ClientRectangle.Contains(sweep));
        using var screen = new Screen(control, sweep, (int)Math.Ceiling(bounds.Width * bounds.Height * scale * scale / 2));
        BringToFront(form);
        for (var wait = 0; wait < 20 && screen.Red() is not > 0; wait++) Pump(100);
        if (screen.Red() is not > 0) Assert.Inconclusive($"The test window is not visible on this desktop ({screen.Red()?.ToString() ?? "covered"}).");
        for (var round = 0; round < 8; round++)
        {
            screen.Log("start"); var session = scene.Decorations.StartSubtree(target, new[] { move }, DrawingAnimationMode.Auto);
            // Each hand-over step waits for the display, which may be slow on a virtual machine.
            for (var wait = 0; wait < 30 && session.State == DrawingDecorationState.AwaitingPresentation; wait++) Pump(50);
            Pump(250);
            Assert.AreEqual(DrawingDecorationState.Native, session.State, session.Reason);
            Assert.AreEqual(IndependentCompositionRoute.Independent, session.Route);
            // Odd rounds let shared playback take over, as scrolling and hover changes do.
            if (round % 2 == 1) { screen.Log("withdraw"); session.Invalidate(); Assert.AreEqual(DrawingDecorationState.Shared, session.State); Pump(120); }
            // A resize ends independent playback, and the resized shared surface takes longer to appear.
            if (round % 4 == 2) { screen.Log("resize"); for (var step = 0; step < 4; step++) { form.Height -= 4; Pump(30); } Assert.AreEqual(DrawingDecorationState.Shared, session.State); Pump(150); }
            screen.Log("stop"); session.Dispose(); Pump(200);
        }
        var (frames, missing) = screen.Stop();
        Console.WriteLine($"DPI={form.DeviceDpi}, capture={sweep}, frames={frames}, missing={missing}");
        Assert.IsTrue(frames >= 20, $"Only {frames} composed frames were read.");
        Assert.AreEqual(0, missing, $"The element was missing from {missing} of {frames} composed frames: {screen.History}");
        }
        finally { scene.Invalidated -= Invalidated; }
    }

    /// <summary>A child covers its parent, and a later slot such as a scroll bar covers both.</summary>
    [TestMethod, TestCategory("Foreground")]
    public void LaterLayersOfATreeAreInFront()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM unavailable.");
        var work = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        using var form = new QuietForm { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
            Location = new System.Drawing.Point(work.Right - 340, work.Bottom - 180), ClientSize = new System.Drawing.Size(320, 160) };
        using var host = new WinFormsRenderSurfaceHost(); var control = (Control)host.PlatformView.View!; control.Dock = DockStyle.Fill; form.Controls.Add(control);
        form.Show(); Pump(200);
        var feature = host.GetFeature<IRenderSurfaceIndependentCompositionFeature>()!; var scale = host.Info.ScaleX;
        Assert.IsTrue(((INativeCompositionLayerRegistryProvider)feature).NativeLayers.TryReserveTree(out var reservation, out var reason), reason);
        using var lease = reservation!;
        IIndependentCompositionLayer Layer(Rect bounds, MicroSugar.Mxui.Media.Color color)
            => lease.Publish(() => feature.CreateLayer(bounds, context => context.FillRectangle(new Rect(0, 0, bounds.Width, bounds.Height), color)));
        var list = Layer(new Rect(20, 20, 100, 60), MicroSugar.Mxui.Media.Color.FromArgb(255, 255, 0, 0));
        var row = Layer(new Rect(0, 0, 60, 60), MicroSugar.Mxui.Media.Color.FromArgb(255, 0, 0, 255));
        var bar = Layer(new Rect(60, 20, 40, 60), MicroSugar.Mxui.Media.Color.FromArgb(255, 0, 255, 0));
        host.GetFeature<IRenderSurfaceIndependentCompositionTreeFeature>()!.SetTree(new(new[] { new IndependentCompositionTreeNode(list), new IndependentCompositionTreeNode(row, list), new IndependentCompositionTreeNode(bar) }));
        if (!BringToFront(form)) Assert.Inconclusive("The test window is covered.");
        string Read(double x)
        {
            var at = control.PointToScreen(new System.Drawing.Point((int)(x * scale), (int)(50 * scale)));
            using var shot = new System.Drawing.Bitmap(1, 1); using (var graphics = System.Drawing.Graphics.FromImage(shot)) graphics.CopyFromScreen(at, System.Drawing.Point.Empty, shot.Size);
            return $"{shot.GetPixel(0, 0).ToArgb() & 0xFFFFFF:X6}";
        }
        // A new composition device needs several display frames before its first pixels appear.
        for (var wait = 0; wait < 40 && Read(110) != "FF0000"; wait++) Pump(50);
        Assert.AreEqual("0000FF 00FF00 00FF00 FF0000", string.Join(" ", Read(40), Read(70), Read(90), Read(110)), "row, bar over row, bar over list, list");
    }

    /// <summary>A process in the background only gets in front when it asks after its window is up, sometimes more than once.</summary>
    internal static bool BringToFront(Form form)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            if (Covers(form)) return true;
            using (var first = new QuietForm { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = new(form.Left, form.Top, 1, 1) })
            { first.Show(); SetWindowPos(first.Handle, -1, 0, 0, 0, 0, 0x13); SetWindowPos(form.Handle, -1, 0, 0, 0, 0, 0x13); }
            Pump(100);
        }
        return Covers(form);
    }
    private static bool Covers(Form form)
    {
        var area = form.RectangleToScreen(form.ClientRectangle);
        return new[] { new System.Drawing.Point(area.Left + 2, area.Top + 2), new System.Drawing.Point(area.Right - 3, area.Bottom - 3),
            new System.Drawing.Point(area.Left + area.Width / 2, area.Top + area.Height / 2) }.All(point => GetAncestor(WindowFromPoint(point), 2) == form.Handle);
    }
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    /// <summary>Never takes the focus from whoever uses the desktop.</summary>
    private sealed class QuietForm : Form { protected override bool ShowWithoutActivation => true; }
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    private static void Pump(int milliseconds)
    {
        var until = Environment.TickCount64 + milliseconds;
        do { Application.DoEvents(); Thread.Sleep(2); } while (Environment.TickCount64 < until);
    }

    /// <summary>One capture per composed desktop frame of the test control's own pixels, from a separate thread.</summary>
    private sealed class Screen : IDisposable
    {
        private readonly System.Drawing.Rectangle _area;
        private readonly nint _window;
        private readonly Thread _reader;
        private volatile bool _stop;
        private int _frames, _missing;
        private int[] _colors = [];
        /// <summary>The most frequent colours of the last capture.</summary>
        private string Colors() => string.Join(" ", _colors.GroupBy(pixel => pixel & 0xFFFFFF).OrderByDescending(group => group.Count()).Take(3).Select(group => $"{group.Key:X6}x{group.Count()}"));
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _log = new();
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        internal void Log(string what) => _log.Enqueue($"{_clock.ElapsedMilliseconds} {what}");
        /// <summary>What happened shortly before the first missing frame.</summary>
        internal string History => string.Join("; ", _log.TakeWhile(entry => !entry.Contains("missing")).TakeLast(3).Concat(_log.Where(entry => entry.Contains("missing")).Take(4)));
        internal Screen(Control control, System.Drawing.Rectangle sweep, int minimumRedPixels)
        {
            _area = control.RectangleToScreen(sweep); _window = control.FindForm()!.Handle;
            _reader = new Thread(() => { while (!_stop && Red() is not > 0) Thread.Sleep(10); while (!_stop) { DwmFlush(); if (Red() is not { } red) continue; _frames++; if (red < minimumRedPixels) { _missing++; Log($"missing({red}, {Colors()})"); } } }) { IsBackground = true };
            _reader.Start();
        }
        /// <summary>Red pixels in the control, or null while another window covers it.</summary>
        internal int? Red()
        {
            foreach (var point in new[] { new System.Drawing.Point(_area.Left + 2, _area.Top + 2), new System.Drawing.Point(_area.Right - 3, _area.Bottom - 3),
                new System.Drawing.Point(_area.Left + _area.Width / 2, _area.Top + _area.Height / 2) })
                if (GetAncestor(WindowFromPoint(point), 2) != _window) return null;
            using var shot = new System.Drawing.Bitmap(_area.Width, _area.Height);
            using (var graphics = System.Drawing.Graphics.FromImage(shot)) graphics.CopyFromScreen(_area.Location, System.Drawing.Point.Empty, _area.Size);
            var data = shot.LockBits(new(System.Drawing.Point.Empty, shot.Size), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            var pixels = new int[data.Width * data.Height]; Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); shot.UnlockBits(data);
            _colors = pixels;
            return pixels.Count(pixel => (pixel >> 16 & 255) > 200 && (pixel >> 8 & 255) < 90 && (pixel & 255) < 90);
        }
        internal (int Frames, int Missing) Stop() { _stop = true; _reader.Join(); return (_frames, _missing); }
        public void Dispose() { if (!_stop) Stop(); }
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    }
}
