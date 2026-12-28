using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public enum DrawingImageLoadState { Empty, Loading, Ready, Failed }

/// <summary>A handler-free image control. The shared <see cref="ImageSource"/> describes where
/// the image comes from; decoding and pixel lifetime remain drawing-only concerns.</summary>
public partial class DrawingImageView : DrawingTemplatedControl, IDrawingImageView, IDrawingSemanticElement, IDrawingSemanticVisibility, IDrawingWindowInputGeometrySource
{
    public static readonly BindableProperty<DrawingImageView, ImageSource?> SourceProperty =
        BindableProperty<DrawingImageView, ImageSource?>.Create(nameof(Source), null,
            propertyChanged: static (view, _, _) => view.ForgetDecodedImage(),
            options: BindablePropertyOptions.AffectsMeasure);

    public static readonly BindableProperty<DrawingImageView, ImageStretch> StretchProperty =
        BindableProperty<DrawingImageView, ImageStretch>.Create(nameof(Stretch), ImageStretch.Uniform,
            validateValue: static (_, value) => value is ImageStretch.None or ImageStretch.Fill or
                ImageStretch.Uniform or ImageStretch.UniformToFill,
            options: BindablePropertyOptions.AffectsMeasure);

    public static readonly BindableProperty<DrawingImageView, ImageSampling> SamplingProperty =
        BindableProperty<DrawingImageView, ImageSampling>.Create(nameof(Sampling), ImageSampling.Linear,
            validateValue: static (_, value) => value is ImageSampling.Linear or ImageSampling.Nearest or ImageSampling.HighQuality,
            options: BindablePropertyOptions.AffectsRender);

    public static readonly BindableProperty<DrawingImageView, string?> AlternativeTextProperty =
        BindableProperty<DrawingImageView, string?>.Create(nameof(AlternativeText), null,
            options: BindablePropertyOptions.AffectsRender);

    public static readonly BindableProperty<DrawingImageView, bool> IsDecorativeProperty =
        BindableProperty<DrawingImageView, bool>.Create(nameof(IsDecorative), false,
            options: BindablePropertyOptions.AffectsRender);

    public static readonly BindableProperty<DrawingImageView, bool> LoadAsynchronouslyProperty =
        BindableProperty<DrawingImageView, bool>.Create(nameof(LoadAsynchronously), false,
            propertyChanged: static (view, _, _) => view.ForgetDecodedImage(),
            options: BindablePropertyOptions.AffectsMeasure);

    public static readonly BindableProperty<DrawingImageView, int> DecodePixelWidthProperty =
        BindableProperty<DrawingImageView, int>.Create(nameof(DecodePixelWidth), 0,
            validateValue: static (_, value) => value >= 0,
            propertyChanged: static (view, _, _) => view.ForgetDecodedImage(),
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingImageView, int> DecodePixelHeightProperty =
        BindableProperty<DrawingImageView, int>.Create(nameof(DecodePixelHeight), 0,
            validateValue: static (_, value) => value >= 0,
            propertyChanged: static (view, _, _) => view.ForgetDecodedImage(),
            options: BindablePropertyOptions.AffectsMeasure);

    private IDrawingImageSourceLoader? _sourceLoader;
    private DrawingImage? _decoded;
    private readonly DrawingImageInputRegion _inputGeometry = new();
    public WindowInputRegion GetWindowInputGeometry(byte alphaThreshold)
    {
        var image = IsGenerating ? null : EnsureDecoded();
        if (image is not null && ColorAdjustment is { } adjustment) image = adjustment.Apply(image);
        return _inputGeometry.Get(image, new Size(LayoutRect.Width, LayoutRect.Height), Stretch, alphaThreshold, EffectiveSampling, CornerRadius);
    }
    private ImageSource? _decodedSource;
    private IDrawingImageSourceLoader? _decodedLoader;
    private IDrawingImageResourceHost? _scene;
    private IMxuiDispatcher? _loadDispatcher;
    private CancellationTokenSource? _loadCancellation;
    private DrawingImageCache.Lease? _sharedLoadLease;
    private ImageSource? _pendingSource, _failedSource;
    private IDrawingImageSourceLoader? _pendingLoader, _failedLoader;
    private long _loadVersion;

    public ImageSource? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public ImageStretch Stretch { get => GetValue(StretchProperty); set => SetValue(StretchProperty, value); }
    public static readonly BindableProperty<DrawingImageView, StretchDirection> StretchDirectionProperty =
        BindableProperty<DrawingImageView, StretchDirection>.Create(nameof(StretchDirection), StretchDirection.Both,
            validateValue: static (_, value) => value is StretchDirection.UpOnly or StretchDirection.DownOnly or StretchDirection.Both, options: BindablePropertyOptions.AffectsRender);
    /// <summary>Limits the stretch to enlarging (UpOnly) or shrinking (DownOnly) the image.</summary>
    public StretchDirection StretchDirection { get => GetValue(StretchDirectionProperty); set => SetValue(StretchDirectionProperty, value); }
    public ImageSampling Sampling { get => GetValue(SamplingProperty); set => SetValue(SamplingProperty, value); }
    /// <summary>Sampling used to draw: its own Sampling, or the inherited RenderOptions.BitmapInterpolationMode when Sampling is unset.</summary>
    internal ImageSampling EffectiveSampling => GetValueSource(SamplingProperty) is ValueSource.Default or ValueSource.Theme && GetValue(DrawingRenderOptions.BitmapInterpolationModeProperty) is { } inherited ? inherited : Sampling;
    public string? AlternativeText { get => GetValue(AlternativeTextProperty); set => SetValue(AlternativeTextProperty, value); }
    public bool IsDecorative { get => GetValue(IsDecorativeProperty); set => SetValue(IsDecorativeProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Image;
    public string? SemanticName => AlternativeText;
    public bool IsSemanticVisible => !IsDecorative && !string.IsNullOrWhiteSpace(AlternativeText);
    public bool IsSemanticEnabled => !IsDisposed;
    public bool InvokeSemantic() => OpenPreview();
    /// <summary>Optional upper bound for retained decoded pixels; zero leaves this axis unconstrained.</summary>
    public int DecodePixelWidth { get => GetValue(DecodePixelWidthProperty); set => SetValue(DecodePixelWidthProperty, value); }
    public int DecodePixelHeight { get => GetValue(DecodePixelHeightProperty); set => SetValue(DecodePixelHeightProperty, value); }

    /// <summary>Optional guard for synchronous encoded-byte reads; zero preserves the legacy unlimited mode.
    /// Unknown-length streams are rejected when this guard is enabled.</summary>
    public long SynchronousDecodeLimitBytes
    {
        get => _synchronousDecodeLimitBytes;
        set { if (value < 0) throw new ArgumentOutOfRangeException(nameof(value)); _synchronousDecodeLimitBytes = value; }
    }
    private long _synchronousDecodeLimitBytes;

    /// <summary>Opt in to non-blocking loading. The selected loader must implement
    /// <see cref="IAsyncDrawingImageSourceLoader"/>. Synchronous loading remains the default.</summary>
    public bool LoadAsynchronously
    { get => GetValue(LoadAsynchronouslyProperty); set => SetValue(LoadAsynchronouslyProperty, value); }

    /// <summary>Optional UI dispatcher for asynchronous completion. In an application, its
    /// registered dispatcher is used by default. Standalone controls must provide one.</summary>
    public IMxuiDispatcher? LoadDispatcher
    {
        get => _loadDispatcher;
        set
        {
            if (ReferenceEquals(_loadDispatcher, value)) return;
            _loadDispatcher = value;
            if (_loadCancellation is null) return;
            CancelPendingLoad();
            InvalidateMeasure();
        }
    }

    /// <summary>The most recent asynchronous request, completed after its UI update.
    /// Failures are reported through <see cref="LoadError"/>, not by faulting this task.</summary>
    public Task LoadTask { get; private set; } = Task.CompletedTask;
    public Exception? LoadError { get; private set; }
    private static readonly BindablePropertyKey<DrawingImageView, DrawingImageLoadState> LoadStateKey = BindableProperty<DrawingImageView, DrawingImageLoadState>.CreateReadOnly(nameof(LoadState), DrawingImageLoadState.Empty, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingImageView, DrawingImageLoadState> LoadStateProperty = LoadStateKey.BindableProperty;
    public DrawingImageLoadState LoadState => GetValue(LoadStateProperty);
    public event EventHandler? LoadStateChanged;

    private void SetLoadState(DrawingImageLoadState state)
    {
        if (LoadState == state) return;
        SetValue(LoadStateKey, state);
        RaisePropertyChanged(nameof(LoadError)); RaisePropertyChanged(nameof(IsUsingFallback));
        _openPreview?.RaiseCanExecuteChanged();
        LoadStateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Retry a failed load without changing the source or loader.</summary>
    public void RetryLoad()
    {
        if (IsDisposed) return;
        ForgetDecodedImage();
        InvalidateMeasure();
    }

    /// <summary>Optional control-specific reader, overriding the nearest scene's reader.
    /// Neither the control nor scene chooses an implicit decoder or resource root.</summary>
    public IDrawingImageSourceLoader? SourceLoader
    {
        get => _sourceLoader;
        set
        {
            if (ReferenceEquals(_sourceLoader, value)) return;
            _sourceLoader = value;
            ForgetDecodedImage();
            InvalidateMeasure();
        }
    }

    private void CancelPendingLoad()
    {
        _loadVersion++;
        var cancellation = _loadCancellation;
        _loadCancellation = null;
        var sharedLease = _sharedLoadLease;
        _sharedLoadLease = null;
        sharedLease?.Dispose();
        if (cancellation is not null)
        {
            // A third-party loader may throw from a cancellation registration. The old
            // request is already invalidated by the version; it must not block a new one.
            try { cancellation.Cancel(); }
            catch (AggregateException) { }
            catch (ObjectDisposedException) { }
        }
        // The observer owns disposal after the loader has finished.
        _pendingSource = null; _pendingLoader = null;
        if (cancellation is not null)
        {
            LoadTask = Task.CompletedTask;
            SetLoadState(_decoded is null ? DrawingImageLoadState.Empty : DrawingImageLoadState.Ready);
        }
    }

    private void ForgetDecodedImage()
    {
        _inputGeometry.Clear();
        var cleanup = new DrawingNotificationBatch(); cleanup.Run(CancelPendingLoad);
        _failedSource = null; _failedLoader = null;
        _primaryFailedSource = null;
        _failureWasHandled = false;
        _decoded = null; _decodedSource = null; _decodedLoader = null;
        LoadError = null;
        cleanup.Run(() => SetLoadState(DrawingImageLoadState.Empty)); cleanup.ThrowIfAny();
    }

    private IDrawingImageResourceHost? FindScene()
    {
        for (var ancestor = VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
            if (ancestor is IDrawingImageResourceHost scene) return scene;
        return null;
    }

    private void RefreshSceneSubscription()
    {
        var scene = FindScene();
        if (ReferenceEquals(_scene, scene)) return;
        // A local loader can still share an in-flight decode through the old host's
        // cache. Release that lease before attaching to the new host.
        var restartPendingLoad = _sourceLoader is null || _sharedLoadLease is not null;
        if (_scene is not null) _scene.ImageSourceLoaderChanged -= SceneLoaderChanged;
        _scene = scene;
        if (_scene is not null) _scene.ImageSourceLoaderChanged += SceneLoaderChanged;
        if (restartPendingLoad)
        {
            // Detaching does not discard immutable decoded pixels. A different inherited
            // loader will be detected by the cache key when the control is reattached.
            CancelPendingLoad();
            InvalidateMeasure();
        }
    }

    private void SceneLoaderChanged(object? sender, EventArgs e)
    {
        if (_sourceLoader is not null || IsDisposed) return;
        var cleanup = new DrawingNotificationBatch(); cleanup.Run(ForgetDecodedImage);
        cleanup.Run(InvalidateMeasure); cleanup.ThrowIfAny();
    }

    public override void OnAncestryChanged()
    {
        var cleanup = new DrawingNotificationBatch(); cleanup.Run(RefreshSceneSubscription);
        cleanup.Run(base.OnAncestryChanged); cleanup.ThrowIfAny();
    }

    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    {
        if (e.NewRoot is null)
        { ClosePreview(); if (_activePreview is { } preview && ReferenceEquals(preview.PlacementTarget, this)) preview.PlacementTarget = null; CancelPendingLoad(); }
        base.OnVisualRootChanged(e);
        if (e.NewRoot is not null && _decoded is null) InvalidateMeasure();
        if (e.NewRoot is not null && IsPreviewOpen) OpenPreview();
    }

    private IDrawingImageSourceLoader? ResolveLoader()
    {
        RefreshSceneSubscription();
        if (SourceLoader is { } local) return local;
        return _scene?.ImageSourceLoader;
    }

    private DrawingImage? EnsureDecoded(bool measuring = false)
    {
        var source = EffectiveSource;
        if (source is null) return null;
        var loader = ResolveLoader();
        if (loader is null)
        {
            // A tree can be measured before it joins its scene (a restored page scrolled
            // into view, prefetching). The inherited loader is not known yet; attaching
            // invalidates measure (OnAncestryChanged) and loads then. A mounted view
            // without a loader, and painting without one, remain configuration errors.
            if (measuring && _scene is null && VisualRoot is null) return null;
            throw new NotSupportedException("DrawingImageView requires an explicit control or scene image-source loader.");
        }
        if (_decoded is not null && _decodedSource == source && ReferenceEquals(_decodedLoader, loader))
            return _decoded;
        if ((_failureWasHandled || IsFaultTolerant || FallbackSource is not null) && _failedSource == source && ReferenceEquals(_failedLoader, loader)) return null;
        if ((LoadAsynchronously || loader is IAsyncOnlyDrawingImageSourceLoader) && _pendingSource == source && ReferenceEquals(_pendingLoader, loader))
            return null;
        if (_scene?.ImageCache.TryGet(loader, source, DecodePixelWidth, DecodePixelHeight, out var cached) == true && cached is not null)
        {
            _decoded = cached; _decodedSource = source; _decodedLoader = loader;
            SetLoadState(DrawingImageLoadState.Ready);
            return cached;
        }
        if ((DecodePixelWidth != 0 || DecodePixelHeight != 0) && loader is not ISizedDrawingImageSourceLoader)
            throw new NotSupportedException("Bounded image decoding requires a size-aware image-source loader.");
        if (LoadAsynchronously || loader is IAsyncOnlyDrawingImageSourceLoader)
        {
            if (loader is not IAsyncDrawingImageSourceLoader asyncLoader)
                throw new NotSupportedException("Asynchronous DrawingImageView loading requires an asynchronous image-source loader.");
            if (_failedSource == source && ReferenceEquals(_failedLoader, loader)) return null;
            StartLoad(asyncLoader, source, loader);
            return null;
        }
        DrawingImage decoded;
        try
        {
            EnforceSynchronousLimit(source);
            decoded = (loader is ISizedDrawingImageSourceLoader sized
                ? sized.Load(source, DecodePixelWidth, DecodePixelHeight) : loader.Load(source)) ??
                throw new InvalidOperationException("The drawing image loader returned null.");
        }
        catch (Exception error)
        {
            _failedSource = source; _failedLoader = loader;
            LoadError = error;
            if (source == Source && FallbackSource is not null && FallbackSource != Source)
            { _primaryFailedSource = Source; return EnsureDecoded(); }
            SetLoadState(DrawingImageLoadState.Failed);
            if (!IsFaultTolerant && FallbackSource is null) throw;
            _failureWasHandled = true;
            return null;
        }
        _decoded = decoded;
        _decodedSource = source;
        _decodedLoader = loader;
        _scene?.ImageCache.Store(loader, source, DecodePixelWidth, DecodePixelHeight, decoded);
        LoadError = null;
        SetLoadState(DrawingImageLoadState.Ready);
        return decoded;
    }

    private void EnforceSynchronousLimit(ImageSource source)
    {
        if (SynchronousDecodeLimitBytes == 0) return;
        long? count = source.ByteLength;
        if (count is null && source.Stream is { } stream)
            count = stream.CanSeek ? stream.Length - stream.Position : null;
        if (count is null && source.ToLocalFilePath() is { } path)
            count = new System.IO.FileInfo(path).Length;
        if (count is null || count > SynchronousDecodeLimitBytes)
            throw new InvalidOperationException("This image exceeds the synchronous decode policy; enable asynchronous loading.");
    }

    private void StartLoad(IAsyncDrawingImageSourceLoader asyncLoader, ImageSource source,
        IDrawingImageSourceLoader loader)
    {
        var dispatcher = LoadDispatcher ?? (MxuiApplication.IsInitialized
            ? MxuiApplication.SharedApplication.Dispatcher : null);
        if (dispatcher is null)
            throw new InvalidOperationException("Asynchronous DrawingImageView loading requires a UI dispatcher.");
        // The drawing tree is UI-thread only. Checking here also lets dispatchers with a
        // lazy UI-owned marshal handle (notably WinForms) initialize it before the decoder
        // finishes on a worker thread and tries to post its completion.
        if (dispatcher.IsInvokeRequired)
            throw new InvalidOperationException("Asynchronous DrawingImageView loading must start on the UI thread.");
        CancelPendingLoad();
        _decoded = null; _decodedSource = null; _decodedLoader = null;
        var cancellation = new CancellationTokenSource();
        var version = _loadVersion;
        var decodeWidth = DecodePixelWidth;
        var decodeHeight = DecodePixelHeight;
        _loadCancellation = cancellation;
        _pendingSource = source;
        _pendingLoader = loader;
        if (_scene is not null && source.Stream is null)
            _sharedLoadLease = _scene.ImageCache.AcquireAsync(loader, source,
                decodeWidth, decodeHeight,
                token => asyncLoader is ISizedDrawingImageSourceLoader sized
                    ? sized.LoadAsync(source, decodeWidth, decodeHeight, token)
                    : asyncLoader.LoadAsync(source, token));
        SetLoadState(DrawingImageLoadState.Loading);
        LoadTask = ObserveLoadAsync(asyncLoader, source, loader, dispatcher, cancellation, version,
            decodeWidth, decodeHeight, _sharedLoadLease?.Task);
    }

    private async Task ObserveLoadAsync(IAsyncDrawingImageSourceLoader asyncLoader,
        ImageSource source, IDrawingImageSourceLoader loader, IMxuiDispatcher dispatcher,
        CancellationTokenSource cancellation, long version, int decodeWidth, int decodeHeight,
        Task<DrawingImage>? sharedTask)
    {
        try
        {
            var image = await (sharedTask ?? (asyncLoader is ISizedDrawingImageSourceLoader sized
                ? sized.LoadAsync(source, decodeWidth, decodeHeight, cancellation.Token)
                : asyncLoader.LoadAsync(source, cancellation.Token))).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The drawing image loader returned null.");
            // A loader may return an already-completed task. Never invalidate layout
            // reentrantly from inside the MeasureOverride that started this request.
            await Task.Yield();
            await dispatcher.InvokeAsync(() => CompleteLoad(source, loader, image, version)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error)
        {
            await Task.Yield();
            try { await dispatcher.InvokeAsync(() => FailLoad(source, loader, error, version)).ConfigureAwait(false); }
            catch { /* The dispatcher may already have shut down. Never mutate the tree off-thread. */ }
        }
        finally { cancellation.Dispose(); }
    }

    private bool IsCurrentLoad(ImageSource source, IDrawingImageSourceLoader loader, long version)
        => !IsDisposed && version == _loadVersion && EffectiveSource == source &&
            _pendingSource == source && ReferenceEquals(_pendingLoader, loader) &&
            ReferenceEquals(ResolveLoader(), loader);

    private void CompleteLoad(ImageSource source, IDrawingImageSourceLoader loader,
        DrawingImage image, long version)
    {
        if (!IsCurrentLoad(source, loader, version)) return;
        _loadCancellation = null;
        _pendingSource = null; _pendingLoader = null;
        _decoded = image; _decodedSource = source; _decodedLoader = loader;
        if (_sharedLoadLease is null)
            _scene?.ImageCache.Store(loader, source, DecodePixelWidth, DecodePixelHeight, image);
        _sharedLoadLease?.Dispose(); _sharedLoadLease = null;
        LoadError = null;
        SetLoadState(DrawingImageLoadState.Ready);
        InvalidateMeasure();
    }

    private void FailLoad(ImageSource source, IDrawingImageSourceLoader loader,
        Exception error, long version)
    {
        if (!IsCurrentLoad(source, loader, version)) return;
        _loadCancellation = null;
        _pendingSource = null; _pendingLoader = null;
        _sharedLoadLease?.Dispose(); _sharedLoadLease = null;
        _failedSource = source; _failedLoader = loader;
        _failureWasHandled = true;
        if (source == Source && FallbackSource is not null && FallbackSource != Source) _primaryFailedSource = Source;
        LoadError = error;
        SetLoadState(DrawingImageLoadState.Failed);
        InvalidateMeasure();
    }

    protected override void OnDispose()
    {
        ClosePreview(); _previewChanges?.Dispose(); _previewChanges = null; _previewCommandChanges?.Dispose(); _previewCommandChanges = null;
        if (_activePreview is { } preview && ReferenceEquals(preview.PlacementTarget, this)) preview.PlacementTarget = null;
        _ownPreview?.Dispose(); _ownPreview = null;
        if (Placeholder is IDrawingElement placeholder) placeholder.Disposed -= PlaceholderDisposed;
        var scene = _scene; _scene = null;
        var cleanup = new DrawingNotificationBatch();
        if (scene is not null) cleanup.Run(() => scene.ImageSourceLoaderChanged -= SceneLoaderChanged);
        cleanup.Run(ForgetDecodedImage); cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var image = EnsureDecoded(measuring: true);
        var chrome = base.MeasureOverride(constraint);
        var crop = image is null ? (Rect?)null : CropRect(image);
        var pixels = image is null ? Size.Zero : new Size(
            Math.Min(constraint.Width, crop?.Width ?? image.PixelWidth),
            Math.Min(constraint.Height, crop?.Height ?? image.PixelHeight));
        return new Size(Math.Max(chrome.Width, pixels.Width), Math.Max(chrome.Height, pixels.Height));
    }

    protected override void OnDraw(IDrawingContext context)
    {
        if (IsGenerating) return;
        var image = EnsureDecoded();
        if (image is null || LayoutRect.Width <= 0 || LayoutRect.Height <= 0) return;
        if (ColorAdjustment is { } adjustment) image = adjustment.Apply(image);
        if (context is not IImageDrawingContext images)
            throw new NotSupportedException("DrawingImageView requires image drawing support.");
        var bounds = new Size(LayoutRect.Width, LayoutRect.Height);
        var crop = CropRect(image);
        var projection = ImageProjection.Project(new ImageBrush(Source!, Stretch),
            crop is { } natural ? new Size(natural.Width, natural.Height) : new Size(image.PixelWidth, image.PixelHeight), bounds, StretchDirection);
        if (projection.IsDegenerate) return;
        var sourceRect = crop is { } c ? new Rect(projection.SourceRectPx.X + c.X, projection.SourceRectPx.Y + c.Y, projection.SourceRectPx.Width, projection.SourceRectPx.Height) : projection.SourceRectPx;
        using (context.Save())
        {
            context.ClipRectangle(new Rect(0, 0, bounds.Width, bounds.Height));
            if (!CornerRadius.Equals(default(CornerRadius)) &&
                (context is IRoundedRectangleClipDrawingContext || context is IPathClipDrawingContext))
                DrawingRoundedRectangle.ClipOrPath(context, new Rect(0, 0, bounds.Width, bounds.Height), CornerRadius);
            if (context is IImageSamplingDrawingContext sampled)
                sampled.DrawImage(image, sourceRect, projection.DestRectPx, EffectiveSampling);
            else if (EffectiveSampling != ImageSampling.Nearest)
                images.DrawImage(image, sourceRect, projection.DestRectPx);
            else
                throw new NotSupportedException("Drawing context does not support nearest-neighbor image sampling.");
        }
    }
}
