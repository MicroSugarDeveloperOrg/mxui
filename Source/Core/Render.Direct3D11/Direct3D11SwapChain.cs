using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.Composition;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct3D11;

public enum GpuPresentationStatus { None, Presented, Busy, Occluded }

/// <summary>Explicit HWND presenter borrowing a shared device. GPU-to-GPU copy, no readback,
/// timer or synchronous fence wait. The native HWND is owned by its UI host.</summary>
public sealed unsafe partial class Direct3D11SwapChain : IDisposable
{
    private readonly Direct3D11Device _device;
    private nint _swapChain;
    private CompositionTarget? _compositionTarget;
    private nint _visual;
    private readonly Action<nint>? _bind;
    private bool _bound;
    private int _width, _height;
    public long PresentedFrames { get; private set; }
    /// <summary>Busy may be retried on the next host frame. Occluded must wait for a native
    /// expose/visibility event rather than run an endless redraw loop.</summary>
    public GpuPresentationStatus LastPresentStatus { get; private set; }
    public Direct3D11SwapChain(Direct3D11Device device, nint window, int width, int height)
        : this(device, window, width, height, false) { }
    public Direct3D11SwapChain(Direct3D11Device device, nint window, int width, int height, bool transparent)
        : this(device, window, width, height, transparent, GpuColorSpace.Srgb) { }
    public Direct3D11SwapChain(Direct3D11Device device, nint window, int width, int height, bool transparent, GpuColorSpace colorSpace)
        : this(device, window, width, height, transparent, colorSpace, null) { }
    /// <summary>UI-owned native composition binding, e.g. SwapChainPanel. The callback borrows
    /// the chain and must release its retained reference when called with zero during disposal.</summary>
    public static Direct3D11SwapChain CreateForComposition(Direct3D11Device device, nint ownerWindow,
        int width, int height, GpuColorSpace colorSpace, Action<nint> bind)
        => new(device, ownerWindow, width, height, false, colorSpace, bind ?? throw new ArgumentNullException(nameof(bind)));
    private Direct3D11SwapChain(Direct3D11Device device, nint window, int width, int height, bool transparent,
        GpuColorSpace colorSpace, Action<nint>? bind)
    {
        if (colorSpace is not (GpuColorSpace.Srgb or GpuColorSpace.ExtendedLinearSrgb or GpuColorSpace.Hdr10Pq)) throw new ArgumentOutOfRangeException(nameof(colorSpace));
        ColorSpace = colorSpace; _window = window; _bind = bind;
        _device = device ?? throw new ArgumentNullException(nameof(device)); device.Check();
        if (window == 0 || width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(window));
        nint dxgi = 0, adapter = 0, factory = 0, swapChain = 0;
        try
        {
            dxgi = QI(device.Device, new("54ec77fa-1377-44e6-8c32-88fd5f44c84c"));
            HR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Table(dxgi)[7])(dxgi, &adapter));
            var factoryId = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
            HR(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Table(adapter)[6])(adapter, &factoryId, &factory));
            if (Hdr) RequireHdrDisplay();
            var desc = new SwapChainDesc { Width = (uint)width, Height = (uint)height, Format = ColorSpace == GpuColorSpace.Hdr10Pq ? 24u : ColorSpace == GpuColorSpace.ExtendedLinearSrgb ? 10u : 87u,
                SampleCount = 1, BufferUsage = 0x20, BufferCount = 2, SwapEffect = 4 };
            if (transparent || bind is not null)
            {
                desc.SwapEffect = 3; // FLIP_SEQUENTIAL; composition requires premultiplied alpha.
                desc.AlphaMode = 1;
                HR(((delegate* unmanaged[Stdcall]<nint, nint, SwapChainDesc*, nint, nint*, int>)Table(factory)[24])
                    (factory, device.Device, &desc, 0, &swapChain));
            }
            else HR(((delegate* unmanaged[Stdcall]<nint, nint, nint, SwapChainDesc*, void*, nint, nint*, int>)Table(factory)[15])
                (factory, device.Device, window, &desc, null, 0, &swapChain));
            _swapChain = swapChain; swapChain = 0; _width = width; _height = height; ApplyColorSpace();
            if (bind is not null) { _bound = true; bind(_swapChain); }
            else if (transparent)
            {
                _compositionTarget = CompositionTarget.Acquire(dxgi, window);
                _visual = _compositionTarget.Add(_swapChain);
                SetOpacity(1);
            }
            else HR(((delegate* unmanaged[Stdcall]<nint, nint, uint, int>)Table(factory)[8])(factory, window, 2));
        }
        catch { Dispose(); throw; }
        finally { Release(ref swapChain); Release(ref factory); Release(ref adapter); Release(ref dxgi); }
    }
    /// <summary>Borrow the current back buffer and its actual device for GPU interop only.
    /// The callback must release every native registration before returning; neither pointer may escape.</summary>
    public void DrawBackBuffer(Action<nint, nint> draw)
    {
        _device.Check(); ArgumentNullException.ThrowIfNull(draw);
        if (_swapChain == 0) throw new ObjectDisposedException(nameof(Direct3D11SwapChain));
        nint buffer = 0; var id = TextureId;
        try
        {
            HR(((delegate* unmanaged[Stdcall]<nint, uint, Guid*, nint*, int>)Table(_swapChain)[9])(_swapChain, 0, &id, &buffer));
            draw(_device.Device, buffer);
            _device.CheckDeviceStatus();
        }
        finally { Release(ref buffer); }
    }
    public void SetOpacity(double opacity)
    {
        _device.Check();
        if (!double.IsFinite(opacity) || opacity < 0 || opacity > 1) throw new ArgumentOutOfRangeException(nameof(opacity));
        _compositionTarget?.SetOpacity(opacity);
    }
    /// <summary>Position/crop one retained surface in native client pixels. All surfaces in
    /// a window share one composition root, z order and group opacity, including across device instances.</summary>
    public void SetCompositionLayout(Rect bounds, Rect visibleBounds, int zOrder)
    {
        _device.Check();
        if (_swapChain == 0) throw new ObjectDisposedException(nameof(Direct3D11SwapChain));
        _compositionTarget?.Layout(_visual, bounds, visibleBounds, zOrder);
    }
    private static void SetObject(nint instance, int slot, nint value)
        => HR(((delegate* unmanaged[Stdcall]<nint, nint, int>)Table(instance)[slot])(instance, value));
    [DllImport("dcomp.dll", ExactSpelling = true)]
    private static extern int DCompositionCreateDevice(nint device, in Guid iid, out nint composition);
    /// <summary>Present commands already written to the back buffer by a GPU interop producer.</summary>
    public bool Present()
    {
        _device.Check();
        if (_swapChain == 0) throw new ObjectDisposedException(nameof(Direct3D11SwapChain));
        _device.CheckDeviceStatus();
        if (Hdr) RequireHdrDisplay();
        var result = ((delegate* unmanaged[Stdcall]<nint, uint, uint, int>)Table(_swapChain)[8])(_swapChain, 0, 8);
        if (unchecked((uint)result) == 0x887A000A) { LastPresentStatus = GpuPresentationStatus.Busy; return false; }
        if (result == 0x087A0001) { LastPresentStatus = GpuPresentationStatus.Occluded; return false; }
        HR(result); PresentedFrames++; LastPresentStatus = GpuPresentationStatus.Presented; return true;
    }
    public void Resize(int width, int height)
    {
        _device.Check(); if (_swapChain == 0) throw new ObjectDisposedException(nameof(Direct3D11SwapChain));
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (width == _width && height == _height) return;
        // No back-buffer references survive presentation, so ResizeBuffers can release them.
        HR(((delegate* unmanaged[Stdcall]<nint, uint, uint, uint, uint, uint, int>)Table(_swapChain)[13])
            (_swapChain, 0, (uint)width, (uint)height, 0, 0));
        _width = width; _height = height; ApplyColorSpace();
    }
    public bool TryPresent(IGpuSurfaceLease surface)
    {
        _device.Check(); if (_swapChain == 0) throw new ObjectDisposedException(nameof(Direct3D11SwapChain));
        LastPresentStatus = GpuPresentationStatus.None;
        if (!(Hdr ? _device.CanImportAdvancedColor(surface.Descriptor) : _device.CanImport(surface.Descriptor)) || surface.Descriptor.ColorSpace != ColorSpace || surface.Descriptor.Format != PixelFormat) throw new NotSupportedException("Texture device/queue/generation or pixel contract mismatch.");
        if (surface.Descriptor.PixelWidth != _width || surface.Descriptor.PixelHeight != _height)
            throw new NotSupportedException("This presenter requires an exact-size texture; scaling is explicit in the producer.");
        if (!surface.TryAcquireRead(out var read)) { LastPresentStatus = GpuPresentationStatus.Busy; return false; }
        using (read)
        {
            var texture = read!.GetResource<Direct3D11Texture>();
            if (!ReferenceEquals(texture.Owner, _device)) throw new NotSupportedException("The texture must belong to the borrowed device instance.");
            nint buffer = 0; var textureId = TextureId;
            try
            {
                HR(((delegate* unmanaged[Stdcall]<nint, uint, Guid*, nint*, int>)Table(_swapChain)[9])(_swapChain, 0, &textureId, &buffer));
                ((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)Table(_device.Context)[47])(_device.Context, buffer, texture.Native);
                _device.CheckDeviceStatus();
                return Present();
            }
            finally { Release(ref buffer); }
        }
    }
    public void Dispose()
    {
        if (!_device.CheckAccess()) throw new InvalidOperationException("Release on the graphics thread.");
        try
        {
            try { if (_bound) { _bind!(0); _bound = false; } } finally { _compositionTarget?.Remove(_visual); }
        }
        finally
        {
            _compositionTarget = null; Release(ref _visual); Release(ref _swapChain);
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct SwapChainDesc
    { public uint Width, Height, Format; public int Stereo; public uint SampleCount, SampleQuality, BufferUsage, BufferCount, Scaling, SwapEffect, AlphaMode, Flags; }
}
