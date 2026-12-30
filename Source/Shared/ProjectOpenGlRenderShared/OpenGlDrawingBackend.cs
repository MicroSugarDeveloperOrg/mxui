using System.Runtime.InteropServices;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering.Composition;
#if MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif
/// <summary>Optional desktop OpenGL 3.3 / OpenGL ES 3 GPU 2D, compiled into
/// separate assemblies. Borrows a current context and the
/// host's presentation framebuffer; owns its programs, caches and offscreen frame.
/// No native toolkit, 3D renderer, window, swap, timer or full-frame CPU readback.</summary>
public sealed unsafe partial class OpenGlDrawingBackend : IGlDrawingBackend
{
    internal sealed class Texture(uint handle, int width, int height, int bytesPerPixel = 4)
    {
        internal readonly uint Handle = handle;
        internal readonly int Width = width, Height = height;
        internal long Bytes => (long)Width * Height * bytesPerPixel;
    }
    internal sealed class Target(Texture texture, uint framebuffer, uint stencil, Rect bounds)
    {
        internal readonly Texture Texture = texture;
        internal readonly uint Framebuffer = framebuffer, Stencil = stencil;
        internal readonly Rect Bounds = bounds;
    }
    private readonly int _thread = Environment.CurrentManagedThreadId;
    internal readonly GlApi Gl;
    internal const int Stride = 19, MaximumVertices = 8190;
    internal readonly float[] Vertices = new float[Stride * MaximumVertices];
    internal readonly DrawingStencilShapeCache StencilShapes = new();
    internal int VertexCount;
    internal Texture? BatchTexture;
    internal bool BatchGradient;
    internal Target? BatchMask, Root;
    internal Texture White = null!;
    internal uint Program, GradientProgram, Vao, Buffer, StencilProgram, StencilVao, StencilBuffer, FilterVao, FilterBuffer, ProjectionProgram, ProjectionVao, ProjectionBuffer;
    internal int StencilResolutionLocation, StencilOriginLocation;
    internal readonly Dictionary<string, int> Uniforms = new(), GradientUniforms = new(), ProjectionUniforms = new();
    // Blur, color matrix, color table.
    private readonly (uint Program, Dictionary<string, int> Uniforms)[] _filters = new (uint, Dictionary<string, int>)[3];
    private readonly HashSet<Texture> _textures = new();
    private long _clock;
    private readonly TextureCache<DrawingImage, Texture> _images = new();
    private readonly TextureCache<(TextLayout Layout, Rect Region, double X, double Y, Color? Foreground), Texture> _text = new();
    private long _generation = -1;
    private double _textDpiX, _textDpiY;
    private bool _disposed, _abandoned;
    internal OpenGlDrawingSession? Active;
    public string Renderer { get; }
    public string BackendName => Gl.IsEs ? "Native OpenGL ES 3 GPU 2D" : "Native OpenGL 3.3 GPU 2D";
    public long MaximumTextureBytes { get; }
    /// <summary>Caches stay within <see cref="MaximumTextureBytes"/>. Layers scale with the surface: the 64 MB
    /// default holds eight full layers at 1080p, and larger surfaces need the same number.</summary>
    internal long TextureLimitBytes => Math.Max(MaximumTextureBytes, 8 * _surfaceBytes);
    private long _surfaceBytes;
    public long TextureBytes { get; private set; }
    public int TextureCount => _textures.Count;
    public long SubmittedFrames { get; internal set; }
    public long DrawCalls { get; internal set; }
    public long ImageUploads { get; private set; }
    public long TextUploads { get; private set; }
    public long TargetAllocations { get; private set; }
    public GpuColorSpace WorkingColorSpace { get; }
    internal bool Hdr => WorkingColorSpace == GpuColorSpace.ExtendedLinearSrgb;
    private readonly int _maximumTextureSize;
    public OpenGlDrawingBackend(Func<string, nint>? getProcAddress = null, long maximumTextureBytes = 64 * 1024 * 1024)
        : this(getProcAddress, maximumTextureBytes, GpuColorSpace.Srgb) { }
    public OpenGlDrawingBackend(Func<string, nint>? getProcAddress, long maximumTextureBytes, GpuColorSpace workingColorSpace)
    {
        if (maximumTextureBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumTextureBytes));
        if (workingColorSpace is not (GpuColorSpace.Srgb or GpuColorSpace.ExtendedLinearSrgb)) throw new NotSupportedException("GL 2D supports sRGB or explicit FP16 scRGB.");
        WorkingColorSpace = workingColorSpace; MaximumTextureBytes = maximumTextureBytes; Gl = new(getProcAddress);
        GlBorrowedState? borrowed = null;
        try
        {
            Renderer = Marshal.PtrToStringAnsi(Gl.GetString(0x1f01)) ?? "";
            var version = Marshal.PtrToStringAnsi(Gl.GetString(0x1f02)) ?? "";
#if MXUI_GLES
            var token = version.StartsWith("OpenGL ES ", StringComparison.Ordinal) ? version[10..].Split(' ')[0] : "";
            if (!Version.TryParse(token, out var parsed) || parsed < new Version(3, 0))
                throw new NotSupportedException("A current OpenGL ES 3.0 context is required: " + version);
#else
            if (!Version.TryParse(version.Split(' ')[0], out var parsed) || parsed < new Version(3, 3))
                throw new NotSupportedException("A current desktop OpenGL 3.3 context is required: " + version);
#endif
            if (Renderer.Length == 0 || new[] { "GDI Generic", "llvmpipe", "softpipe", "SwiftShader" }.Any(x => Renderer.Contains(x, StringComparison.OrdinalIgnoreCase)))
                throw new NotSupportedException("Hardware OpenGL 2D is unavailable: " + Renderer);
            _maximumTextureSize = Gl.Integer(0x0d33); borrowed = new(Gl);
            Program = Gl.Program(GlShaders.Vertex, GlShaders.Fragment);
            GradientProgram = Gl.Program(GlShaders.Vertex, GlShaders.GradientFragment);
            if (Hdr && Gl.IsEs && !(Marshal.PtrToStringAnsi(Gl.GetString(0x1f03)) ?? "").Split(' ').Contains("GL_EXT_color_buffer_float"))
                throw new NotSupportedException("HDR GLES requires GL_EXT_color_buffer_float.");
            StencilProgram = Gl.Program(GlShaders.StencilVertex, GlShaders.StencilFragment);
            StencilResolutionLocation = Gl.Location(StencilProgram, "resolution");
            StencilOriginLocation = Gl.Location(StencilProgram, "origin");
            string[] shared = ["linearOutput", "resolution", "origin", "mask", "hasMask", "maskBounds"];
            foreach (var name in shared.Append("image")) Uniforms[name] = Gl.Location(Program, name);
            foreach (var name in shared.Concat(["gradientKind", "stopCount", "axis", "radial", "stops[0]", "offsets[0]"]))
                GradientUniforms[name] = Gl.Location(GradientProgram, name);
            CreateVertices(out Vao, out Buffer, [2, 2, 4, 4, 2, 4, 1], Stride);
            CreateVertices(out StencilVao, out StencilBuffer, [2], 2);
            White = CreateTexture(1, 1, [255, 255, 255, 255]); Gl.CheckError();
        }
        catch
        {
            // Restore while the function library is still alive, including partial initialization.
            var state = borrowed; borrowed = null;
            try { state?.Restore(); }
            finally { Release(false); }
            throw;
        }
        finally { borrowed?.Restore(); }
    }
    internal void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Use OpenGL on its owning context thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(OpenGlDrawingBackend));
    }
    private void CreateVertices(out uint vao, out uint buffer, int[] attributes, int stride)
    {
        uint v = 0, b = 0;
        try
        {
            Gl.GenVertexArrays(1, &v); Gl.GenBuffers(1, &b);
            if (v == 0 || b == 0) throw new InvalidOperationException("OpenGL vertex allocation failed.");
            Gl.BindVertexArray(v); Gl.BindBuffer(0x8892, b);
            var offset = 0;
            for (uint index = 0; index < attributes.Length; index++)
            {
                Gl.EnableVertexAttribArray(index); Gl.VertexAttribPointer(index, attributes[index], 0x1406, 0, stride * sizeof(float), (void*)(offset * sizeof(float)));
                offset += attributes[index];
            }
            vao = v; buffer = b;
        }
        catch { if (v != 0) Gl.DeleteVertexArrays(1, &v); if (b != 0) Gl.DeleteBuffers(1, &b); throw; }
    }
    internal Texture CreateTexture(int width, int height, byte[]? pixels = null)
    {
        if (width <= 0 || height <= 0 || width > _maximumTextureSize || height > _maximumTextureSize)
            throw new NotSupportedException("OpenGL texture dimension limit exceeded.");
        var half = Hdr && pixels is null;
        var bytes = checked((long)width * height * (half ? 8 : 4));
        // Eviction never happens behind an unflushed batch.
        if (TextureBytes + _triangleDepthBytes + bytes > MaximumTextureBytes) Active?.TrimTargetPool();
        while (TextureBytes + _triangleDepthBytes + bytes > MaximumTextureBytes && (_images.Count != 0 || _text.Count != 0))
        {
            if (_text.Oldest < _images.Oldest) Evict(_text); else Evict(_images);
        }
        if (TextureBytes + _triangleDepthBytes + bytes > TextureLimitBytes) throw new InvalidOperationException("OpenGL RGBA texture budget exceeded.");
        uint handle = 0; Gl.GenTextures(1, &handle);
        if (handle == 0) throw new InvalidOperationException("OpenGL texture allocation failed.");
        try
        {
            Gl.ActiveTexture(0x84c0); Gl.BindTexture(0x0de1, handle);
            Gl.TexParameteri(0x0de1, 0x2801, 0x2601); Gl.TexParameteri(0x0de1, 0x2800, 0x2601);
            Gl.TexParameteri(0x0de1, 0x2802, 0x812f); Gl.TexParameteri(0x0de1, 0x2803, 0x812f);
            Gl.BindBuffer(0x88ec, 0); Gl.PixelStorei(0x0cf5, 1);
            Gl.PixelStorei(0x0cf2, 0); Gl.PixelStorei(0x0cf3, 0); Gl.PixelStorei(0x0cf4, 0);
            fixed (byte* p = pixels) Gl.TexImage2D(0x0de1, 0, half ? 0x881a : 0x8058, width, height, 0, 0x1908, half ? 0x140bu : 0x1401u, p);
            Gl.CheckError();
            var texture = new Texture(handle, width, height, half ? 8 : 4); _textures.Add(texture); TextureBytes += bytes; BatchTexture = null;
            return texture;
        }
        catch { Gl.DeleteTextures(1, &handle); throw; }
    }
    internal Target CreateTarget(Rect bounds, bool withStencil = true)
    {
        var texture = CreateTexture(checked((int)bounds.Width), checked((int)bounds.Height)); uint framebuffer = 0, stencil = 0;
        try
        {
            Gl.GenFramebuffers(1, &framebuffer); Gl.BindFramebuffer(0x8d40, framebuffer);
            Gl.FramebufferTexture2D(0x8d40, 0x8ce0, 0x0de1, texture.Handle, 0);
            if (withStencil)
            {
                Gl.GenRenderbuffers(1, &stencil); Gl.BindRenderbuffer(0x8d41, stencil);
                Gl.RenderbufferStorage(0x8d41, 0x8d48, texture.Width, texture.Height);
                Gl.FramebufferRenderbuffer(0x8d40, 0x8d20, 0x8d41, stencil);
            }
            if (framebuffer == 0 || (withStencil && stencil == 0) || Gl.CheckFramebufferStatus(0x8d40) != 0x8cd5)
                throw new InvalidOperationException("OpenGL framebuffer is incomplete.");
            Gl.CheckError(); TargetAllocations++; return new(texture, framebuffer, stencil, bounds);
        }
        catch
        {
            if (framebuffer != 0) Gl.DeleteFramebuffers(1, &framebuffer);
            if (stencil != 0) Gl.DeleteRenderbuffers(1, &stencil); ReleaseTexture(texture); throw;
        }
    }
    internal void ReleaseTexture(Texture texture)
    {
        if (!_textures.Remove(texture)) return;
        if (!_abandoned) { var handle = texture.Handle; Gl.DeleteTextures(1, &handle); }
        TextureBytes -= texture.Bytes;
    }
    internal void ReleaseTarget(Target? target)
    {
        if (target is null) return;
        if (!_abandoned)
        {
            var framebuffer = target.Framebuffer; var stencil = target.Stencil;
            Gl.DeleteFramebuffers(1, &framebuffer);
            if (stencil != 0) Gl.DeleteRenderbuffers(1, &stencil);
        }
        ReleaseTexture(target.Texture);
    }
    private void Evict<TKey>(TextureCache<TKey, Texture> cache) where TKey : notnull
    {
        var victim = cache.TakeOldest(); ReleaseTexture(victim); BatchTexture = null;
    }
    internal Texture Image(DrawingImage image)
    {
        if (_images.TryGetValue(image, ref _clock, out var texture)) return texture;
        Active!.Flush();
        if (_images.Count >= 128) Evict(_images);
        texture = CreateTexture(image.PixelWidth, image.PixelHeight, image.PixelsForReadOnlyUse); _images.Add(image, texture, ++_clock); ImageUploads++; return texture;
    }
    internal Texture Glyphs(TextLayout layout, Rect region, double scaleX, double scaleY,
        DrawingGlyphStrokeRasterizer rasterizer, object owner, long generation,
        IOpenGlColorTextRasterizer? colorRasterizer, Color? foreground, out bool hasColorInk)
    {
        var maskKey = (layout, region, scaleX, scaleY, (Color?)null);
        var colorKey = (layout, region, scaleX, scaleY, foreground);
        if (colorRasterizer is not null && _text.TryGetValue(maskKey, ref _clock, out var mask))
        {
            hasColorInk = false;
            return mask;
        }
        hasColorInk = foreground.HasValue;
        if (_text.TryGetValue(colorKey, ref _clock, out var texture)) return texture;
        if (_text.Keys.Any(k => DrawingGlyphStrokeRasterizer.IsRetired(k.Layout) || ReferenceEquals(k.Layout, layout) && (k.X != scaleX || k.Y != scaleY)))
        {
            Active!.Flush();
            foreach (var old in _text.Keys.Where(k => DrawingGlyphStrokeRasterizer.IsRetired(k.Layout) || ReferenceEquals(k.Layout, layout) && (k.X != scaleX || k.Y != scaleY)).ToArray())
            { var retired = _text[old]; _text.Remove(old); ReleaseTexture(retired); }
            BatchTexture = null;
        }
        Active!.Flush();
        if (_text.Count >= 256) Evict(_text);
        var image = colorRasterizer is null
            ? rasterizer.Rasterize(layout, region, scaleX, scaleY, foreground, owner, generation)
            : colorRasterizer.RasterizeTile(layout, region, scaleX, scaleY, owner, generation, foreground!.Value, out hasColorInk);
        texture = CreateTexture(image.PixelWidth, image.PixelHeight, image.PixelsForReadOnlyUse);
        _text.Add(hasColorInk ? colorKey : maskKey, texture, ++_clock);
        TextUploads++;
        return texture;
    }
    public IDrawingSession BeginDraw(RenderSurfaceInfo info, IOpenGlTextRasterizer text, object layoutOwner, Action? onDisposed = null)
        => BeginDrawCore(info, text, layoutOwner, onDisposed);
    IAbortableDrawingSession IGlDrawingBackend.BeginDraw(RenderSurfaceInfo info, IDrawingGlyphRasterizer text, object layoutOwner)
        => BeginDrawCore(info, text, layoutOwner, null);
    private IAbortableDrawingSession BeginDrawCore(RenderSurfaceInfo info, IDrawingGlyphRasterizer text, object layoutOwner, Action? onDisposed)
    {
        Check(); ArgumentNullException.ThrowIfNull(info); ArgumentNullException.ThrowIfNull(text); ArgumentNullException.ThrowIfNull(layoutOwner);
        if (Active is not null) throw new InvalidOperationException("OpenGL drawing sessions cannot be nested.");
        if (info.PixelWidth <= 0 || info.PixelHeight <= 0) throw new InvalidOperationException("The drawing surface is empty.");
        var borrowed = new GlBorrowedState(Gl);
        try
        {
            if (_generation != info.Generation || _textDpiX != info.ScaleX || _textDpiY != info.ScaleY)
            {
                foreach (var texture in _text.Values) ReleaseTexture(texture); _text.Clear(); _generation = info.Generation;
            }
            _textDpiX = info.ScaleX; _textDpiY = info.ScaleY;
            foreach (var old in _text.Keys.Where(k => DrawingGlyphStrokeRasterizer.IsRetired(k.Layout)).ToArray())
            { var retired = _text[old]; _text.Remove(old); ReleaseTexture(retired); }
            _surfaceBytes = checked((long)info.PixelWidth * info.PixelHeight * (Hdr ? 8 : 4));
            if (Root is null || Root.Texture.Width != info.PixelWidth || Root.Texture.Height != info.PixelHeight)
            { ReleaseTarget(Root); Root = null; Root = CreateTarget(new(0, 0, info.PixelWidth, info.PixelHeight)); }
            DrainTriangleTargets();
            VertexCount = 0; BatchTexture = null; BatchMask = null;
            return Active = new(this, info, text, layoutOwner, borrowed, onDisposed);
        }
        catch { borrowed.Restore(); throw; }
    }
    /// <summary>Discard references after context loss without deleting obsolete-generation GL handles.</summary>
    public void Abandon()
    {
        if (_disposed) return; Check(); _abandoned = true;
        try { Active?.Abandon(); }
        finally { Active = null; VertexCount = 0; BatchTexture = null; BatchMask = null; Release(true); }
    }
    public void Dispose() { if (_disposed) return; Check(); if (Active is not null) throw new InvalidOperationException("End the drawing session before disposing its device."); Release(false); }
    private void Release(bool abandoned)
    {
        _abandoned |= abandoned;
        ReleaseTriangles(_abandoned);
        if (!_abandoned)
        {
            if (_pendingShaders is not null)
                foreach (var handle in _pendingShaders.Values) Gl.DeleteProgram(handle);
            if (_shaders is not null)
                foreach (var program in _shaders.Values)
                    if (program is not null) Gl.DeleteProgram(program.Handle);
            ReleaseTarget(Root);
            foreach (var texture in _textures.ToArray()) ReleaseTexture(texture);
            foreach (var handle in _filters.Select(x => x.Program).Concat([Program, GradientProgram, StencilProgram, ProjectionProgram])) if (handle != 0) Gl.DeleteProgram(handle);
            foreach (var value in new[] { Buffer, StencilBuffer, FilterBuffer, ProjectionBuffer }) { var handle = value; if (handle != 0) Gl.DeleteBuffers(1, &handle); }
            foreach (var value in new[] { Vao, StencilVao, FilterVao, ProjectionVao }) { var handle = value; if (handle != 0) Gl.DeleteVertexArrays(1, &handle); }
        }
        _textures.Clear(); _images.Clear(); _text.Clear(); Root = null; TextureBytes = 0;
        Gl.Dispose(); _disposed = true;
    }
    internal void EnsureProjection()
    {
        if (ProjectionProgram != 0) return;
        ProjectionProgram = Gl.Program(GlShaders.ProjectionVertex, GlShaders.ProjectionFragment);
        foreach (var name in new[] { "resolution", "origin", "image", "row0", "row1", "row2", "forwardW", "source" }) ProjectionUniforms[name] = Gl.Location(ProjectionProgram, name);
        CreateVertices(out ProjectionVao, out ProjectionBuffer, [2], 2);
    }
    /// <summary>The program for a blur or shadow without values, for a color matrix of 20 values or for a color table.</summary>
    internal (uint Program, Dictionary<string, int> Uniforms) Filter(int values)
    {
        ref var filter = ref _filters[values == 0 ? 0 : values == 20 ? 1 : 2];
        if (filter.Program == 0)
        {
            var program = Gl.Program(GlShaders.FilterVertex, values == 0 ? GlShaders.BlurFragment : values == 20 ? GlShaders.ColorMatrixFragment : GlShaders.ColorTableFragment);
            string[] names = values == 0 ? ["image", "stepSize", "offset", "sigma", "tint", "shadow"] : ["image", "conversion", values == 20 ? "rows[0]" : "lut[0]"];
            filter = (program, names.ToDictionary(name => name, name => Gl.Location(program, name)));
        }
        EnsureFilterVertices();
        return filter;
    }

    internal void EnsureFilterVertices()
    {
        if (FilterVao != 0) return;
        CreateVertices(out FilterVao, out FilterBuffer, [2], 2);
        Gl.BindVertexArray(FilterVao); Gl.BindBuffer(0x8892, FilterBuffer);
        float[] vertices = [-1, -1, 1, -1, -1, 1, -1, 1, 1, -1, 1, 1];
        fixed (float* p = vertices) Gl.BufferData(0x8892, vertices.Length * sizeof(float), p, 0x88e4);
    }
}
