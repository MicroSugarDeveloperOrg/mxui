using System.Drawing;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
using MicroSugar.Mxui.Rendering;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class NativeApplicationAppearanceTests
{
    [TestMethod]
    public void LiveThemeChangesKeepNativeButtonPaintingAndMouseModesConsistent()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = MxuiApplication.SharedApplication;
            var oldMode = Application.ColorMode;
            var lifecycle = new ApplicationLifeCycle();
            try
            {
                var app = ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp())
                    .Use(() => lifecycle).UseDispatcher<MxuiDispatcher>()
                    .UseViewHandler(() => new ViewHandlerProvider()).Build();
                app.RequestedThemeVariant = ThemeVariant.Dark;
                ((IApplicationLifeCycle)lifecycle).OnStarting().GetAwaiter().GetResult();
                if (!Application.IsDarkModeEnabled) Assert.Inconclusive("Native dark mode requires Windows 11 without high contrast.");
                using var window = new MicroSugar.Mxui.Window { Width = 420, Height = 300 };
                var form = (Form)window.Handler!.PlatformView!.View!;
                using var standard = new ButtonPaintProbe { Text = "Standard", FlatStyle = FlatStyle.Standard };
                using var flat = new ButtonPaintProbe { Text = "Flat", FlatStyle = FlatStyle.Flat };
                using var system = new ButtonPaintProbe { Text = "System", FlatStyle = FlatStyle.System };
                using var view = new MicroSugar.Mxui.Button { Content = "Framework", Width = 160, Height = 30 };
                var platform = view.Handler!.PlatformView!;
                var native = (System.Windows.Forms.Button)platform.View!;
                flat.Location = new System.Drawing.Point(0, 40);
                system.Location = new System.Drawing.Point(0, 80);
                native.Location = new System.Drawing.Point(0, 120);
                form.Controls.Add(standard); form.Controls.Add(flat); form.Controls.Add(system);
                form.Controls.Add(native);
                form.Show(); Application.DoEvents();
                var flatHandle = flat.Handle; var systemHandle = system.Handle;
                Assert.IsFalse(standard.PaintsItself);
                var clicks = 0;
                var frameworkClicks = 0;
                standard.Click += (_, _) => clicks++;
                view.Click += (_, _) => frameworkClicks++;
                for (var cycle = 0; cycle < 3; cycle++)
                {
                    app.RequestedThemeVariant = ThemeVariant.Light; Application.DoEvents();
                    Assert.IsTrue(standard.PaintsItself, "Classic mode must restore the managed button paint path.");
                    Assert.IsTrue(standard.HandlesMouse, "Classic mode must restore the managed mouse/click path together with painting.");
                    Assert.AreEqual(FlatStyle.Standard, standard.FlatStyle);
                    standard.PerformClick();
                    Assert.AreEqual(native.Handle, platform.Handle, "The framework must expose the recreated button's current HWND.");
                    native.PerformClick();
                    app.RequestedThemeVariant = ThemeVariant.Dark; Application.DoEvents();
                    Assert.IsFalse(standard.PaintsItself);
                    Assert.IsFalse(standard.HandlesMouse);
                    standard.PerformClick();
                    Assert.AreEqual(native.Handle, platform.Handle);
                    native.PerformClick();
                    Assert.IsTrue(flat.PaintsItself && flat.HandlesMouse);
                    Assert.IsFalse(system.PaintsItself || system.HandlesMouse);
                    Assert.AreEqual(flatHandle, flat.Handle, "Unchanged paint modes must retain their HWND.");
                    Assert.AreEqual(systemHandle, system.Handle);
                    Assert.AreEqual(FlatStyle.Flat, flat.FlatStyle);
                    Assert.AreEqual(FlatStyle.System, system.FlatStyle);
                }
                Assert.AreEqual(6, clicks, "Theme updates must preserve native Click subscriptions.");
                Assert.AreEqual(6, frameworkClicks, "Theme updates must preserve platform-to-framework Click delivery.");
                form.Hide();
            }
            catch (Exception error) { failure = error; }
            finally
            {
                ((IApplicationLifeCycle)lifecycle).OnStopped().GetAwaiter().GetResult();
                Application.SetColorMode(oldMode);
                typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
            }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class ButtonPaintProbe : System.Windows.Forms.Button
    {
        internal bool PaintsItself => GetStyle(ControlStyles.UserPaint);
        internal bool HandlesMouse => GetStyle(ControlStyles.UserMouse);
    }

    [TestMethod]
    public void SoftwarePaintStopsAtTheAncestorViewportAndRepaintsWhenRevealed()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var form = new Form { ClientSize = new System.Drawing.Size(300, 220) };
                using var parent = new System.Windows.Forms.Panel { Bounds = new Rectangle(10, 10, 200, 80) };
                form.Controls.Add(parent);
                using var host = new WinFormsRenderSurfaceHost();
                var surface = (Control)host.PlatformView.View!;
                surface.Bounds = new Rectangle(0, 0, 200, 100);
                parent.Controls.Add(surface);
                var renderer = new PaintRenderer();
                using var controller = new RenderSurfaceController(host) { Renderer = renderer };
                Rect? visible = null;
                host.Exposed += (_, args) => visible = args.VisibleBounds;
                form.Show(); Application.DoEvents();
                controller.InvalidateVisual(); surface.Invalidate(); surface.Update();
                Assert.IsNotNull(visible);
                Assert.AreEqual(80 / host.Info.ScaleY, visible.Value.Height, 1e-6);
                var frames = renderer.Frames;
                var wait = System.Diagnostics.Stopwatch.StartNew();
                while (wait.ElapsedMilliseconds < 150) { Application.DoEvents(); Thread.Sleep(5); }
                Assert.AreEqual(frames, renderer.Frames, "Clipped pixels must not keep the software frame timer running.");
                parent.Height = 100;
                surface.Invalidate(); surface.Update(); // Native reveal, without controller.InvalidateVisual.
                Assert.IsTrue(renderer.Frames > frames);
                Assert.AreEqual(100 / host.Info.ScaleY, visible.Value.Height, 1e-6);
                Assert.IsNull(controller.LastError);
                form.Hide();
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [TestMethod]
    public void LiveThemeChangesRepaintBothScrollbarsAndTheirCorner()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = MxuiApplication.SharedApplication;
            var oldMode = Application.ColorMode;
            var lifecycle = new ApplicationLifeCycle();
            try
            {
                var app = ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp())
                    .Use(() => lifecycle).UseDispatcher<MxuiDispatcher>()
                    .UseViewHandler(() => new ViewHandlerProvider()).Build();
                app.RequestedThemeVariant = ThemeVariant.Light;
                ((IApplicationLifeCycle)lifecycle).OnStarting().GetAwaiter().GetResult();
                using var window = new MicroSugar.Mxui.Window { Width = 420, Height = 300 };
                var form = (Form)window.Handler!.PlatformView!.View!;
                using var panel = new ScrollbarProbe
                {
                    Bounds = new Rectangle(20, 20, 240, 180), AutoScroll = true,
                    AutoScrollMinSize = new System.Drawing.Size(600, 500)
                };
                form.Controls.Add(panel); form.Show(); Application.DoEvents();
                Assert.IsTrue(panel.HorizontalScroll.Visible && panel.VerticalScroll.Visible);
                uint Corner()
                {
                    Assert.IsTrue(GetWindowRect(panel.Handle, out var rect));
                    var dc = GetWindowDC(panel.Handle);
                    Assert.AreNotEqual(nint.Zero, dc);
                    try
                    {
                        var color = GetPixel(dc, rect.Right - rect.Left - SystemInformation.VerticalScrollBarWidth / 2,
                            rect.Bottom - rect.Top - SystemInformation.HorizontalScrollBarHeight / 2);
                        Assert.AreNotEqual(uint.MaxValue, color);
                        return color;
                    }
                    finally { ReleaseDC(panel.Handle, dc); }
                }
                var light = Corner();
                for (var cycle = 0; cycle < 3; cycle++)
                {
                    var painted = panel.NonclientPaints;
                    app.RequestedThemeVariant = ThemeVariant.Dark; Application.DoEvents();
                    Assert.IsTrue(panel.NonclientPaints > painted, "Theme changes must repaint the scrollbar nonclient area.");
                    var dark = Corner();
                    Assert.AreNotEqual(light, dark, "The scrollbar corner must adopt the dark appearance.");
                    painted = panel.NonclientPaints;
                    app.RequestedThemeVariant = ThemeVariant.Light; Application.DoEvents();
                    Assert.IsTrue(panel.NonclientPaints > painted);
                    Assert.AreEqual(light, Corner(), "A dark scrollbar corner must not remain after returning to light.");
                }
                form.Hide();
            }
            catch (Exception error) { failure = error; }
            finally
            {
                ((IApplicationLifeCycle)lifecycle).OnStopped().GetAwaiter().GetResult();
                Application.SetColorMode(oldMode);
                typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
            }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class ScrollbarProbe : System.Windows.Forms.Panel
    {
        internal int NonclientPaints;
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0085) NonclientPaints++;
            base.WndProc(ref message);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out WindowRect rect);
    [DllImport("user32.dll")]
    private static extern nint GetWindowDC(nint window);
    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")]
    private static extern uint GetPixel(nint dc, int x, int y);

    [TestMethod]
    public void GlobalThemeChangesExistingNativeButtonsAndRetainsLocalColors()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = MxuiApplication.SharedApplication;
            var oldMode = Application.ColorMode;
            var lifecycle = new ApplicationLifeCycle();
            try
            {
                var app = ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp())
                    .Use(() => lifecycle).UseDispatcher<MxuiDispatcher>()
                    .UseViewHandler(() => new ViewHandlerProvider()).Build();
                app.RequestedThemeVariant = ThemeVariant.Light;
                ((IApplicationLifeCycle)lifecycle).OnStarting().GetAwaiter().GetResult();
                using var window = new MicroSugar.Mxui.Window { Width = 400, Height = 300 };
                var form = (Form)window.Handler!.PlatformView!.View!;
                using var button = new System.Windows.Forms.Button { Text = "Native", Width = 200, Height = 60 };
                using var custom = new System.Windows.Forms.Label { BackColor = System.Drawing.Color.Gold, ForeColor = System.Drawing.Color.Blue };
                form.Controls.Add(button); form.Controls.Add(custom); form.Show(); Application.DoEvents();
                using var host = new WinFormsRenderSurfaceHost();
                var surface = (Control)host.PlatformView.View!;
                surface.Bounds = new Rectangle(20, 100, 200, 100);
                form.Controls.Add(surface);
                var renderer = new PaintRenderer();
                using var controller = new RenderSurfaceController(host) { Renderer = renderer };
                Rect? nativeClip = null;
                host.Exposed += (_, args) => nativeClip = args.Bounds;
                void CheckPendingFullRepaint()
                {
                    // Drain the theme's HWND updates, then model a scene update
                    // followed by an unrelated 1px native paint before its timer.
                    Application.DoEvents();
                    Assert.IsTrue(host.IsAvailable && host.IsVisible, "The native probe must own a visible drawable surface.");
                    Assert.IsTrue(surface.ClientSize.Width > 0 && surface.ClientSize.Height > 0);
                    Assert.IsTrue(ValidateRect(surface.Handle, 0));
                    controller.InvalidateVisual();
                    surface.Invalidate(new Rectangle(0, 0, surface.Width, 1));
                    var before = renderer.Frames;
                    surface.Update();
                    Assert.AreEqual(before + 1, renderer.Frames);
                    Assert.IsNotNull(nativeClip);
                    Assert.IsTrue(nativeClip.Value.Height < 2);
                    var deadline = System.Diagnostics.Stopwatch.StartNew();
                    while (renderer.Frames == before + 1 && deadline.ElapsedMilliseconds < 1000)
                    { Application.DoEvents(); Thread.Sleep(5); }
                    Assert.IsTrue(renderer.Frames > before + 1, "A partial native paint must not cancel the scene's full redraw.");
                    Assert.IsNull(controller.LastError);
                    Assert.IsNotNull(nativeClip);
                    Assert.AreEqual(host.Info.LogicalSize.Height, nativeClip.Value.Height, 1e-6);
                }
                int Sample()
                {
                    using var image = new Bitmap(button.Width, button.Height);
                    button.DrawToBitmap(image, new Rectangle(0, 0, image.Width, image.Height));
                    return image.GetPixel(image.Width / 2, image.Height * 3 / 4).R;
                }
                var light = Sample();
                app.RequestedThemeVariant = ThemeVariant.Dark; Application.DoEvents();
                Assert.IsTrue(Application.IsDarkModeEnabled);
                var dark = Sample();
                Assert.IsTrue(dark < light - 40, $"Native button light={light}, dark={dark}");
                Assert.AreEqual(System.Drawing.Color.Gold, custom.BackColor); Assert.AreEqual(System.Drawing.Color.Blue, custom.ForeColor);
                CheckPendingFullRepaint();
                app.RequestedThemeVariant = ThemeVariant.Light; Application.DoEvents();
                Assert.AreEqual(light, Sample(), 5);
                CheckPendingFullRepaint();
                form.Hide();
            }
            catch (Exception error) { failure = error; }
            finally
            {
                ((IApplicationLifeCycle)lifecycle).OnStopped().GetAwaiter().GetResult();
                Application.SetColorMode(oldMode);
                typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
            }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class PaintRenderer : IRenderSurfaceRenderer
    {
        private IRenderSurface? _surface;
        public int Frames;
        public void Attach(IRenderSurface surface) => _surface = surface;
        public void Resize(RenderSurfaceInfo info) { }
        public void Render(RenderFrame frame)
        {
            Frames++;
            var graphics = _surface!.GetFeature<IWinFormsPaintFeature>()!.Graphics;
            using var brush = new SolidBrush(Application.IsDarkModeEnabled ? System.Drawing.Color.Black : System.Drawing.Color.White);
            graphics.FillRectangle(brush, 0, 0, _surface.Info.PixelWidth, _surface.Info.PixelHeight);
        }
        public void Detach() => _surface = null;
    }
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ValidateRect(nint window, nint rectangle);
}
