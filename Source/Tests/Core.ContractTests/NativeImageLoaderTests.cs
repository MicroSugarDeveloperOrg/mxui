using System.Collections.Concurrent;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Loading of the native image control without a platform: order, dropped results, failures and sizes.</summary>
[TestClass]
[DoNotParallelize]
public class NativeImageLoaderTests
{
    private sealed class Loop : MxuiDispatcherBase
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly BlockingCollection<Action> _queue = new();
        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _thread;
        protected override void Post(Action action) => _queue.Add(action);
        /// <summary>Runs messages until <paramref name="done"/>.</summary>
        internal void RunUntil(Func<bool> done)
        {
            var limit = Environment.TickCount64 + 20000;
            while (!done()) { Assert.IsLessThan(limit, Environment.TickCount64, "timed out"); if (_queue.TryTake(out var action, 20)) action(); }
        }
        internal void RunQueued() { while (_queue.TryTake(out var action)) action(); }
    }

    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    private sealed class Picture(string name) { internal string Name { get; } = name; internal bool Released; }

    /// <summary>The first byte names the picture; 0 is damaged. Decoding waits for its gate when it has one.</summary>
    private sealed class Loader : NativeImageLoader<Picture>
    {
        internal readonly List<string> Shown = new();
        internal string Current => Shown.Count == 0 ? "-" : Shown[^1];
        internal readonly ConcurrentDictionary<char, ManualResetEventSlim> Gates = new();
        internal readonly ConcurrentBag<Picture> Decoded = new();
        internal int Running, MostRunning; internal bool SawUiThread; private readonly int _ui = Environment.CurrentManagedThreadId;
        protected override Picture Decode(NativeImageInput input)
        {
            var now = Interlocked.Increment(ref Running); int most; while (now > (most = Volatile.Read(ref MostRunning)) && Interlocked.CompareExchange(ref MostRunning, now, most) != most) { }
            try
            {
                if (Environment.CurrentManagedThreadId == _ui) SawUiThread = true;
                var name = (char)input.ReadAllBytes()[0]; if (Gates.TryGetValue(name, out var gate)) gate.Wait(20000);
                if (name == 0) throw new InvalidDataException("damaged");
                var picture = new Picture(name.ToString()); Decoded.Add(picture); return picture;
            }
            finally { Interlocked.Decrement(ref Running); }
        }
        protected override void Show(Picture? image) => Shown.Add(image?.Name ?? "-");
        protected override Size Measure(Picture image) => new(100, 50);
        protected override void Release(Picture image) { Assert.IsFalse(image.Released); image.Released = true; }
    }

    private sealed class Handler : IViewHandler, INativeImageHandler
    {
        internal readonly Loader Loader = new();
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public Size NaturalSize => Loader.NaturalSize;
        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { if (property == nameof(Image.Source)) Loader.Load((IImage)VirtualView!); }
        public void DisconnectHandler() => Loader.Clear();
        public bool Invoke(string command, object? args = null) => true;
    }

    private MxuiApplication _previous = default!;
    private Loop _loop = default!;
    private Image _image = default!;
    private Handler _handler = default!;

    [TestInitialize]
    public void Setup()
    {
        _previous = TestAppContext.EnsureInitialized(); _loop = new Loop();
        var app = new App(); app.ViewHandlerService.AppendViewHandlerProvider(_previous.ViewHandlerProvider); app.AttachDispatcherProvider(_loop); MxuiApplication.SharedApplication = app;
        _image = new Image(); _handler = new Handler(); _handler.SetVirtualView(_image); _image.Handler = _handler;
    }

    [TestCleanup]
    public void Cleanup() => MxuiApplication.SharedApplication = _previous;

    private static ImageSource Small(char name) => ImageSource.FromBytes([(byte)name]);
    private static ImageSource Large(char name) { var bytes = new byte[Loader.ImmediateLength + 1]; bytes[0] = (byte)name; return ImageSource.FromBytes(bytes); }
    private Loader Pictures => _handler.Loader;
    private Size Measure() { _image.Measure(1000, 1000); return _image.DesiredSize; }

    [TestMethod]
    public void ASmallPictureIsShownAtOnce()
    {
        _image.Source = Small('a'); CollectionAssert.AreEqual(new[] { "a" }, Pictures.Shown); Assert.AreEqual(new Size(100, 50), Measure());
        _image.Source = Small('b'); CollectionAssert.AreEqual(new[] { "a", "b" }, Pictures.Shown, "Nothing flashes in between.");
        Assert.IsTrue(Pictures.Decoded.Single(static p => p.Name == "a").Released);
        _image.Source = null; Assert.AreEqual("-", Pictures.Current); Assert.AreEqual(Size.Zero, Measure());
    }

    [TestMethod]
    [Timeout(60000)]
    public void ALargePictureLoadsInTheBackgroundAndIsDecodedOnce()
    {
        _image.Source = Small('a'); Pictures.SawUiThread = false; var gate = Pictures.Gates['b'] = new(false);
        _image.Source = Large('b');
        Assert.AreEqual("-", Pictures.Current, "The previous picture is not shown meanwhile."); Assert.AreEqual(Size.Zero, Measure());
        gate.Set(); _loop.RunUntil(() => Pictures.Current == "b");
        Assert.AreEqual(new Size(100, 50), Measure()); Assert.IsFalse(Pictures.SawUiThread); Assert.AreEqual(1, Pictures.Decoded.Count(static p => p.Name == "b"));
        _handler.UpdateValue(nameof(Image.Source)); Assert.AreEqual(1, Pictures.Decoded.Count(static p => p.Name == "b"), "Mapping the same source again does nothing.");
        _image.Width = 40; Assert.AreEqual(new Size(40, 50), Measure());
    }

    [TestMethod]
    [Timeout(60000)]
    public void ALateResultIsDropped()
    {
        var failures = 0; _image.ImageFailed += (_, _) => failures++;
        var first = Pictures.Gates['a'] = new(false); var damaged = Pictures.Gates['\0'] = new(false);
        _image.Source = Large('a'); _image.Source = Large('\0'); _image.Source = Large('c'); _loop.RunUntil(() => Pictures.Current == "c");
        first.Set(); damaged.Set(); _loop.RunUntil(() => Pictures.Running == 0 && (Pictures.Decoded.FirstOrDefault(static p => p.Name == "a")?.Released ?? true)); _loop.RunQueued();
        Assert.AreEqual("c", Pictures.Current); Assert.IsFalse(Pictures.Shown.Contains("a")); Assert.AreEqual(0, failures);

        var gate = Pictures.Gates['d'] = new(false); _image.Source = Large('d'); _handler.DisconnectHandler(); gate.Set();
        _loop.RunUntil(() => Pictures.Running == 0); Thread.Sleep(50); _loop.RunQueued(); Assert.AreEqual("-", Pictures.Current);
        Assert.IsTrue(Pictures.Decoded.Where(static p => p.Name == "d").All(static p => p.Released));
    }

    [TestMethod]
    [Timeout(60000)]
    public void AFailureIsReportedOnceAndCanBeReplaced()
    {
        var reported = new List<ImageFailedEventArgs>(); var inside = true; var ui = Environment.CurrentManagedThreadId;
        _image.ImageFailed += (sender, args) => { Assert.AreSame(_image, sender); Assert.IsFalse(inside); Assert.AreEqual(ui, Environment.CurrentManagedThreadId); reported.Add(args); if (reported.Count == 2) _image.Source = Small('f'); };
        var small = Small('\0'); _image.Source = small; Assert.AreEqual(0, reported.Count, "Not inside the property change."); inside = false; _loop.RunQueued();
        Assert.AreEqual(1, reported.Count); Assert.AreSame(small, reported[0].Source); Assert.IsInstanceOfType<InvalidDataException>(reported[0].Error);
        Measure(); _handler.UpdateValue(nameof(Image.Source)); _loop.RunQueued(); Assert.AreEqual(1, reported.Count);
        _image.Source = Large('\0'); _loop.RunUntil(() => reported.Count == 2); Assert.AreEqual("f", Pictures.Current, "The handler's fallback is shown.");
        _image.Source = ImageSource.FromFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))); _loop.RunUntil(() => reported.Count == 3); Assert.IsInstanceOfType<FileNotFoundException>(reported[2].Error);
    }

    [TestMethod]
    public void AFailureWithoutAHandlerIsHarmless()
    { _image.Source = Small('\0'); _loop.RunQueued(); Assert.AreEqual(Size.Zero, Measure()); _image.Source = Small('a'); Assert.AreEqual("a", Pictures.Current); }

    [TestMethod]
    [Timeout(60000)]
    public void ManyPicturesDoNotOccupyEveryProcessor()
    {
        var gate = new ManualResetEventSlim(false); var handlers = new List<Handler>();
        for (var index = 0; index < 24; index++)
        {
            var handler = new Handler(); handler.Loader.Gates['x'] = gate; var image = new Image(); handler.SetVirtualView(image); image.Handler = handler; handlers.Add(handler); image.Source = Large('x');
        }
        _loop.RunUntil(() => handlers.Sum(static h => h.Loader.Running) >= 1); Thread.Sleep(100);
        Assert.IsLessThanOrEqualTo(4, handlers.Sum(static h => h.Loader.Running)); gate.Set();
        _loop.RunUntil(() => handlers.All(static h => h.Loader.Current == "x"));
    }

    [TestMethod]
    [Timeout(60000)]
    public void ABorrowedStreamIsReadOnceOnTheUiThread()
    {
        var bytes = new byte[Loader.ImmediateLength + 1]; bytes[0] = (byte)'s'; using var stream = new MemoryStream(bytes); var source = ImageSource.FromStream(stream);
        _image.Source = source; Assert.AreEqual(stream.Length, stream.Position); _loop.RunUntil(() => Pictures.Current == "s");
        _image.Source = null; _image.Source = source; _loop.RunUntil(() => Pictures.Current == "s");
    }
}
