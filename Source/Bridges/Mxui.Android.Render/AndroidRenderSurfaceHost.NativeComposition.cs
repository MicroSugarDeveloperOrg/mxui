using global::Android.Animation;
using global::Android.Graphics;
using global::Android.Views;
using global::Android.Widget;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
namespace MicroSugar.Mxui.Android.Rendering;

// Native Animator runs on Android's UI Looper. It avoids managed scene sampling, but it
// is deliberately NOT returned for IRenderSurfaceIndependentCompositionFeature.
public sealed partial class AndroidRenderSurfaceHost : IRenderSurfaceNativeCompositionFeature, IIndependentCompositionCapabilitiesProvider, IIndependentCompositionGroupCapabilitiesProvider, INativeCompositionLayerRegistryProvider, IIndependentCompositionContentCapabilitiesProvider
{
    public bool SupportsContentUpdates => true;
    private readonly HashSet<NativeLayer> _nativeLayers = new();
    private long _nativeLayerBytes;
    string IRenderSurfaceNativeCompositionFeature.Backend => "Android native Animator / cached ImageView; requires UI Looper";
    public IndependentCompositionCapabilities IndependentCapabilities { get; } = new(IndependentCompositionExecution.UiThread,
        IndependentCompositionProperties.All, IndependentCompositionAnimationFeatures.All | IndependentCompositionAnimationFeatures.KeyFrames);
    public IndependentCompositionGroupGuarantees GroupGuarantees => OperatingSystem.IsAndroidVersionAtLeast(26)
        ? AndroidCompositionGroupPlan.Guarantees : IndependentCompositionGroupGuarantees.None;
    public NativeCompositionLayerRegistry NativeLayers => NativeCompositionLayerRegistry.ForHost(this);
    IIndependentCompositionLayer IRenderSurfaceNativeCompositionFeature.CreateLayer(Rect bounds, Action<IDrawingContext> painter)
        => NativeLayers.Publish(hidden => CreateTrackedNativeLayer(bounds, painter, hidden));
    private IIndependentCompositionLayer CreateTrackedNativeLayer(Rect bounds, Action<IDrawingContext> painter, bool hidden)
    {
        CheckThread();
        if (_disposed || _disposing) throw new ObjectDisposedException(nameof(AndroidRenderSurfaceHost));
        if (!_enableDrawing || !IsAvailable || !IsVisible || _transparentOverlay || _view.Parent is not ViewGroup parent || !parent.IsHardwareAccelerated)
            throw new NotSupportedException("Native cached overlays require a hardware-accelerated parent and a non-topmost SurfaceView.");
        if (_nativeLayers.Count >= 16) throw new InvalidOperationException("Native layer count budget exceeded.");
        var layer = new NativeLayer(this, parent); _nativeLayers.Add(layer);
        try { if (hidden) layer.SetValue(CompositionVisual.OpacityProperty, 0); layer.Update(bounds, painter); return layer; }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, layer.Dispose); throw; }
    }
    private void RefreshNativeLayers()
    {
        DrawingSessionCleanup.Run(_nativeLayers.ToArray().Select<NativeLayer, Action>(layer => () =>
        {
            if (!IsAvailable || !IsVisible || !layer.Matches(Info) || !ReferenceEquals(_view.Parent, layer.Parent)) layer.Dispose();
            else layer.RefreshClip();
        }).ToArray());
    }
    private void ClearNativeLayers() => DrawingSessionCleanup.DisposeAll(_nativeLayers.ToArray());
    private sealed class NativeLayer : IIndependentCompositionGroupLayer, IAndroidCompositionGroupTarget, IIndependentCompositionRasterizationLayer
    {
        private readonly AndroidRenderSurfaceHost _owner;
        internal ViewGroup Parent { get; }
        private readonly FrameLayout _clip;
        private readonly ImageView _image;
        private Bitmap? _bitmap;
        private readonly double _scaleX, _scaleY;
        private double _originX, _originY;
        private readonly Dictionary<CompositionProperty<double>, double> _values = new();
        private readonly Dictionary<CompositionProperty<double>, Animation> _animations = new();
        private AndroidCompositionGroupSession? _group;
        private long _bytes; private bool _updating;
        public Point RasterScale { get; private set; } = new(1, 1);
        public void RasterizeContent(Point scale, Action<IDrawingContext> painter) => UpdateCore(Bounds, painter, true, scale);
        public bool IsDisposed { get; private set; }
        public long Generation { get; }
        public Rect Bounds { get; private set; }
        public Exception? LastCallbackError { get; private set; }
        public NativeLayer(AndroidRenderSurfaceHost owner, ViewGroup parent)
        {
            _owner = owner; Parent = parent; Generation = owner.Info.Generation; _scaleX = owner.Info.ScaleX; _scaleY = owner.Info.ScaleY;
            _clip = new FrameLayout(owner._view.Context!) { Clickable = false, Focusable = false, ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants };
            _clip.SetClipChildren(true); _clip.SetClipToPadding(true);
            _image = new ImageView(owner._view.Context!) { Clickable = false, Focusable = false, PivotX = 0, PivotY = 0 };
            _image.SetScaleType(ImageView.ScaleType.FitXy); _clip.AddView(_image);
            using var overlay = global::Android.Runtime.Extensions.JavaCast<ViewGroupOverlay>(parent.Overlay!);
            try { overlay.Add(_clip); RefreshClip(); }
            catch (Exception error) { DrawingSessionCleanup.Rollback(error, () => overlay.Remove(_clip), () => _clip.RemoveView(_image), _image.Dispose, _clip.Dispose); throw; }
        }
        public bool Matches(RenderSurfaceInfo info) => Generation == info.Generation && _scaleX == info.ScaleX && _scaleY == info.ScaleY;
        private void Check()
        {
            CheckThread(); if (IsDisposed) throw new ObjectDisposedException(nameof(NativeLayer));
            if (_owner._disposed || _owner._disposing || !_owner._enableDrawing || _owner._transparentOverlay ||
                !_owner.IsAvailable || !_owner.IsVisible || !Matches(_owner.Info) || !ReferenceEquals(_owner._view.Parent, Parent))
                throw new InvalidOperationException("Stale layer parent/generation/DPI.");
        }
        public void RefreshClip() => _clip.Layout(_owner._view.Left, _owner._view.Top, _owner._view.Right, _owner._view.Bottom);
        private static string Name(CompositionProperty<double> property) => property.Name switch
        { "Opacity" => "alpha", "OffsetX" => "translationX", "OffsetY" => "translationY", "ScaleX" => "scaleX", "ScaleY" => "scaleY", "RotationAngle" => "rotation", _ => throw new NotSupportedException("Unsupported native property.") };
        // Integer View.Layout must not discard Bounds' fractional physical origin.
        // Its remainder belongs to the native translation, not to logical offsets.
        private float NativeValue(CompositionProperty<double> property, double value) => (float)(property == CompositionVisual.OffsetXProperty ? _originX + value * _scaleX :
            property == CompositionVisual.OffsetYProperty ? _originY + value * _scaleY : property == CompositionVisual.RotationAngleProperty ? value * 180 / Math.PI : value);
        private double Baseline(CompositionProperty<double> property) => _values.TryGetValue(property, out var value) ? value :
            property == CompositionVisual.OpacityProperty || property == CompositionVisual.ScaleXProperty || property == CompositionVisual.ScaleYProperty ? 1 : 0;
        private void Write(CompositionProperty<double> property, double value)
        {
            var v = NativeValue(property, value);
            if (property == CompositionVisual.OpacityProperty) _image.Alpha = v;
            else if (property == CompositionVisual.OffsetXProperty) _image.TranslationX = v;
            else if (property == CompositionVisual.OffsetYProperty) _image.TranslationY = v;
            else if (property == CompositionVisual.ScaleXProperty) _image.ScaleX = v;
            else if (property == CompositionVisual.ScaleYProperty) _image.ScaleY = v;
            else if (property == CompositionVisual.RotationAngleProperty) _image.Rotation = v;
        }
        public void Update(Rect bounds, Action<IDrawingContext> painter)
            => UpdateCore(bounds, painter, false);
        public void UpdateContent(Action<IDrawingContext> painter) => UpdateCore(Bounds, painter, true);
        private void UpdateCore(Rect bounds, Action<IDrawingContext> painter, bool contentOnly, Point? rasterScale = null)
        {
            Check(); if (painter is null) throw new ArgumentNullException(nameof(painter));
            if (_updating) throw new InvalidOperationException("Nested updates are not supported.");
            if (!contentOnly && _group is not null) throw new InvalidOperationException("Cancel the group before changing its bounds; use UpdateContent to preserve playback.");
            var density = rasterScale ?? RasterScale;
            var layout = IndependentDoubleAnimation.ValidateBounds(bounds, _owner.Info);
            var info = IndependentCompositionRasterization.CaptureInfo(bounds, _owner.Info, density);
            var x = checked((int)Math.Round(bounds.X * _scaleX)); var y = checked((int)Math.Round(bounds.Y * _scaleY));
            var right = checked(x + layout.PixelWidth); var bottom = checked(y + layout.PixelHeight);
            var bytes = checked((long)info.PixelWidth * info.PixelHeight * 4);
            if (_owner._nativeLayerBytes + 2 * bytes > 64L * 1024 * 1024) throw new InvalidOperationException("Native pixel budget exceeded.");
            _owner._nativeLayerBytes += 2 * bytes; var reserved = true; _updating = true; Bitmap? next = null;
            try
            {
                next = Bitmap.CreateBitmap(info.PixelWidth, info.PixelHeight, Bitmap.Config.Argb8888!) ?? throw new InvalidOperationException("Bitmap allocation failed.");
                using (var drawing = new AndroidDrawingSession(null, info, _owner.LayoutOwner, () => { }, _owner._effectCache, _owner._effectBitmaps,
                    transparentOverlay: true, imageBitmaps: _owner._imageBitmaps, bitmapTarget: next))
                { painter(drawing.Context); Check(); }
                if (!contentOnly)
                {
                    _image.LayoutParameters = new FrameLayout.LayoutParams(layout.PixelWidth, layout.PixelHeight) { LeftMargin = x, TopMargin = y };
                    _image.Layout(x, y, right, bottom);
                    _originX = bounds.X * _scaleX - x; _originY = bounds.Y * _scaleY - y;
                    Write(CompositionVisual.OffsetXProperty, Baseline(CompositionVisual.OffsetXProperty));
                    Write(CompositionVisual.OffsetYProperty, Baseline(CompositionVisual.OffsetYProperty));
                }
                _image.SetScaleType(ImageView.ScaleType.FitXy);
                _image.SetImageBitmap(next);
                var old = _bitmap; _bitmap = next; next = null; old?.Dispose();
                _owner._nativeLayerBytes -= bytes + _bytes; reserved = false; _bytes = bytes; Bounds = bounds; RasterScale = density;
            }
            finally { if (reserved) _owner._nativeLayerBytes -= 2 * bytes; next?.Dispose(); _updating = false; }
        }
        public void SetValue(CompositionProperty<double> property, double value)
        {
            Check(); IndependentDoubleAnimation.ValidateValue(property, value); _ = Name(property);
            _group?.Dispose();
            if (_animations.TryGetValue(property, out var old)) old.Cancel(false);
            _values[property] = value; Write(property, value);
        }
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation request)
        {
            Check(); if (request is null) throw new ArgumentNullException(nameof(request)); _ = Name(request.Property);
            _group?.Dispose();
            var baseline = Baseline(request.Property);
            if (_animations.TryGetValue(request.Property, out var old)) old.Cancel(true);
            var handle = new Animation(this, request, baseline); _animations.Add(request.Property, handle);
            try { handle.Start(); return handle; }
            catch (Exception error) { DrawingSessionCleanup.Rollback(error, () => handle.Cancel(true)); throw; }
        }
        public IIndependentCompositionAnimation StartAnimationGroup(IndependentCompositionAnimationGroup group)
        {
            Check(); ArgumentNullException.ThrowIfNull(group);
            if (!OperatingSystem.IsAndroidVersionAtLeast(26)) throw new NotSupportedException("Common AnimatorSet play-time requires Android API 26+.");
            if (_updating || _group is not null || _animations.Count != 0) throw new InvalidOperationException("A group requires an idle immutable layer.");
            var plan = new AndroidCompositionGroupPlan(group, Baseline);
            var session = new AndroidCompositionGroupSession(plan, new AndroidCompositionGroupNative(this, _image));
            _group = session; session.Start(); return session;
        }
        void IAndroidCompositionGroupTarget.Check(bool threadOnly) { if (threadOnly) CheckThread(); else Check(); }
        float IAndroidCompositionGroupTarget.NativeValue(CompositionProperty<double> property, double value) => NativeValue(property, value);
        void IAndroidCompositionGroupTarget.Write(CompositionProperty<double> property, double value) => Write(property, value);
        void IAndroidCompositionGroupTarget.Remember(CompositionProperty<double> property, double value) => _values[property] = value;
        void IAndroidCompositionGroupTarget.Atomic(Action changes) => changes();
        void IAndroidCompositionGroupTarget.Retire() => Dispose();
        void IAndroidCompositionGroupTarget.Detached(AndroidCompositionGroupSession session) { if (ReferenceEquals(_group, session)) _group = null; }
        void IAndroidCompositionGroupTarget.Post(Action callback)
        { if (!_image.Post(callback)) throw new InvalidOperationException("Native completion queue rejected callback."); }
        void IAndroidCompositionGroupTarget.Report(Exception error) => LastCallbackError = error;
        public void Dispose()
        {
            CheckThread(); if (IsDisposed) return; IsDisposed = true; _owner._nativeLayers.Remove(this); _owner._nativeLayerBytes -= _bytes; _bytes = 0;
            DrawingSessionCleanup.Run(() => _group?.Dispose(),
                () => DrawingSessionCleanup.Run(_animations.Values.ToArray().Select<Animation, Action>(a => () => a.Cancel(false)).ToArray()),
                () => DrawingSessionCleanup.Run(() => { using var overlay = global::Android.Runtime.Extensions.JavaCast<ViewGroupOverlay>(Parent.Overlay!); overlay.Remove(_clip); }, () => _image.SetImageBitmap(null), () => _bitmap?.Dispose(),
                () => _clip.RemoveView(_image), _image.Dispose, _clip.Dispose)); _bitmap = null;
        }
        private sealed class Animation(NativeLayer layer, IndependentDoubleAnimation request, double baseline) : IIndependentCompositionAnimation
        {
            private ObjectAnimator? _native; private Listener? _listener;
            public bool IsCompleted { get; private set; }
            public bool IsCanceled { get; private set; }
            public bool IsPaused { get; private set; }
            public event EventHandler? Completed;
            public void Start()
            {
                _native = AndroidCompositionGroupNative.CreateCurve(layer._image, Name(request.Property), request,
                    value => layer.NativeValue(request.Property, value));
                _native.SetDuration(Math.Max(1, (long)request.Duration.TotalMilliseconds));
                var position = request.InitialPosition - request.Delay;
                _native.StartDelay = Math.Max(0, (long)-position.TotalMilliseconds);
                _native.RepeatCount = checked(request.IterationCount * (request.AutoReverse ? 2 : 1) - 1);
                _native.RepeatMode = request.AutoReverse ? ValueAnimatorRepeatMode.Reverse : ValueAnimatorRepeatMode.Restart;
                using var easing = new global::Android.Views.Animations.PathInterpolator(
                    request.Easing == CompositionEasing.EaseIn ? .55f : request.Easing == CompositionEasing.EaseOut ? .25f : request.Easing == CompositionEasing.EaseInOut ? .455f : 0,
                    request.Easing == CompositionEasing.EaseIn ? .085f : request.Easing == CompositionEasing.EaseOut ? .46f : request.Easing == CompositionEasing.EaseInOut ? .03f : 0,
                    request.Easing == CompositionEasing.EaseIn ? .68f : request.Easing == CompositionEasing.EaseOut ? .45f : request.Easing == CompositionEasing.EaseInOut ? .515f : 1,
                    request.Easing == CompositionEasing.EaseIn ? .53f : request.Easing == CompositionEasing.EaseOut ? .94f : request.Easing == CompositionEasing.EaseInOut ? .955f : 1);
                _native.SetInterpolator(easing);
                _native.AddListener(_listener = new Listener(() => layer._image.Post(Finish))); layer.Write(request.Property, request.From); _native.Start();
                if (position > TimeSpan.Zero) _native.CurrentPlayTime = (long)position.TotalMilliseconds;
            }
            private void Finish()
            {
                if (IsCanceled || IsCompleted || layer.IsDisposed) return; IsCompleted = true; IsPaused = false;
                try { DrawingSessionCleanup.Run(() => layer.Write(request.Property, request.HoldFinalValue ? request.AutoReverse ? request.From : request.To : baseline), Release); }
                catch (Exception error) { layer.LastCallbackError = error; try { layer.Dispose(); } catch { } return; }
                try { Completed?.Invoke(this, EventArgs.Empty); } catch (Exception error) { layer.LastCallbackError = error; } finally { Completed = null; }
            }
            public void Pause() { layer.Check(); if (IsCanceled || IsCompleted || IsPaused) return; _native!.Pause(); IsPaused = true; }
            public void Resume() { layer.Check(); if (IsCanceled || IsCompleted || !IsPaused) return; _native!.Resume(); IsPaused = false; }
            public void Cancel(bool restore)
            { CheckThread(); if (IsCanceled) return; IsCanceled = true; IsPaused = false; Completed = null; layer._animations.Remove(request.Property);
                DrawingSessionCleanup.Run(Release, () => { if (restore && !layer.IsDisposed) layer.Write(request.Property, baseline); }); }
            private void Release()
            { var native = _native; _native = null; var listener = _listener; _listener = null;
                DrawingSessionCleanup.Run(() => native?.RemoveAllListeners(), () => native?.Cancel(), () => native?.Dispose(), () => listener?.Dispose()); }
            public void Dispose() => Cancel(true);
            private sealed class Listener(Action ended) : AnimatorListenerAdapter
            { public override void OnAnimationEnd(Animator? animation) => ended(); }
        }
    }
}
