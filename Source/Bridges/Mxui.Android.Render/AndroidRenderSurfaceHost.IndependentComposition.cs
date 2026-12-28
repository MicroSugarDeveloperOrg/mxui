using System.Runtime.InteropServices;
using global::Android.Graphics;
using global::Android.Views;
using global::Android.Widget;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.IndependentGpu;

namespace MicroSugar.Mxui.Android.Rendering;

public sealed partial class AndroidRenderSurfaceHost
{
    private GpuIndependentCompositionFeature? _independentGpu;
    private IRenderSurfaceIndependentCompositionFeature? _independentDiagnostics;
    private IndependentSurface? _independentSurface;
    private FrameLayout? _independentClip;
    private ViewGroup? _independentParent;
    private long _independentFailedGeneration = -1;
    private IRenderSurfaceIndependentCompositionFeature? GetIndependentGpuComposition()
    {
        CheckThread();
        if (_disposed || _disposing || !_enableDrawing || _transparentOverlay || !IsAvailable || !IsVisible ||
            _view.Parent is not ViewGroup parent || !parent.IsHardwareAccelerated) return null;
        if (_independentGpu?.RenderError is not null)
        { ReleaseIndependentGpu(); _independentFailedGeneration = Info.Generation; return null; }
        if (_independentGpu is not null) return _independentGpu;
        if (_independentFailedGeneration == Info.Generation) return null;
        try
        {
            if (_independentSurface is null)
            {
                _independentParent = parent;
                _independentClip = new FrameLayout(_view.Context!) { Clickable = false, Focusable = false };
                _independentClip.SetClipChildren(true); _independentClip.SetClipToPadding(true);
                _independentSurface = new IndependentSurface(this);
                _independentClip.AddView(_independentSurface);
                using var overlay = global::Android.Runtime.Extensions.JavaCast<ViewGroupOverlay>(parent.Overlay!);
                overlay.Add(_independentClip); RefreshIndependentGpu();
            }
            var surface = _independentSurface.Holder?.Surface;
            // SurfaceView attachment is asynchronous. Until ready, explicitly report no
            // independent capability, allowing the existing native/UI path to be selected.
            if (!_independentSurface.Ready || surface?.IsValid != true) return null;
            var lease = new AndroidCompositionWindow(surface.Handle);
            try
            {
                _independentGpu = new(this, "Android EGL/GLES / dedicated GPU thread", () => new OpenGlesCompositionPresenter(lease),
                    PaintIndependentPixels, action => _view.Post(() => { if (!_disposed && !_disposing) action(); }), () => StateChanged?.Invoke(this, EventArgs.Empty));
                return _independentDiagnostics = _independentGpu;
            }
            catch { lease.Dispose(); throw; }
        }
        catch (Exception error) when (error is NotSupportedException or DllNotFoundException or EntryPointNotFoundException)
        { ReleaseIndependentGpu(); _independentFailedGeneration = Info.Generation; return null; }
    }
    private void RefreshIndependentGpu()
    {
        if (_independentClip is null) return;
        if (!IsAvailable || !IsVisible || !ReferenceEquals(_view.Parent, _independentParent)) { ReleaseIndependentGpu(); return; }
        _independentClip.Layout(_view.Left, _view.Top, _view.Right, _view.Bottom);
        _independentSurface?.Layout(0, 0, _view.Width, _view.Height);
    }
    private void ReleaseIndependentGpu()
    {
        var feature = _independentGpu; _independentGpu = null;
        if (_disposing || _disposed || !IsVisible || !IsAvailable) _independentDiagnostics = null;
        var surface = _independentSurface; _independentSurface = null;
        var clip = _independentClip; _independentClip = null;
        var parent = _independentParent; _independentParent = null;
        if (surface is not null) { surface.Owner = null; surface.Holder?.RemoveCallback(surface); }
        DrawingSessionCleanup.Run(() => feature?.Dispose(), () =>
        {
            if (parent is not null && clip is not null)
            { using var overlay = global::Android.Runtime.Extensions.JavaCast<ViewGroupOverlay>(parent.Overlay!); overlay.Remove(clip); }
        }, () => { if (clip is not null && surface is not null) clip.RemoveView(surface); }, () => surface?.Dispose(), () => clip?.Dispose());
    }
    private byte[] PaintIndependentPixels(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        using var bitmap = Bitmap.CreateBitmap(info.PixelWidth, info.PixelHeight, Bitmap.Config.Argb8888!) ?? throw new InvalidOperationException("Bitmap allocation failed.");
        using (var session = new AndroidDrawingSession(null, info, LayoutOwner, () => { }, _effectCache, _effectBitmaps,
            transparentOverlay: true, imageBitmaps: _imageBitmaps, bitmapTarget: bitmap)) painter(session.Context);
        var argb = new int[checked(info.PixelWidth * info.PixelHeight)]; bitmap.GetPixels(argb, 0, info.PixelWidth, 0, 0, info.PixelWidth, info.PixelHeight);
        var result = new byte[checked(argb.Length * 4)];
        for (var i = 0; i < argb.Length; i++)
        {
            var p = (uint)argb[i]; var a = p >> 24; var offset = i * 4;
            result[offset] = (byte)(((p & 255) * a + 127) / 255);
            result[offset + 1] = (byte)((((p >> 8) & 255) * a + 127) / 255);
            result[offset + 2] = (byte)((((p >> 16) & 255) * a + 127) / 255); result[offset + 3] = (byte)a;
        }
        return result;
    }
    private sealed class IndependentSurface : SurfaceView, ISurfaceHolderCallback
    {
        internal AndroidRenderSurfaceHost? Owner;
        internal bool Ready;
        internal IndependentSurface(AndroidRenderSurfaceHost owner) : base(owner._view.Context!)
        {
            Owner = owner; Clickable = false; Focusable = false; ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
            // A separate producer: never attach EGL to the software Canvas Surface.
            SetZOrderOnTop(true); Holder!.SetFormat(Format.Translucent); Holder.AddCallback(this);
        }
        public void SurfaceCreated(ISurfaceHolder holder) { Ready = true; NotifyState(); }
        public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height) => NotifyState();
        public void SurfaceDestroyed(ISurfaceHolder holder)
        {
            Ready = false; var feature = Owner?._independentGpu;
            if (Owner is { } owner) owner._independentGpu = null;
            feature?.Dispose(); NotifyState();
        }
        private void NotifyState() { if (Owner is { _disposed: false, _disposing: false } owner) owner.StateChanged?.Invoke(owner, EventArgs.Empty); }
    }
    private sealed class AndroidCompositionWindow : IEglCompositionWindow
    {
        private nint _window;
        private int _format;
        private int _width, _height;
        public bool IsAndroid => true;
        internal AndroidCompositionWindow(nint surface)
        {
            _window = FromSurface(Java.Interop.JniEnvironment.EnvironmentPointer, surface);
            if (_window == 0) throw new NotSupportedException("No ANativeWindow lease.");
        }
        public nint OpenDisplay() => 0;
        public nint CreateWindow(int nativeVisualId, RenderSurfaceInfo info) { _format = nativeVisualId; Resize(info); return _window; }
        public void Resize(RenderSurfaceInfo info)
        {
            if (_width == info.PixelWidth && _height == info.PixelHeight) return;
            if (SetBuffersGeometry(_window, info.PixelWidth, info.PixelHeight, _format) != 0) throw new InvalidOperationException("ANativeWindow buffer configuration failed.");
            _width = info.PixelWidth; _height = info.PixelHeight;
        }
        public void Dispose() { var window = Interlocked.Exchange(ref _window, 0); if (window != 0) Release(window); }
        [DllImport("libandroid.so", EntryPoint = "ANativeWindow_fromSurface")] private static extern nint FromSurface(nint environment, nint surface);
        [DllImport("libandroid.so", EntryPoint = "ANativeWindow_setBuffersGeometry")] private static extern int SetBuffersGeometry(nint window, int width, int height, int format);
        [DllImport("libandroid.so", EntryPoint = "ANativeWindow_release")] private static extern void Release(nint window);
    }
}
