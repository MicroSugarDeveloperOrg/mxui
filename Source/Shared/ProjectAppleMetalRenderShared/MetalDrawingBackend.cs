using System.Runtime.InteropServices;
using Metal;
using MetalKit;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering.Metal;

// Compiled separately against each Apple binding. The device belongs to MTKView.
internal sealed unsafe partial class MetalDrawingBackend : IDisposable
{
    internal sealed class Texture(IMTLTexture native, int width, int height, IMTLTexture? stencil = null, bool linear = false, bool coverage = false)
    {
        internal readonly IMTLTexture Native = native;
        internal readonly IMTLTexture? Stencil = stencil;
        internal readonly int Width = width, Height = height;
        internal readonly bool LinearColor = linear;
        internal readonly bool IsCoverage = coverage;
        // Capture while the native texture is live: retirement accounts bytes AFTER
        // disposing native references and must not message a released Metal object.
        internal readonly long Bytes = (long)width * height * (ColorBytesPerPixel(native.PixelFormat) + (stencil is null ? 0 : 1));
        internal bool Retired;
        internal MetalDrawingFrame? LastFrame;
    }
    internal sealed class Target(Texture texture, Rect bounds)
    {
        internal readonly Texture Texture = texture;
        internal readonly Rect Bounds = bounds;
    }
    internal const int Stride = 19, MaximumVertices = 8190;
    internal readonly float[] Vertices = new float[Stride * MaximumVertices];
    internal readonly float[] Uniforms = new float[342];
    internal int VertexCount;
    internal Texture? BatchTexture;
    internal Target? BatchMask, Root;
    internal bool Nearest;
    internal Texture White = null!;
    internal MetalDrawingSession? Active;
    internal MetalDrawingFrame? Frame;
    // One encoder frame at a time. Keep the optional target off the per-frame managed object.
    internal IMTLTexture? CompositionOutput;
    internal IMTLDevice Device { get; }
    internal IMTLCommandQueue Queue = null!;
    internal IMTLRenderPipelineState Drawing = null!, Presentation = null!, Stencil = null!, Filter = null!, Projection = null!;
    internal IMTLRenderPipelineState CoverageDrawing = null!, CoverageStencil = null!;
    internal IMTLDepthStencilState Keep = null!, NonZero = null!, EvenOdd = null!, TestWinding = null!, TestParity = null!;
    internal IMTLSamplerState Linear = null!, Point = null!;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly Action<Action> _dispatch;
    private readonly Action<Exception> _failure;
    private readonly MetalSubmissionSlots _slots;
    private readonly HashSet<Texture> _textures = new();
    private readonly List<Texture> _targetPool = new();
    private long _clock;
    private readonly TextureCache<DrawingImage, Texture> _images = new();
    private readonly TextureCache<(TextLayout Layout, Rect Region, double X, double Y, Media.Color? Foreground), Texture> _text = new();
    internal readonly DrawingStencilShapeCache StencilShapes = new();
    internal sealed class VertexBufferSlot
    {
        internal readonly List<(IMTLBuffer Buffer, nuint Capacity)> Entries = new();
        internal long Bytes;
    }
    internal readonly VertexBufferSlot[] Buffers = [new(), new()];
    private long _generation = -1;
    private double _textDpiX, _textDpiY;
    private bool _disposed;
    internal long MaximumTextureBytes { get; }
    /// <summary>Caches stay within <see cref="MaximumTextureBytes"/>. Layers scale with the surface: the 64 MB
    /// default holds eight full layers at 1080p, and larger surfaces need the same number.</summary>
    internal long TextureLimitBytes => Math.Max(MaximumTextureBytes, 8 * _surfaceBytes);
    private long _surfaceBytes;
    internal bool ExtendedColor { get; }
    private MTLPixelFormat TargetFormat => ExtendedColor ? MTLPixelFormat.RGBA16Float : MTLPixelFormat.BGRA8Unorm;
    private long _textureBytes;
    internal long BodyBytes { get; set; }
    internal long TextureBytes => _textureBytes + BodyBytes;
    internal bool CanReserveBody(long total) =>
        total <= TextureLimitBytes - _textureBytes - (_triangleDevice?.Bytes ?? 0);
    internal long SubmittedFrames { get; private set; }
    internal long DrawCalls, ImageUploads, TextUploads, TargetAllocations;

    internal MetalDrawingBackend(IMTLDevice device, long budget, Action<Action> dispatch, Action redraw, Action<Exception> failure, bool extendedColor = false, Action? shaderReady = null)
    {
        ExtendedColor = extendedColor;
        Device = device; MaximumTextureBytes = budget; _dispatch = dispatch; _failure = failure;
        _shaderRedraw = shaderReady ?? redraw;
        _slots = new(2, redraw);
        try
        {
            Queue = device.CreateCommandQueue() ?? throw new NotSupportedException("Metal command queue unavailable.");
            using var stream = typeof(MetalDrawingBackend).Assembly.GetManifestResourceStream("MicroSugar.Mxui.Rendering.Metal.Gpu2D.metal")!;
            using var reader = new StreamReader(stream);
            using var options = new MTLCompileOptions();
            // Kept for blend-layer pipelines, which are created on first use (see MetalDrawingBackend.BlendLayer.cs).
            var library = _library = device.CreateLibrary(reader.ReadToEnd(), options, out var error);
            if (library is null) { var message = error?.LocalizedDescription; error?.Dispose(); throw new NotSupportedException("Metal 2D shader compilation failed: " + message); }
            error?.Dispose();
            Drawing = Pipeline(library, "drawingVertex", "drawingFragment", true, true);
            Presentation = Pipeline(library, "drawingVertex", "drawingFragment", false, false);
            Stencil = Pipeline(library, "stencilVertex", "stencilFragment", false, true, true);
            CoverageDrawing = Pipeline(library, "drawingVertex", "coverageFragment", true, true, colorFormat: MTLPixelFormat.R8Unorm);
            CoverageStencil = Pipeline(library, "stencilVertex", "stencilFragment", false, true, true, colorFormat: MTLPixelFormat.R8Unorm);
            Filter = Pipeline(library, "filterVertex", "filterFragment", false, true);
            Projection = Pipeline(library, "filterVertex", "projectionFragment", false, true);
            Keep = Depth(MTLCompareFunction.Always, MTLStencilOperation.Keep, MTLStencilOperation.Keep, 255, 0);
            NonZero = Depth(MTLCompareFunction.Always, MTLStencilOperation.IncrementWrap, MTLStencilOperation.DecrementWrap, 255, 255);
            EvenOdd = Depth(MTLCompareFunction.Always, MTLStencilOperation.Invert, MTLStencilOperation.Invert, 1, 1);
            TestWinding = Depth(MTLCompareFunction.NotEqual, MTLStencilOperation.Keep, MTLStencilOperation.Keep, 255, 0);
            TestParity = Depth(MTLCompareFunction.NotEqual, MTLStencilOperation.Keep, MTLStencilOperation.Keep, 1, 0);
            Linear = Sampler(MTLSamplerMinMagFilter.Linear); Point = Sampler(MTLSamplerMinMagFilter.Nearest);
            White = CreateTexture(1, 1, [255, 255, 255, 255]);
        }
        catch { Dispose(); throw; }
    }
    internal void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Use Metal 2D on its owning UI thread.");
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
    private IMTLRenderPipelineState Pipeline(IMTLLibrary library, string vertex, string fragment, bool blend, bool stencil, bool noColor = false, MTLBlendFactor source = MTLBlendFactor.One, MTLBlendFactor destination = MTLBlendFactor.OneMinusSourceAlpha, MTLPixelFormat? colorFormat = null)
    {
        using var v = library.CreateFunction(vertex); using var f = library.CreateFunction(fragment) ?? throw new NotSupportedException($"Missing Metal fragment {fragment}.");
        using var d = new MTLRenderPipelineDescriptor { VertexFunction = v, FragmentFunction = f,
            StencilAttachmentPixelFormat = stencil ? MTLPixelFormat.Stencil8 : MTLPixelFormat.Invalid };
        using var c = d.ColorAttachments[0]; c.PixelFormat = colorFormat ?? TargetFormat; c.BlendingEnabled = blend;
        c.SourceRgbBlendFactor = c.SourceAlphaBlendFactor = source;
        c.DestinationRgbBlendFactor = c.DestinationAlphaBlendFactor = destination;
        c.RgbBlendOperation = c.AlphaBlendOperation = MTLBlendOperation.Add;
        if (noColor) c.WriteMask = MTLColorWriteMask.None;
        var result = Device.CreateRenderPipelineState(d, out var error);
        if (result is null) { var message = error?.LocalizedDescription; error?.Dispose(); throw new NotSupportedException("Metal pipeline unavailable: " + message); }
        error?.Dispose(); return result;
    }
    private IMTLDepthStencilState Depth(MTLCompareFunction compare, MTLStencilOperation front, MTLStencilOperation back, uint read, uint write)
    {
        using var a = new MTLStencilDescriptor { StencilCompareFunction = compare, DepthStencilPassOperation = front, ReadMask = read, WriteMask = write };
        using var b = new MTLStencilDescriptor { StencilCompareFunction = compare, DepthStencilPassOperation = back, ReadMask = read, WriteMask = write };
        using var d = new MTLDepthStencilDescriptor { DepthCompareFunction = MTLCompareFunction.Always, DepthWriteEnabled = false, FrontFaceStencil = a, BackFaceStencil = b };
        return Device.CreateDepthStencilState(d) ?? throw new NotSupportedException("Metal stencil state unavailable.");
    }
    private IMTLSamplerState Sampler(MTLSamplerMinMagFilter filter)
    {
        using var d = new MTLSamplerDescriptor { MinFilter = filter, MagFilter = filter, SAddressMode = MTLSamplerAddressMode.ClampToEdge, TAddressMode = MTLSamplerAddressMode.ClampToEdge };
        return Device.CreateSamplerState(d) ?? throw new NotSupportedException("Metal sampler unavailable.");
    }
    private static int ColorBytesPerPixel(MTLPixelFormat format) => format switch
    {
        MTLPixelFormat.R8Unorm => 1,
        MTLPixelFormat.RGBA16Float => 8,
        _ => 4
    };

    internal Texture UploadEffect(int width, int height, byte[] rgba)
    {
        fixed (byte* data = rgba)
            return CreateTexture(width, height, premultipliedPixels: (nint)data);
    }

    private Texture CreateTexture(int width, int height, byte[]? pixels = null, MTLPixelFormat? targetFormat = null,
        nint premultipliedPixels = 0)
    {
        if (width <= 0 || height <= 0 || width > 16384 || height > 16384) throw new NotSupportedException("Metal 2D texture dimension limit exceeded.");
        var target = targetFormat.HasValue;
        var format = targetFormat ?? MTLPixelFormat.RGBA8Unorm;
        var bytes = checked((long)width * height * (ColorBytesPerPixel(format) + (target ? 1 : 0)));
        while (TextureBytes + (_triangleDevice?.Bytes ?? 0) + bytes > MaximumTextureBytes && (_targetPool.Count != 0 || _text.Count != 0 || _images.Count != 0))
        {
            if (_targetPool.Count != 0) { var pooled = _targetPool[0]; _targetPool.RemoveAt(0); ReleaseTexture(pooled); }
            else if (_text.Oldest < _images.Oldest) Evict(_text); else Evict(_images);
        }
        if (TextureBytes + (_triangleDevice?.Bytes ?? 0) + bytes > TextureLimitBytes) throw new InvalidOperationException("Metal texture budget exceeded, including in-flight resources.");
        using var d = MTLTextureDescriptor.CreateTexture2DDescriptor(format, (nuint)width, (nuint)height, false);
        d.Usage = target ? MTLTextureUsage.RenderTarget | MTLTextureUsage.ShaderRead : MTLTextureUsage.ShaderRead;
#if MXUI_METAL_IOS
        d.StorageMode = target ? MTLStorageMode.Private : MTLStorageMode.Shared;
#else
        d.StorageMode = target ? MTLStorageMode.Private : Device.HasUnifiedMemory ? MTLStorageMode.Shared : MTLStorageMode.Managed;
#endif
        IMTLTexture? native = null, stencil = null;
        try
        {
            native = Device.CreateTexture(d) ?? throw new InvalidOperationException("Metal texture allocation failed.");
            if (premultipliedPixels != 0)
                native.ReplaceRegion(MTLRegion.Create2D(0, 0, width, height), 0, premultipliedPixels, (nuint)(width * 4));
            else if (pixels is not null)
            {
                var premultiplied = MetalPixelUpload.Premultiply(pixels);
                fixed (byte* p = premultiplied) native.ReplaceRegion(MTLRegion.Create2D(0, 0, width, height), 0, (nint)p, (nuint)(width * 4));
            }
            if (target)
            {
                d.PixelFormat = MTLPixelFormat.Stencil8; d.Usage = MTLTextureUsage.RenderTarget;
                stencil = Device.CreateTexture(d) ?? throw new InvalidOperationException("Metal stencil allocation failed.");
            }
            var texture = new Texture(native, width, height, stencil, targetFormat == MTLPixelFormat.RGBA16Float, targetFormat == MTLPixelFormat.R8Unorm);
            _textures.Add(texture); _textureBytes += bytes; return texture;
        }
        catch { native?.Dispose(); stencil?.Dispose(); throw; }
    }
    internal Target CreateTarget(Rect bounds, bool coverage = false)
    {
        var width = checked((int)bounds.Width); var height = checked((int)bounds.Height);
        var index = _targetPool.FindIndex(t => t.Width == width && t.Height == height && t.IsCoverage == coverage);
        if (index >= 0) { var reused = _targetPool[index]; _targetPool.RemoveAt(index); return new(reused, bounds); }
        var format = coverage ? MTLPixelFormat.R8Unorm : TargetFormat;
        var texture = CreateTexture(width, height, targetFormat: format); TargetAllocations++; return new(texture, bounds);
    }
    internal void ReleaseTarget(Target? target)
    {
        if (target is null || target.Texture.Retired || _targetPool.Contains(target.Texture)) return;
        // All reads/writes use a single tracked Metal queue. Reusing GPU-only
        // targets after encoding their last read is safe even before completion;
        // CPU-written vertex buffers require the stricter submission slot lease.
        if (_targetPool.Count < 32) _targetPool.Add(target.Texture); else ReleaseTexture(target.Texture);
    }
    internal void ReleaseTexture(Texture texture)
    {
        if (texture.Retired || !_textures.Contains(texture)) return; texture.Retired = true;
        if (Frame is { } frame && frame.Used.Contains(texture)) frame.Retired.Add(texture);
        else RetireAfterPreviousFrame(texture);
    }
    internal void RetireAfterPreviousFrame(Texture texture)
    {
        if (texture.LastFrame is { Completed: false } previous) previous.Retired.Add(texture);
        else Destroy(texture);
    }
    private void Destroy(Texture texture)
    {
        if (!_textures.Remove(texture)) return;
        texture.Native.Dispose(); texture.Stencil?.Dispose(); texture.LastFrame = null; _textureBytes -= texture.Bytes;
    }
    private void Evict<TKey>(TextureCache<TKey, Texture> cache) where TKey : notnull
    { var victim = cache.TakeOldest(); ReleaseTexture(victim); BatchTexture = null; }
    internal Texture Image(DrawingImage image)
    {
        if (_images.TryGetValue(image, ref _clock, out var texture)) return texture;
        Active!.Flush(); if (_images.Count >= 128) Evict(_images);
        texture = CreateTexture(image.PixelWidth, image.PixelHeight, image.PixelsForReadOnlyUse); _images.Add(image, texture, ++_clock); ImageUploads++; return texture;
    }
    internal Texture Glyphs(TextLayout layout, Rect region, double x, double y, DrawingGlyphStrokeRasterizer rasterizer, Media.Color? foreground, object owner, long generation)
    {
        var key = (layout, region, x, y, foreground);
        if (_text.TryGetValue(key, ref _clock, out var texture)) return texture;
        // Retired layouts are pruned once at frame start. The cache key already
        // separates raster scales, and the entry and texture byte caps bound both.
        Active!.Flush(); if (_text.Count >= 256) Evict(_text);
        using var tile = AppleMetalGlyphRasterizer.RasterizeNativeTile(layout, region, x, y, owner, generation, foreground);
        if (tile is not null)
            texture = CreateTexture(checked((int)tile.Width), checked((int)tile.Height), premultipliedPixels: tile.Data);
        else
        {
            var image = rasterizer.Rasterize(layout, region, x, y, foreground, owner, generation);
            texture = CreateTexture(image.PixelWidth, image.PixelHeight, image.PixelsForReadOnlyUse);
        }
        _text.Add(key, texture, ++_clock);
        TextUploads++;
        return texture;
    }
    internal MetalDrawingFrame? Acquire(MTKView view)
    {
        Check(); if (Frame is not null) throw new InvalidOperationException("Metal frames cannot be nested.");
        DrainGpuInterop();
        var lease = _slots.TryAcquire(); if (lease is null) return null;
        CoreAnimation.ICAMetalDrawable? drawable = null;
        try
        {
            drawable = view.CurrentDrawable;
            if (drawable is null) { lease.Dispose(); return null; }
            return Frame = new(this, lease, drawable);
        }
        catch { drawable?.Dispose(); lease.Dispose(); throw; }
    }
    internal IDrawingSession BeginDraw(RenderSurfaceInfo info, IDrawingGlyphRasterizer text, object owner)
    {
        Check(); if (Frame is null) throw new InvalidOperationException("Begin inside a Metal frame.");
        Frame.Publication.BeginSession();
        if (_generation != info.Generation || _textDpiX != info.ScaleX || _textDpiY != info.ScaleY)
        { foreach (var t in _text.Values) ReleaseTexture(t); _text.Clear(); _generation = info.Generation; }
        _textDpiX = info.ScaleX; _textDpiY = info.ScaleY;
        foreach (var old in _text.Keys.Where(k => DrawingGlyphStrokeRasterizer.IsRetired(k.Layout)).ToArray())
        { var retired = _text[old]; _text.Remove(old); ReleaseTexture(retired); }
        _surfaceBytes = checked((long)info.PixelWidth * info.PixelHeight * (ExtendedColor ? 9 : 5));
        if (Root is null || Root.Texture.Width != info.PixelWidth || Root.Texture.Height != info.PixelHeight)
        { ReleaseTarget(Root); Root = null; Root = CreateTarget(new(0, 0, info.PixelWidth, info.PixelHeight)); }
        VertexCount = 0; BatchTexture = null; BatchMask = null; Nearest = false; Array.Clear(Uniforms);
        return Active = new(this, info, text, owner);
    }
    internal MetalDrawingFrame Offscreen(IMTLTexture texture)
    {
        Check();
        if (Frame != null) throw new InvalidOperationException("Nested layer capture.");
        var slot = _slots.TryAcquire() ?? throw new InvalidOperationException("No layer slot.");
        try { return Frame = new(this, slot, null) { Output = texture }; }
        catch { slot.Dispose(); throw; }
    }

    internal void Submit(MetalDrawingFrame frame)
    {
        if (frame.Output != null)
        {
            frame.Command.Commit();
            frame.Command.WaitUntilCompleted();
            if (frame.Command.Status == MTLCommandBufferStatus.Error) throw new InvalidOperationException(frame.Command.Error?.LocalizedDescription);
            frame.Completed = true;
            foreach (var texture in frame.Retired) Destroy(texture);
            frame.Used.Clear(); frame.Retired.Clear(); frame.Lease.Dispose();
            SubmittedFrames++;
            return;
        }
        foreach (var texture in frame.Used) texture.LastFrame = frame;
        frame.Command.AddCompletedHandler(command =>
        {
            var message = command.Status == MTLCommandBufferStatus.Error ? command.Error?.LocalizedDescription ?? "Unknown command failure" : null;
            _dispatch(() =>
            {
                frame.Completed = true;
                // Cached textures must not retain a completed frame/drawable.
                foreach (var texture in frame.Used) if (ReferenceEquals(texture.LastFrame, frame)) texture.LastFrame = null;
                if (!_disposed) foreach (var texture in frame.Retired) Destroy(texture);
                frame.Used.Clear(); frame.Retired.Clear(); frame.Lease.Dispose();
                if (!_disposed && message is not null) _failure(new InvalidOperationException("Metal GPU command failed: " + message));
            });
        });
        frame.Command.PresentDrawable(frame.Drawable!); frame.Command.Commit(); SubmittedFrames++;
    }
    internal void Discard(MetalDrawingFrame frame)
    {
        foreach (var texture in frame.Retired) RetireAfterPreviousFrame(texture);
        frame.Used.Clear(); frame.Retired.Clear(); frame.Lease.Dispose();
    }
    public void Dispose()
    {
        if (_disposed) return;
        if (Frame is not null) throw new InvalidOperationException("Retire interop after the native frame has been submitted or discarded.");
        DisposeShaders();
        _interop.Dispose();
        _triangleDevice?.Dispose();
        _slots.Dispose();
        foreach (var texture in _textures.ToArray()) Destroy(texture);
        foreach (var slot in Buffers)
        {
            foreach (var entry in slot.Entries) entry.Buffer.Dispose();
            slot.Entries.Clear();
        }
        foreach (var resource in new IDisposable?[] { Drawing, Presentation, Stencil, CoverageDrawing, CoverageStencil, Filter, Projection, Keep, NonZero, EvenOdd, TestWinding, TestParity, Linear, Point, Queue }) resource?.Dispose();
        foreach (var pipeline in _blendPipelines.Values) pipeline.Dispose(); _blendPipelines.Clear(); _library?.Dispose(); _library = null;
        _images.Clear(); _text.Clear(); StencilShapes.Clear(); _targetPool.Clear(); Root = null; _disposed = true;
    }
}
