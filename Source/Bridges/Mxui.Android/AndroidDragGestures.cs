using System.Runtime.CompilerServices;
using Android.Graphics;
using Android.Views;
using MicroSugar.Mxui.Input;
using AView = Android.Views.View;

namespace MicroSugar.Mxui.Android;

/// <summary>Called by the framework's existing long-press recognizer, without
/// replacing the render host's OnTouchListener or requiring Activity forwarding.</summary>
public static class AndroidDragGestures
{
    internal static readonly ConditionalWeakTable<AView, AndroidDragSource> Sources = new();
    public static bool TryStartDrag(AView view, Point position) => Sources.TryGetValue(view, out var source) && source.Start(position);
}

internal sealed class AndroidDragToken(AndroidDragSource owner, Guid id) : Java.Lang.Object
{
    internal Guid Id { get; } = id;
    internal void Finish(bool success) => owner.Finish(Id, success);
}

internal sealed class AndroidDragSource : IDisposable
{
    private readonly AView _view;
    private readonly SystemDragSourceSession _session;
    private AndroidDragToken? _token;
    private Shadow? _shadow;
    private FileExportBatch? _files;
    private bool _disposed;
    internal AndroidDragSource(AView view, ISystemDragSource source)
    { _view = view; _session = new(source); AndroidDragGestures.Sources.Add(view, this); view.ViewDetachedFromWindow += Detached; }
    internal bool Start(Point position)
    {
        if (_disposed || !OperatingSystem.IsAndroidVersionAtLeast(24) || !_session.Prepare(position, null) || _session.Request is not { } request) return false;
        try
        {
            _files = request.Files?.Retain();
            using var clip = _files is null ? AndroidClipboardPlatform.CreateDataClip(request.Data) : AndroidExportContentProvider.CreateClip(_files, request.Data);
            _shadow = new(request.Preview, _view.Resources?.DisplayMetrics?.Density ?? 1); _token = new(this, request.Id);
            if (!_session.Start() || !_view.StartDragAndDrop(clip, _shadow, _token, (int)(DragFlags.Global | (_files is null ? 0 : DragFlags.GlobalUriRead)))) { Finish(false); return false; }
            return true;
        }
        catch { Finish(false); return false; }
    }
    internal void Finish(Guid id, bool success)
    {
        // Several accepting windows may receive Ended for the same LocalState.
        // A delayed old token must not complete a newer operation on this view.
        if (_token?.Id == id) Finish(success);
    }
    private void Finish(bool success)
    {
        _token?.Dispose(); _token = null; _shadow?.Dispose(); _shadow = null;
        _session.Complete(success ? DragEffect.Copy : DragEffect.None, !success);
        _files?.Dispose(); _files = null;
    }
    private void Detached(object? sender, AView.ViewDetachedFromWindowEventArgs args) => Dispose();
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; AndroidDragGestures.Sources.Remove(_view); _view.ViewDetachedFromWindow -= Detached;
        if (_session.IsActive && OperatingSystem.IsAndroidVersionAtLeast(24)) _view.CancelDragAndDrop();
        _session.Dispose(); Finish(false);
    }
    private sealed class Shadow : AView.DragShadowBuilder
    {
        private readonly SystemDragPreview _preview;
        private readonly float _scale;
        private readonly Paint _paint = new(PaintFlags.AntiAlias);
        private readonly Bitmap? _bitmap;
        private readonly int _width, _height;
        internal Shadow(SystemDragPreview preview, float scale)
        {
            _preview = preview; _scale = scale;
            if (preview.GetImage() is { } image)
            {
                _bitmap = Bitmap.CreateBitmap(image.PixelWidth, image.PixelHeight, Bitmap.Config.Argb8888!)!;
                var bytes = image.Rgba32; var pixels = new int[image.PixelWidth * image.PixelHeight];
                for (var i = 0; i < pixels.Length; i++) pixels[i] = unchecked((int)((uint)bytes[i * 4 + 3] << 24 | (uint)bytes[i * 4] << 16 | (uint)bytes[i * 4 + 1] << 8 | bytes[i * 4 + 2]));
                _bitmap.SetPixels(pixels, 0, image.PixelWidth, 0, 0, image.PixelWidth, image.PixelHeight); _width = image.PixelWidth; _height = image.PixelHeight;
            }
            else { _width = (int)Math.Ceiling(260 * scale); _height = (int)Math.Ceiling(48 * scale); }
        }
        public override void OnProvideShadowMetrics(global::Android.Graphics.Point? shadowSize, global::Android.Graphics.Point? shadowTouchPoint)
        { shadowSize?.Set(_width, _height); shadowTouchPoint?.Set(0, 0); }
        private static global::Android.Graphics.Color Color(Media.Color c) => global::Android.Graphics.Color.Argb(c.A, c.R, c.G, c.B);
        public override void OnDrawShadow(Canvas? canvas)
        {
            if (canvas is null) return;
            if (_bitmap is not null) { canvas.DrawBitmap(_bitmap, 0, 0, _paint); return; }
            _paint.Color = Color(_preview.Background); canvas.DrawRect(0, 0, _width, _height, _paint);
            _paint.Color = Color(_preview.Border); _paint.SetStyle(Paint.Style.Stroke); canvas.DrawRect(1, 1, _width - 1, _height - 1, _paint);
            _paint.SetStyle(Paint.Style.Fill); _paint.Color = Color(_preview.Foreground); _paint.TextSize = 14 * _scale; canvas.DrawText(_preview.Label, 10 * _scale, 29 * _scale, _paint);
        }
        protected override void Dispose(bool disposing) { if (disposing) { _bitmap?.Dispose(); _paint.Dispose(); } base.Dispose(disposing); }
    }
}
