using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Hosting;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinUI.Rendering;

public sealed partial class WinUIRenderSurfaceHost : IWinUICanvasPresentationFeature
{
    private CompositionDrawingSurface? _canvasSource;
    private CompositionDrawingSurface? _canvasBackSource;
    private CanvasDevice? _canvasSourceDevice;
    private CompositionGraphicsDevice? _canvasGraphics;
    private CompositionSurfaceBrush? _canvasBrush;
    private SpriteVisual? _canvasVisual;
    private RenderSurfaceInfo? _canvasSourceInfo;
    internal IRenderSurfaceDamageFeature? CanvasDamage { get; set; }

    internal bool CanUpdateCanvas(CanvasDevice device, RenderSurfaceInfo info)
        => _canvasSource is not null && ReferenceEquals(info, _canvasSourceInfo) &&
            ReferenceEquals(info, Info) && ReferenceEquals(device, _canvasSourceDevice);

    internal void UpdateCanvas(CanvasRenderTarget target, RenderSurfaceInfo info, Windows.Foundation.Rect pixels)
    {
        CheckThread();
        if (_disposed || !_drawing || !IsAvailable || !CanUpdateCanvas(target.Device, info))
            throw new InvalidOperationException("A canvas update requires the currently published surface.");

        // BeginDraw maps the top-left of the update rectangle to the session origin.
        var destination = new Windows.Foundation.Rect(0, 0, pixels.Width, pixels.Height);
        using (var drawing = CanvasComposition.CreateDrawingSession(_canvasSource!, pixels, 96))
        {
            drawing.Blend = CanvasBlend.Copy;
            drawing.FillRectangle(destination, Windows.UI.Color.FromArgb(0, 0, 0, 0));
            drawing.Blend = CanvasBlend.SourceOver;
            drawing.DrawImage(target, destination, pixels, 1, CanvasImageInterpolation.NearestNeighbor);
        }
        if (RenderPerformanceDiagnostics.IsEnabled)
            RenderPerformanceDiagnostics.Count("WinUI.Canvas.PartialSubmission", pixels.ToString());
        _compositionCommit?.MarkPresented();
    }

    public void PresentCanvas(CanvasRenderTarget target, RenderSurfaceInfo info)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(WinUIRenderSurfaceHost));
        if (!_enableDrawing || !_drawing || !IsAvailable) throw new InvalidOperationException("Canvas presentation requires the active drawing frame.");
        if (!ReferenceEquals(info, Info)) throw new InvalidOperationException("Surface changed during GPU presentation.");
        var device = target.Device;
        var previous = _canvasSourceInfo;
        var sameDevice = ReferenceEquals(_canvasSourceDevice, device);
        var compatible = _canvasSource is not null && sameDevice && previous is not null &&
            previous.Generation == info.Generation && previous.PixelWidth == info.PixelWidth && previous.PixelHeight == info.PixelHeight;
        var compositor = ElementCompositionPreview.GetElementVisual(_panel).Compositor;
        var graphics = sameDevice && _canvasGraphics is not null ? _canvasGraphics :
            CanvasComposition.CreateCompositionGraphicsDevice(compositor, device);
        var source = compatible ? _canvasBackSource : null;
        var ownsSource = source is null;
        var published = false;
        try
        {
            source ??= graphics.CreateDrawingSurface(new Windows.Foundation.Size(info.PixelWidth, info.PixelHeight),
                Microsoft.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,
                Microsoft.Graphics.DirectX.DirectXAlphaMode.Premultiplied);
            // Preserve the existing Win2D renderer and GPU-side copy. A composition
            // surface has no XAML Image/aggregated CanvasImageSource peer to retire.
            using (var drawing = CanvasComposition.CreateDrawingSession(source))
            { drawing.Clear(Windows.UI.Color.FromArgb(0, 0, 0, 0)); drawing.DrawImage(target); }
            if (_canvasVisual is null)
            {
                CompositionSurfaceBrush? brush = null;
                SpriteVisual? visual = null;
                try
                {
                    brush = compositor.CreateSurfaceBrush(source);
                    visual = compositor.CreateSpriteVisual();
                    brush.Stretch = CompositionStretch.Fill;
                    visual.Brush = brush;
                    visual.Size = new((float)info.LogicalSize.Width, (float)info.LogicalSize.Height);
                    ElementCompositionPreview.SetElementChildVisual(_panel, visual);
                }
                catch (Exception error)
                {
                    DrawingSessionCleanup.Rollback(error, () => { if (visual is not null) visual.Brush = null; },
                        () => { if (brush is not null) brush.Surface = null; }, () => visual?.Dispose(), () => brush?.Dispose());
                    throw;
                }
                _canvasVisual = visual; _canvasBrush = brush;
            }
            else
            {
                var oldSize = _canvasVisual.Size;
                _canvasVisual.Size = new((float)info.LogicalSize.Width, (float)info.LogicalSize.Height);
                try { _canvasBrush!.Surface = source; }
                catch (Exception error) { DrawingSessionCleanup.Rollback(error, () => _canvasVisual.Size = oldSize); throw; }
            }
            var oldSource = _canvasSource;
            var oldBack = _canvasBackSource;
            var oldGraphics = _canvasGraphics;
            _canvasBackSource = compatible ? oldSource : null;
            _canvasSource = source; _canvasSourceDevice = device;
            _canvasSourceInfo = info; _canvasGraphics = graphics;
            published = true;
            _compositionCommit?.MarkPresented();
            DrawingSessionCleanup.Run(
                () => { if (!compatible) oldSource?.Dispose(); },
                () => { if (!compatible && !ReferenceEquals(oldBack, oldSource)) oldBack?.Dispose(); },
                () => { if (!ReferenceEquals(oldGraphics, graphics)) oldGraphics?.Dispose(); });
            if (_drawingCanvas is not null)
            {
                var canvas = _drawingCanvas; _drawingCanvas = null;
                _panel.Children.Remove(canvas); WinUIDrawingSession.ReleaseFrame(canvas);
            }
        }
        finally
        {
            if (!published) DrawingSessionCleanup.Run(
                () => { if (ownsSource) source?.Dispose(); },
                () => { if (!ReferenceEquals(graphics, _canvasGraphics)) graphics.Dispose(); });
        }
    }
    private void ClearCanvasPresentation()
    {
        var visual = _canvasVisual; var brush = _canvasBrush;
        var source = _canvasSource; var back = _canvasBackSource; var graphics = _canvasGraphics;
        _canvasVisual = null; _canvasBrush = null; _canvasSource = _canvasBackSource = null;
        _canvasGraphics = null; _canvasSourceDevice = null; _canvasSourceInfo = null;
        DrawingSessionCleanup.Run(
            () => { if (visual is not null) ElementCompositionPreview.SetElementChildVisual(_panel, null); },
            () => { if (visual is not null) visual.Brush = null; },
            () => { if (brush is not null) brush.Surface = null; },
            () => source?.Dispose(),
            () => { if (!ReferenceEquals(back, source)) back?.Dispose(); },
            () => brush?.Dispose(), () => visual?.Dispose(), () => graphics?.Dispose());
    }
}
