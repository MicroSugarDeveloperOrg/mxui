using CoreAnimation;
using Foundation;
using CoreGraphics;
using Metal;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Metal;
using Surface = IOSurface.IOSurface;

#if MXUI_METAL_IOS
namespace MicroSugar.Mxui.iOS.Rendering.Metal;
#else
namespace MicroSugar.Mxui.macOS.Rendering.Metal;
#endif

public sealed partial class AppleMetalRenderSurfaceHost
{
    private AppleIndependentComposition? _composition;
    private MetalDrawingBackend? _snapshotDevice;
    private CALayer? _cover;
    private readonly List<Surface> _pool = new();
    private int _cursor, _remaining;
    private static readonly NSString ContentsKey = new("contents");
    private AtomicScenePresentation? _atomic;

    private static long SurfaceBytes(RenderSurfaceInfo info) =>
        checked(((info.PixelWidth * 4L + 255) & ~255L) * info.PixelHeight);

    private string? CompositionBlock()
    {
        if (_extendedColor) return "Extended-linear HDR requires shared Metal presentation.";
#if MXUI_METAL_IOS
        if (_view?.Window is not { } window || window.Alpha < 1)
#else
        if (_view?.Window is not { } window || !window.IsOpaque || window.AlphaValue < 1)
#endif
            return "Transparent or detached windows require shared Metal presentation.";
        if (_device == null || !_device.CanReserveBody(checked(3 * SurfaceBytes(Info))))
            return "The Metal texture budget cannot hold three full-window composition surfaces.";
        return null;
    }

    private Surface Allocate(RenderSurfaceInfo info)
    {
        var bytes = _extendedColor ? 8 : 4;
        var stride = (info.PixelWidth * bytes + 255) & ~255;
        return new Surface(new IOSurface.IOSurfaceOptions {
            Width = info.PixelWidth, Height = info.PixelHeight, BytesPerRow = stride, BytesPerElement = bytes,
            PixelFormat = _extendedColor ? 0x52476841u : 0x42475241u
        });
    }

    private IMTLTexture Texture(Surface surface, RenderSurfaceInfo info)
    {
        using var desc = MTLTextureDescriptor.CreateTexture2DDescriptor(
            _extendedColor ? MTLPixelFormat.RGBA16Float : MTLPixelFormat.BGRA8Unorm,
            (nuint)info.PixelWidth, (nuint)info.PixelHeight, false);
        desc.Usage = MTLTextureUsage.RenderTarget | MTLTextureUsage.ShaderRead;
        desc.StorageMode = MTLStorageMode.Shared;
        return _view!.Device!.CreateTexture(desc, surface, 0) ?? throw new InvalidOperationException("No IOSurface texture.");
    }

    private void SnapshotShadersReady()
    {
        if (_disposed || _failed) return;
        _composition?.RefreshPendingShaders();
    }

    private (Surface Image, bool Pending) Capture(RenderSurfaceInfo info, Action<IDrawingContext> paint)
    {
        if (CompositionBlock() is { } reason) throw new NotSupportedException(reason);
        var gpu = _snapshotDevice ??= new(_view!.Device!, _budget, Dispatch, Wake, Fail, _extendedColor, SnapshotShadersReady);
        var surface = Allocate(info);
        try
        {
            using var texture = Texture(surface, info);
            using var frame = gpu.Offscreen(texture);
            bool pending;
            using (var session = gpu.BeginDraw(info, _text, _layoutOwner))
            {
                paint(session.Context);
                pending = ((MetalDrawingSession)session).HasPendingShader;
            }
            frame.Commit();
            return (surface, pending);
        }
        catch { surface.Dispose(); throw; }
    }

    private Surface? Next()
    {
        if (_pool.Count == 0 || _pool[0].Width != Info.PixelWidth || _pool[0].Height != Info.PixelHeight)
        {
            foreach (var old in _pool) old.Dispose();
            _pool.Clear();
            _cursor = 0;
            _device!.BodyBytes = 0;
            // DrawComposed checks the full reservation before entering the ring.
            for (int i = 0; i < 3; i++) _pool.Add(Allocate(Info));
            _device.BodyBytes = 3 * SurfaceBytes(Info);
        }
        for (int i = 0; i < _pool.Count; i++)
        {
            var next = _pool[_cursor];
            _cursor = (_cursor + 1) % _pool.Count;
            if (!next.InUse) return next;
        }
        // Core Animation may retain more than three frames during a burst.
        // Never overwrite an in-flight texture or grow the ring without bound.
        if (_pool.Count >= 6 || !_device!.CanReserveBody(_device.BodyBytes + SurfaceBytes(Info))) return null;
        var extra = Allocate(Info);
        _pool.Add(extra);
        _device.BodyBytes += SurfaceBytes(Info);
        return extra;
    }

    private void PublishBody(Surface surface)
    {
        if (_cover is null)
        {
            _cover = new CALayer { Opaque = true };
            _view!.Layer!.InsertSublayer(_cover, 0);
        }
        _cover.Frame = _view!.Layer!.Bounds;
        _cover.ContentsScale = (System.Runtime.InteropServices.NFloat)Info.ScaleX;
        _cover.SetValueForKey(surface, ContentsKey);
    }

    private void DropBody()
    {
        _cover?.RemoveFromSuperLayer();
        _cover?.Dispose();
        _cover = null;
        foreach (var s in _pool) s.Dispose();
        _pool.Clear();
        if (_device != null) _device.BodyBytes = 0;
        _snapshotDevice?.Dispose();
        _snapshotDevice = null;
        _remaining = 0;
    }

    private void DrawComposed(MetalDrawingFrame frame)
    {
        CATransaction.Begin();
        try
        {
            CATransaction.DisableActions = true;
            // The final layer can already be retired when this callback begins.
            // Restore the complete scene to the cover before switching to direct presentation.
            if (CompositionBlock() != null)
            {
                _composition?.ReleaseLayers();
                DropBody();
            }
            var active = _composition?.HasLayers == true || (_cover is not null && _remaining == 0);
            var surface = active ? Next() : null;
            if (active && surface is null) { Dispatch(Wake); return; }
            using var texture = surface is null ? null : Texture(surface, Info);
            frame.Output = texture;
            Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs());
            Frame?.Invoke(this, EventArgs.Empty);
            _session?.Dispose();
            if (surface is not null)
            {
                if (frame.Publication.CanSubmit)
                {
                    frame.Commit();
                    PublishBody(surface);
                }
                _remaining = _composition?.HasLayers == true ? 0 : 4;
            }
            else
            {
                // Re-present the last complete root even if no scene damage remains.
                if (!frame.Publication.CanSubmit && _device!.Root is { } root &&
                    root.Texture.Width == Info.PixelWidth && root.Texture.Height == Info.PixelHeight)
                {
                    frame.Replay = true;
                    _device.BeginDraw(Info, _text, _layoutOwner).Dispose();
                }
                if (frame.Publication.CanSubmit)
                {
                    frame.Commit();
                    if (_cover != null && --_remaining <= 0) DropBody();
                }
            }
            if (_cover is not null && _composition?.HasLayers != true) Dispatch(Wake);
        }
        finally { CATransaction.Commit(); }
    }
}
