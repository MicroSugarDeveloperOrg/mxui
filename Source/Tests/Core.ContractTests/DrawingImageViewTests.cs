using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class DrawingImageViewTests
{
    [TestMethod]
    public void ByteSourceSnapshotsInputAndOutputWithoutChangingItsHash()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ImageSource.FromBytes(null!));
        var input = new byte[] { 1, 2, 3 };
        var source = ImageSource.FromBytes(input);
        var hash = source.GetHashCode();
        input[0] = 9;
        source.Bytes![1] = 8;
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, source.Bytes);
        Assert.AreEqual(hash, source.GetHashCode());
        Assert.AreEqual(ImageSource.FromBytes(new byte[] { 1, 2, 3 }), source);
    }

    [TestMethod]
    public void CacheBudgetEvictsAndNeverCachesStreams()
    {
        var cache = new DrawingImageCache { BudgetBytes = 24 };
        var loader = new Loader(1, 1);
        var image = DrawingImage.FromRgba32(1, 1, new byte[4]);
        var first = ImageSource.FromBytes(new byte[8]);
        var second = ImageSource.FromBytes(new byte[] { 2, 2, 2, 2, 2, 2, 2, 2 });
        var third = ImageSource.FromBytes(new byte[] { 3, 3, 3, 3, 3, 3, 3, 3 });
        cache.Store(loader, first, 0, 0, image);
        cache.Store(loader, second, 0, 0, image);
        cache.Store(loader, third, 0, 0, image);
        Assert.IsFalse(cache.TryGet(loader, first, 0, 0, out _));
        Assert.IsTrue(cache.TryGet(loader, second, 0, 0, out _));
        using var stream = new MemoryStream(new byte[] { 1 });
        var streamSource = ImageSource.FromStream(stream);
        cache.Store(loader, streamSource, 0, 0, image);
        Assert.IsFalse(cache.TryGet(loader, streamSource, 0, 0, out _));
        cache.Clear();
        Assert.IsFalse(cache.TryGet(loader, second, 0, 0, out _));
    }

    [TestMethod]
    public async Task ClearingCacheDoesNotLetAnOlderInFlightDecodeOverwriteNewPixels()
    {
        var cache = new DrawingImageCache();
        var loader = new Loader(1, 1);
        var source = ImageSource.FromAsset("assets/same-name.png");
        var oldCompletion = new TaskCompletionSource<DrawingImage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var newCompletion = new TaskCompletionSource<DrawingImage>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var oldLease = cache.AcquireAsync(loader, source, 0, 0, _ => oldCompletion.Task);
        cache.Clear();
        using var newLease = cache.AcquireAsync(loader, source, 0, 0, _ => newCompletion.Task);
        var newer = DrawingImage.FromRgba32(2, 2, new byte[16]);
        newCompletion.SetResult(newer);
        Assert.AreSame(newer, await newLease.Task);
        oldCompletion.SetResult(DrawingImage.FromRgba32(3, 3, new byte[36]));
        await oldLease.Task;
        Assert.IsTrue(cache.TryGet(loader, source, 0, 0, out var cached));
        Assert.AreSame(newer, cached);
    }

    [TestMethod]
    public async Task SharedFailureIsNotCachedAndRetryStartsFreshDecode()
    {
        var cache = new DrawingImageCache();
        var loader = new Loader(1, 1);
        var source = ImageSource.FromAsset("assets/retry.png");
        var rejected = new TaskCompletionSource<DrawingImage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var starts = 0;
        using var first = cache.AcquireAsync(loader, source, 0, 0, _ => { starts++; return rejected.Task; });
        using var second = cache.AcquireAsync(loader, ImageSource.FromAsset("assets/retry.png"), 0, 0,
            _ => { starts++; return Task.FromResult(DrawingImage.FromRgba32(1, 1, new byte[4])); });
        Assert.AreEqual(1, starts);
        rejected.SetException(new InvalidOperationException("decode failed"));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => first.Task);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => second.Task);
        Assert.IsFalse(cache.TryGet(loader, source, 0, 0, out _));
        using var retry = cache.AcquireAsync(loader, source, 0, 0,
            _ => { starts++; return Task.FromResult(DrawingImage.FromRgba32(1, 1, new byte[4])); });
        await retry.Task;
        Assert.AreEqual(2, starts);
        Assert.IsTrue(cache.TryGet(loader, source, 0, 0, out _));
    }

    [TestMethod]
    public void SyncPolicyAndAsyncLoadStateAreObservable()
    {
        using var guarded = new DrawingImageView { SourceLoader = new Loader(1, 1),
            Source = ImageSource.FromBytes(new byte[8]), SynchronousDecodeLimitBytes = 4 };
        Assert.ThrowsExactly<InvalidOperationException>(() => guarded.Measure(10, 10));
        var loader = new DeferredLoader();
        using var view = new DrawingImageView { SourceLoader = loader, LoadDispatcher = new QueuedDispatcher(),
            LoadAsynchronously = true, Source = ImageSource.FromBytes(new byte[] { 1 }) };
        var states = new List<DrawingImageLoadState>();
        view.LoadStateChanged += (_, _) => states.Add(view.LoadState);
        view.Measure(10, 10);
        Assert.AreEqual(DrawingImageLoadState.Loading, view.LoadState);
        view.Source = null;
        CollectionAssert.AreEqual(new[] { DrawingImageLoadState.Loading, DrawingImageLoadState.Empty }, states);
    }

    [TestMethod]
    public void SharedSourceAndStretchContractsRemainInCore()
    {
        Assert.AreSame(typeof(IDrawingElement).Assembly, typeof(IDrawingImageView).Assembly);
        Assert.AreSame(typeof(IDrawingElement).Assembly, typeof(ImageSource).Assembly);
        Assert.AreSame(typeof(IDrawingElement).Assembly, typeof(ImageStretch).Assembly);
        Assert.AreSame(typeof(IDrawingElement).Assembly, typeof(ImageSampling).Assembly);
        Assert.AreSame(DrawingImageView.LoadAsynchronouslyProperty,
            MicroSugar.Mxui.Data.BindableProperty.FindRegistered(typeof(DrawingImageView),
                nameof(DrawingImageView.LoadAsynchronously)));
    }

    [TestMethod]
    public void NaturalMeasureAndCenteredProjectionUseDecodedPixels()
    {
        var loader = new Loader(4, 2);
        using var view = new DrawingImageView { SourceLoader = loader,
            Source = ImageSource.FromBytes(new byte[] { 1 }) };
        view.Measure(100, 100);
        Assert.AreEqual(new Size(4, 2), view.DesiredSize);
        view.Arrange(new Rect(0, 0, 8, 8));
        var context = new SampledContext();
        view.Draw(context);
        Assert.AreEqual(1, loader.Calls);
        Assert.AreEqual(new Rect(0, 0, 4, 2), context.Source);
        Assert.AreEqual(new Rect(0, 2, 8, 4), context.Destination);
        Assert.AreEqual(new Rect(0, 0, 8, 8), context.Clip);
        Assert.AreEqual(0, context.Depth);

        view.Stretch = ImageStretch.UniformToFill;
        view.Draw(context);
        Assert.AreEqual(new Rect(-4, 0, 16, 8), context.Destination);
        view.Stretch = ImageStretch.None;
        view.Draw(context);
        Assert.AreEqual(new Rect(2, 3, 4, 2), context.Destination);
        view.Stretch = ImageStretch.Fill;
        view.Draw(context);
        Assert.AreEqual(new Rect(0, 0, 8, 8), context.Destination);
        Assert.AreEqual(1, loader.Calls);
        view.ReleaseDrawingResources();
        view.Draw(context);
        Assert.AreEqual(1, loader.Calls); // Immutable decoded pixels are not host-generation resources.
    }

    [TestMethod]
    public void SourceChangeAndLoaderReplacementInvalidateDecodedImage()
    {
        var first = new Loader(3, 5);
        using var view = new DrawingImageView { SourceLoader = first,
            Source = ImageSource.FromBytes(new byte[] { 1 }) };
        view.Measure(100, 100);
        Assert.AreEqual(new Size(3, 5), view.DesiredSize);
        view.Source = ImageSource.FromBytes(new byte[] { 2 });
        view.Measure(100, 100);
        Assert.AreEqual(2, first.Calls);
        var second = new Loader(7, 9);
        view.SourceLoader = second;
        view.Measure(100, 100);
        Assert.AreEqual(new Size(7, 9), view.DesiredSize);
        view.Source = null;
        view.Measure(100, 100);
        Assert.AreEqual(Size.Zero, view.DesiredSize);
        view.Draw(new SampledContext());
        Assert.AreEqual(1, second.Calls);
    }

    [TestMethod]
    public void FailedLoadCanRetryWithoutCachingFailure()
    {
        var loader = new Loader(2, 2) { Fail = true };
        using var view = new DrawingImageView { SourceLoader = loader,
            Source = ImageSource.FromBytes(new byte[] { 1 }) };
        Assert.ThrowsExactly<InvalidOperationException>(() => view.Measure(100, 100));
        loader.Fail = false;
        view.Measure(100, 100);
        Assert.AreEqual(new Size(2, 2), view.DesiredSize);
        Assert.AreEqual(2, loader.Calls);
    }

    [TestMethod]
    public void SourceRequiresAnExplicitLoader()
    {
        using var view = new DrawingImageView { Source = ImageSource.FromBytes(new byte[] { 1 }) };
        // Measuring before the view joins a scene is provisional; painting still needs a loader.
        view.Measure(100, 100);
        Assert.AreEqual(Size.Zero, view.DesiredSize);
        Assert.AreEqual(DrawingImageLoadState.Empty, view.LoadState);
        Assert.ThrowsExactly<NotSupportedException>(() => view.Draw(new SampledContext()));
        view.SourceLoader = new Loader(2, 3);
        view.Measure(100, 100);
        Assert.AreEqual(new Size(2, 3), view.DesiredSize);
    }

    // Gallery restored its image page and measured the page before mounting it.
    [TestMethod]
    public void TreeMeasuredBeforeJoiningASceneLoadsWithTheSceneLoaderOnceMounted()
    {
        using var stack = new DrawingStack();
        using var view = new DrawingImageView { Source = ImageSource.FromBytes(new byte[] { 1 }) };
        stack.Children.Add(view);
        stack.Measure(100, 100);
        Assert.AreEqual(Size.Zero, view.DesiredSize);

        var loader = new Loader(2, 3);
        using var scene = new DrawingScene { ImageSourceLoader = loader };
        scene.Children.Add(stack);
        Assert.IsFalse(view.IsMeasureValid, "Joining the scene must remeasure the image.");
        stack.Measure(100, 100);
        Assert.AreEqual(new Size(2, 3), view.DesiredSize);
        Assert.AreEqual(DrawingImageLoadState.Ready, view.LoadState);
        Assert.AreEqual(1, loader.Calls);
    }

    [TestMethod]
    public void MountedImageWithoutAnyLoaderStillFails()
    {
        using var scene = new DrawingScene();
        using var view = new DrawingImageView { Source = ImageSource.FromBytes(new byte[] { 1 }) };
        scene.Children.Add(view);
        Assert.ThrowsExactly<NotSupportedException>(() => view.Measure(100, 100));
    }

    [TestMethod]
    public void ImageInheritsSceneLoaderAndReloadsWhenItChanges()
    {
        using var scene = new DrawingScene();
        using var view = new DrawingImageView { Source = ImageSource.FromBytes(new byte[] { 1 }) };
        scene.Children.Add(view);
        var first = new Loader(2, 3);
        scene.ImageSourceLoader = first;
        view.Measure(100, 100);
        Assert.AreEqual(new Size(2, 3), view.DesiredSize);
        var second = new Loader(5, 7);
        scene.ImageSourceLoader = second;
        view.Measure(100, 100);
        Assert.AreEqual(new Size(5, 7), view.DesiredSize);
        Assert.AreEqual(1, first.Calls);
        Assert.AreEqual(1, second.Calls);
        view.SourceLoader = first;
        view.Measure(100, 100);
        Assert.AreEqual(new Size(2, 3), view.DesiredSize);
    }

    [TestMethod]
    public void ImageUsesImageResourceHostWithoutDependingOnDrawingScene()
    {
        Assert.AreSame(typeof(DrawingImageCache).Assembly, typeof(IDrawingImageResourceHost).Assembly);
        var first = new Loader(2, 3);
        using var host = new TestImageResourceHost { ImageSourceLoader = first };
        using var view = new DrawingImageView { Source = ImageSource.FromBytes(new byte[] { 1 }) };
        host.Children.Add(view);
        view.Measure(100, 100);
        Assert.AreEqual(new Size(2, 3), view.DesiredSize);

        var second = new Loader(5, 7);
        host.ImageSourceLoader = second;
        view.Measure(100, 100);
        Assert.AreEqual(new Size(5, 7), view.DesiredSize);
        Assert.AreEqual(1, first.Calls);
        Assert.AreEqual(1, second.Calls);
    }

    [TestMethod]
    public void NearestSamplingRequiresCapabilityAndRestoresClip()
    {
        using var view = new DrawingImageView { SourceLoader = new Loader(2, 2),
            Source = ImageSource.FromBytes(new byte[] { 1 }), Sampling = ImageSampling.Nearest };
        view.Arrange(new Rect(0, 0, 8, 8));
        var basic = new BasicContext();
        Assert.ThrowsExactly<NotSupportedException>(() => view.Draw(basic));
        Assert.AreEqual(0, basic.Depth);
        var sampled = new SampledContext();
        view.Draw(sampled);
        Assert.AreEqual(ImageSampling.Nearest, sampled.Sampling);
        Assert.AreEqual(0, sampled.Depth);
        view.Sampling = (ImageSampling)99;
        view.Stretch = (ImageStretch)99;
        Assert.AreEqual(ImageSampling.Nearest, view.Sampling);
        Assert.AreEqual(ImageStretch.Uniform, view.Stretch);
    }

    [TestMethod]
    public Task AsyncSourceChangeCancelsOldRequestAndIgnoresLateResult()
        => DrawingUiThreadTest.Run(async ui =>
    {
        var loader = new DeferredLoader();
        var dispatcher = new QueuedDispatcher();
        using var view = new DrawingImageView { SourceLoader = loader, LoadDispatcher = dispatcher,
            LoadAsynchronously = true, Source = ImageSource.FromBytes(new byte[] { 1 }) };
        view.Measure(100, 100);
        Assert.AreEqual(Size.Zero, view.DesiredSize);
        var oldTask = view.LoadTask;
        view.Source = ImageSource.FromBytes(new byte[] { 2 });
        Assert.IsTrue(loader.Requests[0].Cancellation.IsCancellationRequested);
        view.Measure(100, 100);
        loader.Resolve(1, 7, 9);
        await dispatcher.RunOneAsync();
        await view.LoadTask;
        view.Measure(100, 100);
        Assert.AreEqual(new Size(7, 9), view.DesiredSize);
        Assert.AreEqual(DrawingImageLoadState.Ready, view.LoadState);
        loader.Resolve(0, 40, 50); // Even a loader that ignores cancellation cannot commit.
        await dispatcher.RunOneAsync();
        await oldTask;
        view.Measure(100, 100);
        Assert.AreEqual(new Size(7, 9), view.DesiredSize);
    });

    [TestMethod]
    public Task ConcurrentSceneImagesShareOneDecodeUntilLastSubscriberCancels()
        => DrawingUiThreadTest.Run(async ui =>
    {
        var loader = new DeferredLoader();
        var dispatcher = new QueuedDispatcher();
        var source = ImageSource.FromBytes(new byte[] { 1, 2, 3 });
        using var scene = new DrawingScene { ImageSourceLoader = loader };
        using var first = new DrawingImageView { LoadDispatcher = dispatcher,
            LoadAsynchronously = true, Source = source };
        using var second = new DrawingImageView { LoadDispatcher = dispatcher,
            LoadAsynchronously = true, Source = ImageSource.FromBytes(new byte[] { 1, 2, 3 }) };
        var ownerThread = Environment.CurrentManagedThreadId;
        var readyThreads = new List<int>();
        second.LoadStateChanged += (_, _) =>
        {
            if (second.LoadState == DrawingImageLoadState.Ready)
                readyThreads.Add(Environment.CurrentManagedThreadId);
        };
        scene.Children.Add(first); scene.Children.Add(second);
        first.Measure(10, 10); second.Measure(10, 10);
        Assert.HasCount(1, loader.Requests);
        var abandoned = first.LoadTask;
        first.Source = null;
        Assert.IsFalse(loader.Requests[0].Cancellation.IsCancellationRequested);
        loader.Resolve(0, 4, 5);
        await dispatcher.RunOneAsync();
        await dispatcher.RunOneAsync();
        await abandoned;
        await second.LoadTask;
        second.Measure(10, 10);
        Assert.AreEqual(new Size(4, 5), second.DesiredSize);
        Assert.AreEqual(DrawingImageLoadState.Ready, second.LoadState);
        CollectionAssert.AreEqual(new[] { ownerThread }, readyThreads);
        using var third = new DrawingImageView { LoadDispatcher = dispatcher,
            LoadAsynchronously = true, Source = source };
        scene.Children.Add(third);
        third.Measure(10, 10);
        Assert.AreEqual(new Size(4, 5), third.DesiredSize);
        Assert.HasCount(1, loader.Requests);

        scene.ImageCache.Clear();
        first.Source = source;
        first.Measure(10, 10);
        Assert.HasCount(2, loader.Requests);
        first.Source = null;
        Assert.IsTrue(loader.Requests[1].Cancellation.IsCancellationRequested);
        loader.Resolve(1, 4, 5); // A cancellation-ignoring loader must not refill the cache.
        await dispatcher.RunOneAsync();
    });

    [TestMethod]
    public Task AsyncFailureWaitsForExplicitRetryAndDisposeCancelsPending()
        => DrawingUiThreadTest.Run(async ui =>
    {
        var loader = new DeferredLoader();
        var dispatcher = new QueuedDispatcher();
        var view = new DrawingImageView { SourceLoader = loader, LoadDispatcher = dispatcher,
            LoadAsynchronously = true, Source = ImageSource.FromBytes(new byte[] { 1 }) };
        view.Measure(100, 100);
        loader.Reject(0);
        await dispatcher.RunOneAsync();
        await view.LoadTask;
        Assert.IsInstanceOfType<InvalidOperationException>(view.LoadError);
        Assert.AreEqual(DrawingImageLoadState.Failed, view.LoadState);
        view.Measure(100, 100);
        Assert.HasCount(1, loader.Requests);
        view.RetryLoad();
        view.Measure(100, 100);
        Assert.AreEqual(DrawingImageLoadState.Loading, view.LoadState);
        Assert.HasCount(2, loader.Requests);
        var pending = view.LoadTask;
        view.Dispose();
        Assert.IsTrue(loader.Requests[1].Cancellation.IsCancellationRequested);
        loader.Resolve(1, 2, 3);
        await dispatcher.RunOneAsync();
        await pending;
        Assert.IsNull(view.LoadError);
    });

    [TestMethod]
    public Task SceneLoaderReplacementCancelsPendingImage()
        => DrawingUiThreadTest.Run(async ui =>
    {
        var first = new DeferredLoader();
        var second = new DeferredLoader();
        var dispatcher = new QueuedDispatcher();
        using var scene = new DrawingScene { ImageSourceLoader = first };
        using var view = new DrawingImageView { LoadDispatcher = dispatcher,
            LoadAsynchronously = true, Source = ImageSource.FromBytes(new byte[] { 1 }) };
        scene.Children.Add(view);
        view.Measure(100, 100);
        var oldTask = view.LoadTask;
        scene.ImageSourceLoader = second;
        Assert.IsTrue(first.Requests[0].Cancellation.IsCancellationRequested);
        view.Measure(100, 100);
        second.Resolve(0, 5, 6);
        await dispatcher.RunOneAsync();
        await view.LoadTask;
        first.Resolve(0, 8, 9);
        await dispatcher.RunOneAsync();
        await oldTask;
        view.Measure(100, 100);
        Assert.AreEqual(new Size(5, 6), view.DesiredSize);
    });

    [TestMethod]
    public Task DetachCancelsPendingButKeepsCompletedPixelsForSameLoader()
        => DrawingUiThreadTest.Run(async ui =>
    {
        var loader = new DeferredLoader();
        var dispatcher = new QueuedDispatcher();
        using var scene = new DrawingScene { ImageSourceLoader = loader };
        using var view = new DrawingImageView { LoadDispatcher = dispatcher,
            LoadAsynchronously = true, Source = ImageSource.FromBytes(new byte[] { 1 }) };
        scene.Children.Add(view);
        view.Measure(100, 100);
        var abandoned = view.LoadTask;
        scene.Children.Remove(view);
        Assert.IsTrue(loader.Requests[0].Cancellation.IsCancellationRequested);
        scene.Children.Add(view);
        view.Measure(100, 100);
        Assert.HasCount(2, loader.Requests);
        loader.Resolve(1, 3, 4);
        await dispatcher.RunOneAsync();
        await view.LoadTask;
        loader.Resolve(0, 8, 9);
        await dispatcher.RunOneAsync();
        await abandoned;
        scene.Children.Remove(view);
        scene.Children.Add(view);
        view.Measure(100, 100);
        Assert.AreEqual(new Size(3, 4), view.DesiredSize);
        Assert.HasCount(2, loader.Requests);
    });

    [TestMethod]
    public Task MovingLocalLoaderImageBetweenHostsReleasesOldSharedLease()
        => DrawingUiThreadTest.Run(async ui =>
    {
        var loader = new DeferredLoader();
        var dispatcher = new QueuedDispatcher();
        using var firstHost = new TestImageResourceHost();
        using var secondHost = new TestImageResourceHost();
        using var view = new DrawingImageView { SourceLoader = loader, LoadDispatcher = dispatcher,
            LoadAsynchronously = true, Source = ImageSource.FromAsset("assets/move.png") };
        firstHost.Children.Add(view);
        view.Measure(100, 100);
        Assert.HasCount(1, loader.Requests);
        var abandoned = view.LoadTask;

        firstHost.Children.Remove(view);
        Assert.IsTrue(loader.Requests[0].Cancellation.IsCancellationRequested);
        secondHost.Children.Add(view);
        view.Measure(100, 100);
        Assert.HasCount(2, loader.Requests);

        loader.Resolve(1, 5, 6);
        await dispatcher.RunOneAsync();
        await view.LoadTask;
        loader.Resolve(0, 8, 9);
        await dispatcher.RunOneAsync();
        await abandoned;
        view.Measure(100, 100);
        Assert.AreEqual(new Size(5, 6), view.DesiredSize);
        Assert.IsFalse(firstHost.ImageCache.TryGet(loader, view.Source!, 0, 0, out _));
        Assert.IsTrue(secondHost.ImageCache.TryGet(loader, view.Source!, 0, 0, out _));
    });

    [TestMethod]
    public Task BackgroundImageCompletionUsesRealUiDispatcherAndDisposesOnOwnerThread()
        => DrawingUiThreadTest.Run(async dispatcher =>
    {
        var ownerThread = Environment.CurrentManagedThreadId;
        using var scene = new DrawingScene();
        var loader = new DeferredLoader();
        using var view = new DrawingImageView { SourceLoader = loader, LoadDispatcher = dispatcher,
            LoadAsynchronously = true, Source = ImageSource.FromBytes(new byte[] { 1 }) };
        var readyThreads = new List<int>();
        var disposedThread = -1;
        view.LoadStateChanged += (_, _) =>
        {
            if (view.LoadState == DrawingImageLoadState.Ready)
                readyThreads.Add(Environment.CurrentManagedThreadId);
        };
        scene.Disposed += (_, _) => disposedThread = Environment.CurrentManagedThreadId;
        scene.Children.Add(view);
        view.Measure(100, 100);
        await Task.Run(() => loader.Resolve(0, 7, 9));
        await view.LoadTask;
        view.Measure(100, 100);
        Assert.AreEqual(new Size(7, 9), view.DesiredSize);
        CollectionAssert.AreEqual(new[] { ownerThread }, readyThreads);
        scene.Dispose();
        Assert.AreEqual(ownerThread, disposedThread);
    });

    [TestMethod]
    public Task AsyncImageLoadRejectsStartingFromWorkerThread()
        => DrawingUiThreadTest.Run(async dispatcher =>
    {
        using var view = new DrawingImageView { SourceLoader = new DeferredLoader(),
            LoadDispatcher = dispatcher, LoadAsynchronously = true,
            Source = ImageSource.FromBytes(new byte[] { 1 }) };
        await Task.Run(() => Assert.ThrowsExactly<InvalidOperationException>(() => view.Measure(100, 100)));
    });

    [TestMethod]
    public void AsyncModeRequiresAsyncLoaderAndUiDispatcher()
    {
        using var wrongLoader = new DrawingImageView { LoadAsynchronously = true,
            SourceLoader = new Loader(1, 1), Source = ImageSource.FromBytes(new byte[] { 1 }) };
        Assert.ThrowsExactly<NotSupportedException>(() => wrongLoader.Measure(10, 10));
        // Provide a dispatcher explicitly rather than relying on global test order.
        using var valid = new DrawingImageView { LoadAsynchronously = true,
            SourceLoader = new DeferredLoader(), LoadDispatcher = new QueuedDispatcher(),
            Source = ImageSource.FromBytes(new byte[] { 1 }) };
        valid.Measure(10, 10);
        Assert.AreEqual(Size.Zero, valid.DesiredSize);
    }

    private sealed class TestImageResourceHost : DrawingPanel, IDrawingImageResourceHost
    {
        private IDrawingImageSourceLoader? _imageSourceLoader;
        public DrawingImageCache ImageCache { get; } = new();
        public IDrawingImageSourceLoader? ImageSourceLoader
        {
            get => _imageSourceLoader;
            set
            {
                if (ReferenceEquals(_imageSourceLoader, value)) return;
                _imageSourceLoader = value;
                ImageSourceLoaderChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public event EventHandler? ImageSourceLoaderChanged;
        public IDrawingElement? FocusedElement => null;
        public bool FocusVisible => false;
        public bool ShowAccessKeys => false;
        public bool ProcessAccessKey(string key) => false;
        public ITextClipboard? TextClipboard { get; set; }
        public IMxuiDispatcher? TextClipboardDispatcher { get; set; }
        public IDrawingElement? GetCapturedElement(int? pointerId) => null;
        protected override void OnDispose()
        {
            ImageCache.Clear();
            base.OnDispose();
        }
    }

    private sealed class DeferredLoader : IAsyncDrawingImageSourceLoader
    {
        internal sealed record Request(ImageSource Source, CancellationToken Cancellation,
            TaskCompletionSource<DrawingImage> Completion);
        public List<Request> Requests { get; } = new();
        public DrawingImage Load(ImageSource source) => throw new NotSupportedException();
        public Task<DrawingImage> LoadAsync(ImageSource source, CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<DrawingImage>(TaskCreationOptions.RunContinuationsAsynchronously);
            Requests.Add(new Request(source, cancellationToken, completion));
            return completion.Task;
        }
        public void Resolve(int index, int width, int height) => Requests[index].Completion.SetResult(
            DrawingImage.FromRgba32(width, height, new byte[width * height * 4]));
        public void Reject(int index) => Requests[index].Completion.SetException(
            new InvalidOperationException("injected async failure"));
    }

    private sealed class QueuedDispatcher : IMxuiDispatcher
    {
        private readonly int _ownerThread = Environment.CurrentManagedThreadId;
        private readonly System.Collections.Concurrent.ConcurrentQueue<(Action Action,
            TaskCompletionSource<bool> Completion)> _pending = new();
        public bool IsInvokeRequired => Environment.CurrentManagedThreadId != _ownerThread;
        private void CheckThread() => Assert.IsFalse(IsInvokeRequired, "Image queue must be pumped on its UI thread.");
        public void Invoke(Action action) { CheckThread(); action(); }
        public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
        {
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending.Enqueue((action, completion));
            return completion.Task;
        }
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public async Task RunOneAsync()
        {
            CheckThread();
            var deadline = DateTime.UtcNow.AddSeconds(5);
            (Action Action, TaskCompletionSource<bool> Completion) work;
            while (!_pending.TryDequeue(out work))
            {
                if (DateTime.UtcNow >= deadline) Assert.Fail("No image completion was dispatched.");
                await Task.Delay(1);
            }
            CheckThread();
            try { work.Action(); work.Completion.SetResult(true); }
            catch (Exception error) { work.Completion.SetException(error); throw; }
        }
    }

    private class BasicContext : IDrawingContext, IImageDrawingContext
    {
        public int Depth;
        public Rect Clip;
        public Rect Source;
        public Rect Destination;
        public IDrawingState Save() { Depth++; return new State(this); }
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) => Clip = bounds;
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void FillRectangle(Rect bounds, Color color) { }
        public void FillEllipse(Rect bounds, Color color) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        public void DrawImage(DrawingImage image, Rect source, Rect destination)
        { Source = source; Destination = destination; }
        private sealed class State(BasicContext owner) : IDrawingState
        { public void Dispose() => owner.Depth--; }
    }

    private sealed class SampledContext : BasicContext, IImageSamplingDrawingContext
    {
        public ImageSampling Sampling;
        public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
        { Sampling = sampling; DrawImage(image, source, destination); }
    }
}
