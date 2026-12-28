using MicroSugar.Mxui.WinForms.Render.Tests;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class WindowAlphaContractTests
{
    [TestMethod]
    public void PopupAlphaIsPreparedBeforeShowingWithoutExposingAnOpaqueFirstFrame() => Sta(() =>
    {
        using var popup=new BufferedForm {FormBorderStyle=FormBorderStyle.None,AutoScaleMode=AutoScaleMode.None,ClientSize=new(400,240)};
        popup.SetPerPixelAlpha(true,1);popup.PreparePopupPresentation();
        Assert.IsFalse(popup.Visible);Assert.IsTrue(popup.HasAlphaPresentation);Assert.AreNotEqual(0L,(long)Style(popup)&0x80000);
        var handle=popup.Handle;popup.PreparePopupPresentation();Assert.AreEqual(handle,popup.Handle,"Repeated preparation must not recreate the HWND.");
    });
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SoftwareAlphaDiscardsAFrameWhoseTargetResizesOrUnparentsDuringPreparation(bool unparent) => Sta(() =>
    {
        using var window=new BufferedForm {FormBorderStyle=FormBorderStyle.None,AutoScaleMode=AutoScaleMode.None,ClientSize=new(1000,700)};
        window.SetPerPixelAlpha(true,1);
        using var host=new WinFormsRenderSurfaceHost();
        var control=(Control)host.PlatformView.View!; window.Controls.Add(control); control.Bounds=window.ClientRectangle;
        window.Show();
        var changed=false; var frames=0;
        host.Frame+=(_,_)=>
        {
            frames++;
            if(changed)return;
            changed=true;
            if(unparent)window.Controls.Remove(control);
            else control.ClientSize=new(control.Width-120,control.Height-80);
        };
        control.Refresh();
        Assert.IsTrue(changed);
        Assert.IsNull(host.LastError,"A frame invalidated by synchronous layout/unmount must not be submitted to its retired alpha target.");
        if(unparent){window.Controls.Add(control);control.Bounds=window.ClientRectangle;}
        control.Refresh();
        Assert.IsTrue(frames>=2); Assert.IsNull(host.LastError); Assert.IsTrue(window.HasAlphaPresentation);
    });
    [PerformanceBudget, TestMethod]
    public void SoftwareInputMaskIsIndependentOfPixelsAndRestoresTheOrdinaryLayeredRoute() => Sta(() =>
    {
        using var window = new BufferedForm { FormBorderStyle = FormBorderStyle.None, AutoScaleMode = AutoScaleMode.None, ClientSize = new(480, 320) };
        using var surface = new Control { Bounds = window.ClientRectangle }; window.Controls.Add(surface);
        IWinFormsWindowAlphaHost alpha = window; alpha.RegisterSurface(surface, false);
        window.Opacity = .4; // Existing uniform-layered flags must not leak into the input HWND.
        window.SetPerPixelAlpha(true, .7);
        window.InputRegion = new(new WindowShapeRectangle(new Rect(.5, 0, .5, 1)));
        using var bitmap = new System.Drawing.Bitmap(480, 320, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap)) graphics.Clear(System.Drawing.Color.FromArgb(128, 80, 120, 160));
        alpha.PresentAlpha(bitmap, surface);
        Assert.IsTrue(window.UsesIndependentSoftwareInput); Assert.IsFalse(alpha.UsesGpuComposition);
        Assert.AreEqual(1d, window.Opacity); Assert.AreEqual(.7, alpha.AlphaOpacity);
        Assert.AreEqual(0x200000L, (long)Style(window) & 0x280000L);
        var region = CreateRectRgn(0, 0, 0, 0);
        try
        {
            Assert.AreNotEqual(0, GetWindowRgn(window.Handle, region));
            Assert.IsFalse(PtInRegion(region, 80, 160)); Assert.IsTrue(PtInRegion(region, 360, 160));
            var hwnd = window.Handle;
            window.InputRegion = new(new WindowShapeRectangle(new Rect(0, 0, .25, 1)));
            Assert.AreEqual(hwnd, window.Handle, "Replacing a mask must preserve native input/focus handles.");
            Assert.AreNotEqual(0, GetWindowRgn(hwnd, region));
            Assert.IsTrue(PtInRegion(region, 80, 160)); Assert.IsFalse(PtInRegion(region, 360, 160));
            var left = window.InputRegion; var right = new WindowInputRegion(new WindowShapeRectangle(new Rect(.5, 0, .5, 1)));
            var timer = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 50; i++) window.InputRegion = i % 2 == 0 ? right : left;
            timer.Stop(); Assert.AreEqual(hwnd, window.Handle);
            Assert.IsTrue(timer.Elapsed < TimeSpan.FromSeconds(1), "Retained rectangular input replacement exceeded its native microbenchmark budget.");
            Assert.AreEqual(128, bitmap.GetPixel(0, 0).A, "Input regions must not rewrite source alpha.");
            window.InputTransparent = true;
            Assert.AreNotEqual(0, GetWindowRgn(hwnd, region)); Assert.IsFalse(PtInRegion(region, 80, 160));
            window.InputTransparent = false;
            window.InputRegion = null;
            Assert.IsFalse(window.UsesIndependentSoftwareInput); Assert.IsFalse(alpha.UsesGpuComposition);
            Assert.AreEqual(0x80000L, (long)Style(window) & 0x280000L);
            alpha.PresentAlpha(bitmap, surface);
        }
        finally { DeleteObject(region); }
    });
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowRgn(nint window, nint region);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool PtInRegion(nint region, int x, int y);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteObject(nint value);

    [TestMethod]
    public void InitialSurfaceAndCaptionUseThemeBeforeShowingAndPreserveUserColor() => Sta(() =>
    {
#pragma warning disable WFO5001
        var previous = Application.ColorMode;
        try
        {
            foreach (var mode in new[] { SystemColorMode.Dark, SystemColorMode.Classic })
            {
                Application.SetColorMode(mode);
                using var window = new BufferedForm();
                Assert.IsFalse(window.IsHandleCreated);
                Assert.AreEqual(System.Drawing.SystemColors.Control.ToArgb(), window.BackColor.ToArgb());
                _ = window.Handle;
                if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                {
                    Assert.IsTrue(DwmGetWindowAttribute(window.Handle, 20, out var dark, sizeof(int)) >= 0);
                    Assert.AreEqual(Application.IsDarkModeEnabled && !SystemInformation.HighContrast ? 1 : 0, dark);
                }
                using var custom = new BufferedForm { BackColor = System.Drawing.Color.Purple };
                _ = custom.Handle;
                Assert.AreEqual(System.Drawing.Color.Purple, custom.BackColor);
            }
        }
        finally { Application.SetColorMode(previous); }
#pragma warning restore WFO5001
    });

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

    [TestMethod]
    public void GpuAlphaUsesCompositionInsteadOfLayeredBitmapsAndRestoresOrdinaryWindows() => Sta(() =>
    {
        using var window = new BufferedForm { AutoScaleMode = AutoScaleMode.None, FormBorderStyle = FormBorderStyle.None, ClientSize = new(480, 320) };
        IWinFormsWindowAlphaHost alpha = window;
        var created = 0; window.HandleCreated += (_, _) => created++;
        _ = window.Handle;
        window.SetPerPixelAlpha(true, .6);
        Assert.IsFalse(alpha.UsesGpuComposition);
        Assert.AreEqual(0L, (long)Style(window) & 0x00280000L, "Native-only windows must not activate a GPU or bitmap presenter.");
        alpha.SetGpuPresenter(true);
        Assert.IsTrue(alpha.UsesGpuComposition);
        Assert.AreEqual(0x00200000L, (long)Style(window) & 0x00280000L);
        Assert.AreEqual(.6, alpha.AlphaOpacity);
        Assert.AreEqual(1d, window.Opacity, "Uniform layered alpha must never replace GPU composition.");
        var generation = created;
        window.SetPerPixelAlpha(true, .4);
        Assert.AreEqual(generation, created, "Opacity changes must not destroy the GPU context.");
        using var bitmap = new System.Drawing.Bitmap(480, 320);
        using var child = new Control();
        Assert.ThrowsExactly<InvalidOperationException>(() => alpha.PresentAlpha(bitmap, child));
        window.SetPerPixelAlpha(false, 1);
        Assert.IsFalse(alpha.UsesGpuComposition);
        Assert.AreEqual(0L, (long)Style(window) & 0x00280000L);
        Assert.IsTrue(created > generation);
    });

    [TestMethod]
    public void CompositionRetainsPartialSurfacesAndTracksClientResize() => Sta(() =>
    {
        using var window = new BufferedForm { AutoScaleMode = AutoScaleMode.None, FormBorderStyle = FormBorderStyle.None, ClientSize = new(480, 320) };
        using var surface = new Control { Bounds = window.ClientRectangle };
        window.Controls.Add(surface);
        window.SetPerPixelAlpha(true, 1);
        IWinFormsWindowAlphaHost alpha = window; alpha.SetGpuPresenter(true);
        _ = window.Handle;
        Assert.AreEqual(window.ClientSize, surface.ClientSize, "Full client size after initial HWND creation.");
        Assert.AreEqual(window.PointToScreen(System.Drawing.Point.Empty), surface.PointToScreen(System.Drawing.Point.Empty), "Full client origin after initial HWND creation.");
        var presentation = alpha.GetCompositionWindow(surface);
        Assert.AreNotEqual(nint.Zero, presentation);
        Assert.AreNotEqual(window.Handle, presentation, "GPU presentation is separate from native input geometry.");
        surface.Left = 1;
        Assert.AreEqual(presentation, alpha.GetCompositionWindow(surface));
        Assert.AreEqual(1, alpha.GetSurfacePlacement(surface).Bounds.X);
        surface.Left = 0; window.ClientSize = new(640, 420);
        Assert.AreEqual(presentation, alpha.GetCompositionWindow(surface));
        surface.Bounds = window.ClientRectangle;
        Assert.AreEqual(presentation, alpha.GetCompositionWindow(surface));
        window.FormBorderStyle = FormBorderStyle.FixedSingle;
        Assert.ThrowsExactly<NotSupportedException>(() => alpha.GetCompositionWindow(surface));
    });

    [TestMethod]
    public void GpuMountAndUnmountOwnTheAlphaNegotiationWithoutEnablingSoftware() => Sta(() =>
    {
        using var window = new BufferedForm { FormBorderStyle = FormBorderStyle.None };
        window.SetPerPixelAlpha(true, 1);
        var backend = new AlphaBackend();
        using var gpu = new WinFormsRenderSurfaceHost(backend);
        using var software = new WinFormsRenderSurfaceHost();
        var control = (Control)gpu.PlatformView.View!;
        window.Controls.Add(control);
        Assert.AreSame(window, backend.AlphaHost);
        Assert.IsTrue(((IWinFormsWindowAlphaHost)window).UsesGpuComposition);
        Assert.AreEqual(control.Handle, gpu.PlatformView.Handle, "A mode change must not expose the retired child HWND.");
        Assert.IsNull(software.GetFeature<IRenderSurfaceGpuDrawingFeature>());
        Assert.ThrowsExactly<NotSupportedException>(() => gpu.BeginDraw());
        window.Controls.Remove(control);
        Assert.IsNull(backend.AlphaHost);
        Assert.IsFalse(((IWinFormsWindowAlphaHost)window).UsesGpuComposition);
        window.Controls.Add(control);
        gpu.Dispose();
        Assert.IsNull(backend.AlphaHost);
        Assert.IsFalse(((IWinFormsWindowAlphaHost)window).UsesGpuComposition);
        window.SetPerPixelAlpha(false, 1); // No stale callbacks into a disposed host/backend.
    });

    private sealed class AlphaBackend : IWinFormsGpuFrameFeature, IWinFormsGpuWindowAlphaFeature, IDisposable
    {
        private bool _disposed;
        public IWinFormsWindowAlphaHost? AlphaHost { get; set; }
        public bool RequiresOwnDc => false;
        public bool IsAvailable => !_disposed;
        public event EventHandler? StateChanged { add { } remove { } }
        public void AttachWindow(nint window) => ObjectDisposedException.ThrowIf(_disposed, this);
        public void DetachWindow() => ObjectDisposedException.ThrowIf(_disposed, this);
        public void BeginFrame(RenderSurfaceInfo info) => throw new NotSupportedException();
        public void CompleteFrame(bool publish) => throw new NotSupportedException();
        public void Dispose() => _disposed = true;
        public string BackendName => "contract-only";
        public bool PreservesContents => false;
        public void ResizeGpuDrawing(RenderSurfaceInfo info) { }
        public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame) => throw new NotSupportedException();
    }
    private static nint Style(Control window) => User32Interop.GetWindowLongPtr(window.Handle, User32Interop.GWL_EXSTYLE);
    private static void Sta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception caught) { error = caught; } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
