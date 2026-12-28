using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering;

/// <summary>Browser-thread Canvas2D capture on a private canvas. Import the drawing module through
/// UseWasmDrawing before use. Never acquires a context on the application's GPU or software canvas.</summary>
public sealed partial class WasmDrawingSnapshotBackend(long maximumPixelBytes = 256L * 1024 * 1024) : IDrawingSnapshotFeature
{
    [JSImport("createSnapshotCanvas", WasmDrawingInterop.Module)]
    private static partial JSObject CreateCanvas(int width, int height);
    [JSImport("readSnapshotPixels", WasmDrawingInterop.Module)]
    private static partial void ReadPixels(JSObject canvas, [JSMarshalAs<JSType.MemoryView>] Span<byte> pixels);
    [JSImport("releaseSnapshotCanvas", WasmDrawingInterop.Module)]
    private static partial void ReleaseCanvas(JSObject canvas);

    public DrawingImage Capture(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        if (info is null) throw new ArgumentNullException(nameof(info));
        if (painter is null) throw new ArgumentNullException(nameof(painter));
        if (maximumPixelBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumPixelBytes));
        long bytes;
        try { bytes = checked((long)info.PixelWidth * info.PixelHeight * 4); }
        catch (OverflowException) { throw new ArgumentOutOfRangeException(nameof(info)); }
        if (info.PixelWidth <= 0 || info.PixelHeight <= 0 || bytes > maximumPixelBytes || bytes > int.MaxValue)
            throw new ArgumentException("Snapshot dimensions exceed the pixel budget.", nameof(info));
        using var canvas = CreateCanvas(info.PixelWidth, info.PixelHeight);
        var owner = new object(); var cache = new WasmTextLayoutCache(owner);
        try
        {
            using (var session = new WasmDrawingSession(canvas, info, owner, cache, null, () => { }))
                using (session.Context.Save())
                { session.Context.ClipRectangle(new Rect(info.LogicalSize)); painter(session.Context); }
            var pixels = new byte[(int)bytes];
            ReadPixels(canvas, pixels);
            return DrawingImage.FromRgba32(info.PixelWidth, info.PixelHeight, pixels);
        }
        finally { DrawingSessionCleanup.Run(cache.Clear, () => ReleaseCanvas(canvas)); }
    }
}
