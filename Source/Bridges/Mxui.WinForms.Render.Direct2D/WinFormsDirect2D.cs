using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.WinForms.Rendering;

/// <summary>Optional Direct2D/DirectWrite GPU drawing for the complete controls library.
/// No default-host substitution and no Render3D dependency. An injected D3D11 device is borrowed.</summary>
public static class WinFormsDirect2D
{
    public static WinFormsRenderSurfaceHost CreateHost(Direct3D11Device? device = null,
        long maximumFrameBytes = 128L * 1024 * 1024, GpuColorSpace colorSpace = GpuColorSpace.Srgb)
    {
        WinFormsRenderSurfaceHost? host = null;
        var presenter = new Presenter();
        var backend = new Direct2DGpuDrawingBackend((lease, info) =>
        {
            var control = (System.Windows.Forms.Control)host!.PlatformView.View!;
            var alpha = (control.FindForm() as IWinFormsWindowAlphaHost);
            var transparent = alpha?.UsesGpuComposition == true;
            if (presenter.Present((Direct3D11Device)host.Surface.GetFeature<IRenderSurfaceGraphicsDeviceFeature>()!.GraphicsDevice,
                transparent ? alpha!.GetCompositionWindow(control) : control.Handle, lease,
                transparent, alpha?.AlphaOpacity ?? 1, transparent ? alpha!.GetSurfacePlacement(control) : null) == GpuPresentationStatus.Busy)
                host.RequestFrame(); // Pace retry through the host; don't lose the final interactive frame.
        }, device, maximumFrameBytes, colorSpace);
        try
        {
            return host = new WinFormsRenderSurfaceHost(new Backend(backend, presenter, () =>
            {
                var color = ((System.Windows.Forms.Control)host!.PlatformView.View!).BackColor;
                return new MicroSugar.Mxui.Media.Color(color.A, color.R, color.G, color.B);
            }));
        }
        catch { try { presenter.Dispose(); } finally { backend.Dispose(); } throw; }
    }
    private sealed class Presenter : IDisposable
    {
        private Direct3D11SwapChain? _swapChain;
        private nint _window;
        private bool _transparent;
        internal GpuPresentationStatus Present(Direct3D11Device device, nint window, MicroSugar.Mxui.Rendering.Composition.IGpuSurfaceLease surface,
            bool transparent, double opacity, WindowSurfacePlacement? placement)
        {
            var descriptor = surface.Descriptor;
            if (_window != window || _transparent != transparent || _swapChain is not null && _swapChain.ColorSpace != descriptor.ColorSpace) { Dispose(); _window = window; _transparent = transparent; }
            _swapChain ??= new(device, window, descriptor.PixelWidth, descriptor.PixelHeight, transparent, descriptor.ColorSpace);
            _swapChain.Resize(descriptor.PixelWidth, descriptor.PixelHeight);
            _swapChain.SetOpacity(opacity);
            UpdateLayout(placement);
            _swapChain.TryPresent(surface);
            return _swapChain.LastPresentStatus;
        }
        public void Dispose() { _swapChain?.Dispose(); _swapChain = null; _window = 0; }
        internal void UpdateLayout(WindowSurfacePlacement? placement)
        {
            if (_swapChain is null || placement is not { } p) return;
            _swapChain.SetCompositionLayout(new Rect(p.Bounds.X, p.Bounds.Y, p.Bounds.Width, p.Bounds.Height),
                new Rect(p.Clip.X, p.Clip.Y, p.Clip.Width, p.Clip.Height), p.ZOrder);
        }
    }
    private sealed class Backend(Direct2DGpuDrawingBackend drawing, Presenter presenter,
        Func<MicroSugar.Mxui.Media.Color> background) : IRenderSurfaceGpuDrawingFeature, IRenderSurfaceTextLayoutFeature,
        ITextLayoutProvider, IFontCoverage, MicroSugar.Mxui.Rendering.Composition.ICompositionLayerPixels,
        IRenderSurfaceGraphicsDeviceFeature, IRenderSurfaceGpuFeature, ICompositionSurfaceInteropFeature, IWinFormsGpuWindowAlphaFeature, IRenderSurfaceRecoveryFeature, IWinFormsRegionDamageGpuFeature, IDisposable
    {
        public bool IsRecovering => false;
        public bool IsRecoveryReady => drawing.IsRecoveryReady;
        public bool RequestRecovery() { presenter.Dispose(); return drawing.RequestRecovery(); }
        public IWinFormsWindowAlphaHost? AlphaHost { get; set; }
        public void UpdateCompositionLayout(System.Windows.Forms.Control surface)
        { if (AlphaHost?.UsesGpuComposition == true) presenter.UpdateLayout(AlphaHost.GetSurfacePlacement(surface)); }
        public string BackendName => drawing.BackendName;
        byte[]? MicroSugar.Mxui.Rendering.Composition.ICompositionLayerPixels.PaintLayer(RenderSurfaceInfo info, Action<IDrawingContext> painter)
            => ((MicroSugar.Mxui.Rendering.Composition.ICompositionLayerPixels)drawing).PaintLayer(info, painter);
        public bool PreservesContents => drawing.PreservesContents;
        public bool CanRepairRegions(RenderSurfaceInfo info) => AlphaHost?.UsesGpuComposition != true && drawing.CanRepairRegions(info);
        public IGraphicsDevice GraphicsDevice => drawing.GraphicsDevice;
        public MicroSugar.Mxui.Rendering.Composition.GpuBackend GpuBackend => drawing.GpuBackend;
        public Guid DeviceId => drawing.DeviceId;
        public TextLayout CreateTextLayout(TextLayoutRequest request) => drawing.CreateTextLayout(request);
        ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph) => ((ITextLayoutProvider)drawing).CreateTextFormatter(paragraph);
        FontLookupStatus IFontCoverage.GetGlyph(FontDescriptor face, int codePoint, out ushort glyphIndex)
            => ((IFontCoverage)drawing).GetGlyph(face, codePoint, out glyphIndex);
        FontLookupStatus IFontCoverage.MatchCharacter(FontDescriptor request, int codePoint, out FontMatch? match, System.Globalization.CultureInfo? culture)
            => ((IFontCoverage)drawing).MatchCharacter(request, codePoint, out match, culture);
        public void ResizeGpuDrawing(RenderSurfaceInfo info) => drawing.ResizeGpuDrawing(info);
        public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
        {
            var session = drawing.BeginGpuDraw(info, frame);
            try
            {
                // Only the opaque HWND route supplies a host backdrop. Composition
                // retains the session's cleared/retained premultiplied alpha.
                if (AlphaHost?.UsesGpuComposition != true)
                    session.Context.FillRectangle(new Rect(info.LogicalSize), background());
                return session;
            }
            catch (Exception error)
            {
                try { ((IAbortableDrawingSession)session).Abort(); }
                catch (Exception abortError) { throw new AggregateException("GPU backdrop setup and frame cancellation failed.", error, abortError); }
                throw;
            }
        }
        public MicroSugar.Mxui.Rendering.Composition.IGpuSurfaceLease CreateGpuSurface(int width, int height) => drawing.CreateGpuSurface(width, height);
        public bool CanImport(MicroSugar.Mxui.Rendering.Composition.GpuSurfaceDescriptor descriptor) => drawing.CanImport(descriptor);
        public void Dispose() { try { presenter.Dispose(); } finally { drawing.Dispose(); } }
    }
}
