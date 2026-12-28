using TerraFX.Interop.Windows;
using TerraFX.Interop.DirectX;
using MicroSugar.Mxui.Rendering.Direct3D11;
using static TerraFX.Interop.DirectX.DirectX;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct2D;

// Owns native COM references, without WinRT projections or WindowsAppSDK.
internal sealed unsafe partial class D2DDevice : IDisposable
{
    internal ID2D1Device* Native;
    internal ID2D1Factory* Factory;
    internal IDWriteFactory3* TextFactory;
    private DirectWriteFonts? _fonts;
    internal DirectWriteFonts Fonts => _fonts ??= new(this);
    internal readonly int Thread = Environment.CurrentManagedThreadId;
    internal D2DDevice(Direct3D11Device device, bool extendedColor = false)
    {
        ExtendedColor = extendedColor;
        using var timing=RenderPerformanceDiagnostics.Begin("D2D.Device.Create",nameof(D2DDevice));
        nint dxgi = 0;
        try
        {
            dxgi = QI(device.Device, new("54ec77fa-1377-44e6-8c32-88fd5f44c84c"));
            ID2D1Device* native = null;
            HR(D2D1CreateDevice((IDXGIDevice*)dxgi, null, &native)); Native = native;
            ID2D1Factory* factory = null; Native->GetFactory(&factory); Factory = factory;
            var id = new Guid("9a1b41c3-d3bb-466a-87fc-fe67556a3b65");
            IUnknown* write = null;
            HR(DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_ISOLATED, &id, &write));
            TextFactory = (IDWriteFactory3*)write;
        }
        catch { Dispose(); throw; }
        finally { Release(ref dxgi); }
    }
    internal void Check()
    {
        CheckThread();
        if (Native == null) throw new ObjectDisposedException(nameof(D2DDevice));
    }
    internal void CheckThread()
    { if(Thread != Environment.CurrentManagedThreadId)throw new InvalidOperationException("Direct2D resources belong to their creating thread."); }
    internal ID2D1DeviceContext* CreateContext()
    {
        using var timing=RenderPerformanceDiagnostics.Begin("D2D.Context.Create",nameof(D2DDevice));
        Check(); ID2D1DeviceContext* context = null;
        HR(Native->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS.D2D1_DEVICE_CONTEXT_OPTIONS_NONE, &context));
        if (ExtendedColor)
        {
            D2D1_RENDERING_CONTROLS controls; context->GetRenderingControls(&controls);
            controls.bufferPrecision = D2D1_BUFFER_PRECISION.D2D1_BUFFER_PRECISION_16BPC_FLOAT;
            context->SetRenderingControls(&controls);
        }
        return context;
    }
    internal D2DBitmap Import(Direct3D11Texture texture)
    {
        var context = CreateContext(); nint surface = 0;
        try
        {
            surface = QI(texture.Native, SurfaceId);
            var properties = Properties(texture.Descriptor.Format); ID2D1Bitmap1* bitmap = null;
            if (!context->IsDxgiFormatSupported(properties.pixelFormat.format)) throw new NotSupportedException("Direct2D cannot sample the selected GPU precision; no 8-bit fallback is selected.");
            HR(context->CreateBitmapFromDxgiSurface((IDXGISurface*)surface, &properties, &bitmap));
            return new(this, bitmap, texture.Descriptor.PixelWidth, texture.Descriptor.PixelHeight, texture.Descriptor.ColorSpace, texture.Descriptor.Format);
        }
        finally { Release(ref surface); context->Release(); }
    }
    internal D2DBitmap CreateBitmap(int width, int height, byte[]? bgra = null,
        Composition.GpuPixelFormat? format = null, Composition.GpuColorSpace? colorSpace = null)
    {
        var context = CreateContext();
        try
        {
            var pixels = format ?? (bgra is null && ExtendedColor ? Composition.GpuPixelFormat.Rgba16Float : Composition.GpuPixelFormat.Bgra8);
            var space = colorSpace ?? (pixels == Composition.GpuPixelFormat.Rgba16Float ? Composition.GpuColorSpace.ExtendedLinearSrgb : Composition.GpuColorSpace.Srgb);
            if (bgra is not null && pixels != Composition.GpuPixelFormat.Bgra8) throw new ArgumentException("CPU image upload remains BGRA8.", nameof(format));
            ID2D1Bitmap1* bitmap = null; var properties = Properties(pixels);
            // An uploaded image is only ever read. As a render target with initial data it can lose 16 bytes of its
            // pixels in the AMD driver, which showed as a gap of four pixels in a shadow.
            if (bgra is not null) properties.bitmapOptions = D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_NONE;
            if (!context->IsDxgiFormatSupported(properties.pixelFormat.format)) throw new NotSupportedException("Direct2D cannot allocate the selected GPU precision; no 8-bit fallback is selected.");
            fixed(byte* data = bgra)
                HR(context->CreateBitmap(new D2D_SIZE_U { width = (uint)width, height = (uint)height }, data,
                    bgra is null ? 0 : checked((uint)width * 4), &properties, &bitmap));
            return new(this, bitmap, width, height, space, pixels);
        }
        finally { context->Release(); }
    }
    private static D2D1_BITMAP_PROPERTIES1 Properties(Composition.GpuPixelFormat format) => new()
    {
        pixelFormat = new() { format = format switch { Composition.GpuPixelFormat.Bgra8 => DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, Composition.GpuPixelFormat.Rgb10A2 => DXGI_FORMAT.DXGI_FORMAT_R10G10B10A2_UNORM, Composition.GpuPixelFormat.Rgba16Float => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_FLOAT, _ => throw new NotSupportedException("Unsupported Direct2D bitmap format.") }, alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED },
        // R10 is a sampled video source, not a Direct2D render-target format.
        // The color-management pass writes its result into an FP16 target.
        dpiX = 96, dpiY = 96, bitmapOptions = format == Composition.GpuPixelFormat.Rgb10A2 ? D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_NONE : D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_TARGET
    };
    public void Dispose()
    {
        if (Thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Release Direct2D resources on their creating thread.");
        _fonts?.Dispose(); _fonts = null;
        if (TextFactory != null) { TextFactory->Release(); TextFactory = null; }
        if (Factory != null) { Factory->Release(); Factory = null; }
        if (Native != null) { Native->Release(); Native = null; }
    }
    /// <summary>An effect without inputs (Flood).</summary>
    internal D2DEffect Effect(Guid id)
    {
        var context = CreateContext(); ID2D1Effect* effect = null;
        try { HR(context->CreateEffect(&id, &effect)); return new(this, effect); }
        finally { context->Release(); }
    }
    internal D2DEffect Effect(Guid id, D2DImage source)
    {
        var context = CreateContext(); ID2D1Effect* effect = null;
        try { HR(context->CreateEffect(&id, &effect)); effect->SetInput(0, source.Native, true); return new(this, effect); }
        finally { context->Release(); }
    }
}
internal unsafe class D2DImage(D2DDevice device, ID2D1Image* native) : IDisposable
{
    internal readonly D2DDevice Device = device;
    internal ID2D1Image* Native = native;
    public virtual void Dispose() { Device.CheckThread(); if (Native != null) { Native->Release(); Native = null; } }
}
internal sealed unsafe class D2DBitmap(D2DDevice device, ID2D1Bitmap1* bitmap, int width, int height,
    Composition.GpuColorSpace colorSpace = Composition.GpuColorSpace.Srgb,
    Composition.GpuPixelFormat format = Composition.GpuPixelFormat.Bgra8)
    : D2DImage(device, (ID2D1Image*)bitmap)
{
    internal ID2D1Bitmap1* Bitmap => (ID2D1Bitmap1*)Native;
    internal readonly int Width = width, Height = height;
    internal readonly Composition.GpuColorSpace ColorSpace = colorSpace;
    internal readonly Composition.GpuPixelFormat Format = format;
    private D2DBitmap? _linear;
    internal D2DBitmap WorkingImage => !Device.ExtendedColor || ColorSpace == Composition.GpuColorSpace.ExtendedLinearSrgb ? this : _linear ??= Device.ConvertToLinear(this);
    internal void InvalidateConversion() { var old = _linear; _linear = null; old?.Dispose(); }
    public override void Dispose() { try { InvalidateConversion(); } finally { base.Dispose(); } }
    /// <summary>Copies a device-pixel rectangle of <paramref name="source"/> to the requested location in this bitmap.</summary>
    internal void CopyFrom(D2DBitmap source, int x, int y, int width, int height, int targetX = 0, int targetY = 0)
    {
        var point = new D2D_POINT_2U { x = (uint)targetX, y = (uint)targetY };
        var rect = new D2D_RECT_U { left = (uint)x, top = (uint)y, right = (uint)(x + width), bottom = (uint)(y + height) };
        HR(Bitmap->CopyFromBitmap(&point, (ID2D1Bitmap*)source.Bitmap, &rect));
    }
    /// <summary>Tightly packed copy of an 8-bit target.</summary>
    internal byte[] ReadPixels()
    {
        if (Format != Composition.GpuPixelFormat.Bgra8) throw new NotSupportedException("Only BGRA8 targets are read back.");
        var context = Device.CreateContext(); ID2D1Bitmap1* staging = null;
        try
        {
            var properties = new D2D1_BITMAP_PROPERTIES1
            {
                pixelFormat = Bitmap->GetPixelFormat(), dpiX = 96, dpiY = 96,
                bitmapOptions = D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_CPU_READ | D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_CANNOT_DRAW
            };
            HR(context->CreateBitmap(new D2D_SIZE_U { width = (uint)Width, height = (uint)Height }, null, 0, &properties, &staging));
            HR(staging->CopyFromBitmap(null, (ID2D1Bitmap*)Bitmap, null));
            D2D1_MAPPED_RECT mapped;
            HR(staging->Map(D2D1_MAP_OPTIONS.D2D1_MAP_OPTIONS_READ, &mapped));
            try
            {
                var pixels = new byte[checked(Width * Height * 4)];
                for (var y = 0; y < Height; y++)
                    new ReadOnlySpan<byte>(mapped.bits + (long)y * mapped.pitch, Width * 4).CopyTo(pixels.AsSpan(y * Width * 4));
                return pixels;
            }
            finally { staging->Unmap(); }
        }
        finally { if (staging != null) staging->Release(); context->Release(); }
    }
    internal D2DDrawing CreateDrawingSession() => new(Device, this);
}
internal sealed unsafe class D2DCommandList : D2DImage
{
    internal D2DCommandList(D2DDevice device) : base(device, null)
    {
        var context = device.CreateContext(); ID2D1CommandList* commands = null;
        try { HR(context->CreateCommandList(&commands)); Native = (ID2D1Image*)commands; }
        finally { context->Release(); }
    }
    internal D2DDrawing CreateDrawingSession() => new(Device, this);
}
internal sealed unsafe class D2DEffect : D2DImage
{
    private ID2D1Effect* _effect;
    internal D2DEffect(D2DDevice device, ID2D1Effect* effect) : base(device, null)
    { _effect = effect; ID2D1Image* output = null; effect->GetOutput(&output); Native = output; }
    internal void Set<T>(uint index, T value) where T : unmanaged
        => HR(_effect->SetValue(index, D2D1_PROPERTY_TYPE.D2D1_PROPERTY_TYPE_UNKNOWN, (byte*)&value, (uint)sizeof(T)));
    /// <summary>Sets an array property such as a transfer table.</summary>
    internal void SetFloats(uint index, float[] values)
    {
        fixed (float* data = values)
            HR(_effect->SetValue(index, D2D1_PROPERTY_TYPE.D2D1_PROPERTY_TYPE_UNKNOWN, (byte*)data, (uint)(values.Length * sizeof(float))));
    }
    internal void Input(uint index, D2DImage image) => _effect->SetInput(index, image.Native, true);
    internal void ColorContext(uint index, nint value) => HR(_effect->SetValue(index, D2D1_PROPERTY_TYPE.D2D1_PROPERTY_TYPE_COLOR_CONTEXT, (byte*)&value, (uint)sizeof(nint)));
    public override void Dispose() { base.Dispose(); if (_effect != null) { _effect->Release(); _effect = null; } }
}
internal sealed unsafe class D2DBrush(D2DDevice device, ID2D1Brush* native) : IDisposable
{
    internal ID2D1Brush* Native = native;
    public void Dispose() { device.CheckThread(); if(Native != null) { Native->Release(); Native = null; } }
}
internal sealed unsafe class D2DGeometry(D2DDevice device, ID2D1Geometry* native) : IDisposable
{
    internal ID2D1Geometry* Native = native;
    public void Dispose() { device.CheckThread(); if(Native != null) { Native->Release(); Native = null; } }
}
