using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Controls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct2D;
using MicroSugar.Mxui.Rendering.Direct3D11;

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>Explicit native FP16/scRGB producer. Bypasses Win2D/XAML image publication,
/// while the established WinUI host retains layout, input, IME and accessibility.</summary>
internal sealed unsafe class WinUIHdrDrawingFeature : IWinUIGpuFrameFeature, IRenderSurfaceTextLayoutFeature,
    ITextLayoutProvider, IFontCoverage,
    IRenderSurfaceGraphicsDeviceFeature, IAdvancedColorGpuSurfaceFeature, ICompositionSurfaceInteropFeature,
    IRenderSurfaceRecoveryFeature, IRenderSurfaceFailureFeature, IDisposable
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly long _budget;
    private readonly Func<RenderSurfaceInfo> _surfaceInfo;
    private readonly Action _requestFrame;
    private SwapChainPanel? _panel;
    private nint _ownerWindow;
    private Direct2DGpuDrawingBackend? _drawing;
    private Direct3D11SwapChain? _swapChain;
    private RenderSurfaceInfo? _frame;
    private DeferredGpuDrawingSession? _session;
    private IGpuSurfaceLease? _pendingOutput;
    private RenderSurfaceInfo? _pendingInfo;
    private bool _disposed;
    public bool IsAvailable => !_disposed && LastError is null && _panel is not null;
    public bool IsRecovering => false;
    public bool IsRecoveryReady => IsAvailable;
    // Publication can be canceled after sealing. Keep this controlled HDR path full-frame.
    public bool PreservesContents => false;
    public string BackendName => "WinUI native Direct2D / FP16 scRGB composition swap chain";
    public Exception? LastError { get; private set; }
    public GpuBackend GpuBackend => GpuBackend.Direct3D;
    public GpuColorSpace WorkingColorSpace => GpuColorSpace.ExtendedLinearSrgb;
    public Guid DeviceId => _drawing?.DeviceId ?? Guid.Empty;
    public IGraphicsDevice GraphicsDevice => Drawing.GraphicsDevice;
    public event EventHandler? StateChanged;
    private Direct2DGpuDrawingBackend Drawing => _drawing ?? throw new InvalidOperationException("Begin the WinUI HDR frame before accessing its device.");
    internal WinUIHdrDrawingFeature(Func<RenderSurfaceInfo> surfaceInfo, Action requestFrame, long budget)
    {
        if (budget <= 0) throw new ArgumentOutOfRangeException(nameof(budget));
        _surfaceInfo = surfaceInfo ?? throw new ArgumentNullException(nameof(surfaceInfo));
        _requestFrame = requestFrame ?? throw new ArgumentNullException(nameof(requestFrame)); _budget = budget;
    }
    private void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Use WinUI HDR on its UI thread.");
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
    public void AttachPanel(SwapChainPanel panel)
    {
        Check(); ArgumentNullException.ThrowIfNull(panel);
        if (_frame is not null) throw new InvalidOperationException("Cannot replace a panel during drawing.");
        if (ReferenceEquals(panel, _panel)) return;
        DetachPanel(); _panel = panel; LastError = null;
    }
    public void DetachPanel()
    {
        Check(); if (_frame is not null) throw new InvalidOperationException("End the HDR frame before panel teardown.");
        try { ReleaseDevice(); } finally { _panel = null; }
    }
    public void BeginFrame(RenderSurfaceInfo info)
    {
        Check(); ArgumentNullException.ThrowIfNull(info);
        if (!IsAvailable || _frame is not null || info.PixelWidth <= 0 || info.PixelHeight <= 0) throw new InvalidOperationException("Begin one nonempty frame on an available WinUI HDR panel.");
        try
        {
            var root = _panel!.XamlRoot ?? throw new InvalidOperationException("Map the WinUI HDR panel before creating its swap chain.");
            var window = Microsoft.UI.Win32Interop.GetWindowFromWindowId(root.ContentIslandEnvironment.AppWindowId);
            if (window == 0) throw new NotSupportedException("WinUI HDR requires a desktop owner window for display capability negotiation.");
            if (_ownerWindow != 0 && _ownerWindow != window) ReleaseDevice();
            _ownerWindow = window;
            if (!ReferenceEquals(_pendingInfo, info) || _pendingOutput?.IsValid != true) { _pendingOutput = null; _pendingInfo = null; }
            _drawing ??= new((lease, prepared) =>
            {
                if (!ReferenceEquals(prepared, _frame)) throw new InvalidOperationException("An obsolete WinUI HDR target cannot be queued.");
                _pendingOutput = lease; _pendingInfo = prepared; // Borrowed; the drawing backend owns it.
            }, maximumFrameBytes: _budget, colorSpace: WorkingColorSpace);
            _swapChain ??= Direct3D11SwapChain.CreateForComposition((Direct3D11Device)_drawing.GraphicsDevice,
                window, info.PixelWidth, info.PixelHeight, WorkingColorSpace, Bind);
            _swapChain.Resize(info.PixelWidth, info.PixelHeight);
            _swapChain.SetCompositionScale(info.ScaleX, info.ScaleY);
            _frame = info;
        }
        catch (Exception error) { Fail(error); throw; }
    }
    public TextLayout? CreateTextLayout(TextLayoutRequest request)
    {
        Check();
        return _drawing?.CreateTextLayout(request);
    }
    TextLayout ITextLayoutProvider.CreateTextLayout(TextLayoutRequest request) =>
        CreateTextLayout(request) ?? throw new NotSupportedException("The active text backend is unavailable.");
    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph) =>
        ((ITextLayoutProvider?)_drawing ?? throw new NotSupportedException("The active text backend is unavailable.")).CreateTextFormatter(paragraph);
    FontLookupStatus IFontCoverage.GetGlyph(FontDescriptor face, int codePoint, out ushort glyphIndex)
    {
        glyphIndex = 0;
        return _drawing is IFontCoverage coverage ? coverage.GetGlyph(face, codePoint, out glyphIndex) : FontLookupStatus.Unavailable;
    }
    FontLookupStatus IFontCoverage.MatchCharacter(FontDescriptor request, int codePoint, out FontMatch? match, System.Globalization.CultureInfo? culture)
    {
        match = null;
        return _drawing is IFontCoverage coverage ? coverage.MatchCharacter(request, codePoint, out match, culture) : FontLookupStatus.Unavailable;
    }
    public void ResizeGpuDrawing(RenderSurfaceInfo info)
    {
        Check(); ArgumentNullException.ThrowIfNull(info);
        if (_session is not null) throw new InvalidOperationException("Cannot resize an active HDR drawing session.");
        _drawing?.ResizeGpuDrawing(info);
    }
    public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame)
    {
        Check(); ArgumentNullException.ThrowIfNull(frame);
        if (_frame is null || !ReferenceEquals(info, _frame) || _session is not null) throw new InvalidOperationException("Begin one drawing session for the current WinUI HDR frame.");
        // The scene receives a full frame from PreservesContents=false. Explicit callers
        // also cannot retain partially drawn data from an unpublished frame.
        return _session = new((IAbortableDrawingSession)Drawing.BeginGpuDraw(info, new RenderFrame(frame.Number, frame.Timestamp, frame.Delta, null, frame.DisplayTiming)));
    }
    public void CompleteFrame(bool publish)
    {
        Check(); if (_frame is null) return;
        var retry = false;
        try
        {
            if (publish && !ReferenceEquals(_frame, _surfaceInfo())) throw new InvalidOperationException("The WinUI HDR frame became obsolete before native publication.");
            if (publish) _session?.Dispose(); else _session?.Abort();
            if (publish && (_session is null || _session.Completed) && _pendingOutput is { IsValid: true })
            {
                _swapChain!.TryPresent(_pendingOutput);
                retry = _swapChain.LastPresentStatus == GpuPresentationStatus.Busy;
                if (retry) _requestFrame(); // Retry a sealed output even if the scene has no new damage.
            }
        }
        catch (Exception error)
        {
            retry = false;
            DrawingSessionCleanup.Rollback(error, () => _session?.Abort(), () => Fail(error)); throw;
        }
        finally
        {
            _session = null; _frame = null;
            if (!retry) { _pendingOutput = null; _pendingInfo = null; }
        }
    }
    public IGpuSurfaceLease CreateGpuSurface(int width, int height) { Check(); return Drawing.CreateGpuSurface(width, height); }
    public IGpuSurfaceLease CreateGpuSurface(int width, int height, GpuPixelFormat format, GpuColorSpace colorSpace)
    { Check(); return ((Direct3D11Device)Drawing.GraphicsDevice).CreateGpuSurface(width, height, format, colorSpace); }
    public bool CanImport(GpuSurfaceDescriptor descriptor) { Check(); return _drawing?.CanImport(descriptor) == true; }
    private void Bind(nint chain)
    {
        if (_panel is null) throw new InvalidOperationException("The WinUI composition panel has detached.");
        var inspectable = WinRT.MarshalInspectable<SwapChainPanel>.FromManaged(_panel); nint native = 0;
        try
        {
            var id = new Guid("63aad0b8-7c24-40ff-85a8-640d944cc325");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(inspectable, in id, out native));
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, int>)(*(nint**)native)[3])(native, chain));
        }
        finally { if (native != 0) Marshal.Release(native); Marshal.Release(inspectable); }
    }
    private void Fail(Exception error)
    {
        LastError = error; Console.Error.WriteLine("WinUI HDR GPU 2D: " + error);
        try { StateChanged?.Invoke(this, EventArgs.Empty); } catch (Exception observer) { Console.Error.WriteLine(observer); }
    }
    private void ReleaseDevice()
    {
        var swap = _swapChain; var drawing = _drawing; _swapChain = null; _drawing = null; _pendingOutput = null; _pendingInfo = null; _ownerWindow = 0;
        DrawingSessionCleanup.Run(() => swap?.Dispose(), () => drawing?.Dispose());
    }
    public bool RequestRecovery()
    {
        Check(); if (_frame is not null) throw new InvalidOperationException("Retry outside the active HDR frame.");
        ReleaseDevice(); LastError = null; StateChanged?.Invoke(this, EventArgs.Empty); _requestFrame(); return IsAvailable;
    }
    public void Dispose()
    {
        if (_disposed) return; Check(); if (_frame is not null) throw new InvalidOperationException("Cannot dispose during HDR drawing.");
        DrawingSessionCleanup.Run(ReleaseDevice, () => { _disposed = true; _panel = null; StateChanged = null; });
    }
}
