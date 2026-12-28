using MicroSugar.Mxui.Rendering;
#if IOS
using PlatformSession = MicroSugar.Mxui.iOS.Rendering.IOSDrawingSession;
namespace MicroSugar.Mxui.iOS.Rendering;
#else
using PlatformSession = MicroSugar.Mxui.macOS.Rendering.MacOSDrawingSession;
namespace MicroSugar.Mxui.macOS.Rendering;
#endif

/// <summary>Independent CoreGraphics bitmap capture with platform CoreText; no native window is required.</summary>
public sealed class AppleDrawingSnapshotBackend(long maximumPixelBytes = 256L * 1024 * 1024) : DrawingSnapshotBackend(maximumPixelBytes)
{
    public override bool TryGetTextLayoutProvider(double pixelScale, out ITextLayoutProvider? provider)
    {
        if (!(pixelScale > 0) || double.IsInfinity(pixelScale)) throw new ArgumentOutOfRangeException(nameof(pixelScale));
        // DIP shaping is scale independent. Never lend the capture session's owner to the caller.
        var owner = new object();
        TextLayout Shape(TextLayoutRequest value) => AppleTextLayout.Create(value, owner, 0);
        provider = new DetachedTextProvider(request => AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request), coverage: AppleTextLayout.Coverage);
        return true;
    }

    protected override DrawingImage CaptureCore(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        using var session = new PlatformSession(info, new object(), _ => { }, () => { });
        painter(session.Context);
        return FromPremultipliedPixels(info, session.CopySnapshotPixels(), bgra: false);
    }
}
