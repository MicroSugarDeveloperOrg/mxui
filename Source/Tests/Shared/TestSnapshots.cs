#if !SNAPSHOT_NONE
extern alias SnapshotEngine;
#endif

using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

internal sealed class SnapshotSession(IDrawingContext context, Action? submit = null) : IDrawingSession
{
    public IDrawingContext Context => context;
    public void Dispose() => submit?.Invoke();
}

internal static class TestSnapshots
{
    // Call outside exception assertions and playback code that catches capture failures.
    internal static void RequireBackend()
    {
#if SNAPSHOT_NONE
        _ = Create();
#endif
    }

    internal static DrawingImage Capture(int width, int height, Action<IDrawingContext> draw, double scale = 1)
        => Create().Capture(new RenderSurfaceInfo(new Size(width / scale, height / scale), width, height, scale, scale, 1), draw);

    internal static IDrawingSnapshotFeature Create(long maximumPixelBytes = 256L * 1024 * 1024)
    {
#if SNAPSHOT_GDI
#pragma warning disable CA1416 // SNAPSHOT_GDI is only defined in a build on Windows.
        return new SnapshotEngine::MicroSugar.Mxui.Rendering.Gdi.GdiDrawingSnapshotBackend(maximumPixelBytes);
#pragma warning restore CA1416
#elif SNAPSHOT_NONE
#if SNAPSHOT_SMOKE
        throw new PlatformNotSupportedException("This host has no snapshot backend for a console test process.");
#else
        Assert.Inconclusive("This host has no snapshot backend for a console test process."); throw new InvalidOperationException();
#endif
#else
        return new SnapshotEngine::MicroSugar.Mxui.GTK.Rendering.GtkDrawingSnapshotBackend(maximumPixelBytes);
#endif
    }
}
