using Microsoft.Graphics.Canvas;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Win2D;
namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>Independent Win2D target and device. Does not borrow or resize the presentation swap chain.</summary>
public sealed class WinUIDrawingSnapshotBackend(long maximumPixelBytes = 256L * 1024 * 1024) : DrawingSnapshotBackend(maximumPixelBytes)
{
    public override bool TryGetTextLayoutProvider(double pixelScale, out ITextLayoutProvider? provider)
    {
        base.TryGetTextLayoutProvider(pixelScale, out _);
        provider = new SnapshotTextProvider(pixelScale);
        return true;
    }

    private sealed class SnapshotTextProvider(double scale) : ITextLayoutProvider, MicroSugar.Mxui.Typography.IFontCoverageSource
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly RenderSurfaceInfo _info = new(MicroSugar.Mxui.Size.Zero, 0, 0, scale, 0);
        private CanvasDevice? _device;
        private TextLayoutScope? _scope;
        public MicroSugar.Mxui.Typography.IFontCoverage FontCoverage => WinUIRenderSurfaceHost.DetachedCoverage;
        public TextLayout CreateTextLayout(TextLayoutRequest request)
        {
            if (_thread != Environment.CurrentManagedThreadId)
                throw new InvalidOperationException("The snapshot provider belongs to its layout thread.");
            var device = CanvasDevice.GetSharedDevice();
            if (_scope is null || !ReferenceEquals(device, _device))
            {
                _device = device;
                _scope = new(_info, () => ReferenceEquals(device, CanvasDevice.GetSharedDevice()) ? _info : null);
            }
            var scope = _scope;
            TextLayout Shape(TextLayoutRequest value) => WinUITextLayout.Create(device, value, this, 0).BindGeometry(scope);
            return AdvancedTextLayout.RequiresComposition(request)
                ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
        }

        public ITextFormatter CreateTextFormatter(TextLayoutRequest paragraph) =>
            new RetainedParagraph(this, paragraph ?? throw new System.ArgumentNullException(nameof(paragraph)));
    }

    protected override DrawingImage CaptureCore(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        using var device = new CanvasDevice();
        using var session = new Win2DRasterDrawingSession(device, info, new object());
        painter(session.Context);
        return session.Snapshot();
    }
}
