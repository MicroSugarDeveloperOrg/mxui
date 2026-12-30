using MicroSugar.Mxui.Headless;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class HeadlessSessionTests
{
    sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(new Window());
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        internal bool Stopped { get; private set; }
        protected override async Task<bool> OnStopped()
        {
            await Task.Yield();
            return Stopped = true;
        }
    }

    [TestMethod]
    public async Task DialogsSeparateKindsAndRecordUnansweredRequests()
    {
        await using var session = HeadlessSession.Start<App>();
        await session.Dispatch(async () =>
        {
            var app = (App)session.Application;
            var d = session.Dialogs;
            string[] folders = ["one", "two"];
            d.Enqueue(FileDialogMode.SelectFolder, folders);
            folders[0] = "modified";
            d.Enqueue(MessageBoxResult.Yes);
            d.Enqueue(FileDialogMode.Save);
            Assert.IsTrue((await app.FileDialogs.ShowAsync(new()))!.IsCanceled);
            Assert.AreEqual(MessageBoxResult.Yes, await app.MessageBoxes.ShowAsync(new() { Buttons = MessageBoxButtons.YesNo }));
            var selection = await app.FileDialogs.ShowAsync(new() { Mode = FileDialogMode.SelectFolder, AllowMultiple = true });
            CollectionAssert.AreEqual(new[] { "one", "two" }, selection!.Files.Select(f => f.Path).ToArray());
            Assert.IsTrue((await app.FileDialogs.ShowAsync(new() { Mode = FileDialogMode.Save }))!.IsCanceled);
            Assert.AreEqual(MessageBoxResult.Cancel, await app.MessageBoxes.ShowAsync(new()));
            CollectionAssert.AreEqual(new[] { false, true, true, true, false }, d.Requests.Select(r => r.WasQueued).ToArray());
        });
    }

    [TestMethod]
    public async Task TwoWindowsCanVetoThenClose()
    {
        await using var session = HeadlessSession.Start<App>();
        await session.Dispatch(async () =>
        {
            var thread = Environment.CurrentManagedThreadId;
            await Task.Yield();
            Assert.AreEqual(thread, Environment.CurrentManagedThreadId);
            var main = session.Windows.Single();
            var second = new Window();
            second.Show();
            Assert.AreEqual(2, session.Windows.Count);
            var veto = true;
            second.Closing += (_, e) => e.Cancel = veto;
            second.Close();
            Assert.AreEqual(2, session.Windows.Count);
            veto = false;
            second.Close();
            Assert.AreSame(main, session.Windows.Single());
        });
    }

    [TestMethod]
    public async Task WindowInputAndSessionIsolation()
    {
        var previous = MxuiApplication.SharedApplication;
        App owner;
        await using (var session = HeadlessSession.Start<App>(b => b.UseHeadless(o => { o.SystemTheme = ThemeVariant.Dark; o.Scale = 2; })))
        {
            owner = (App)session.Application;
            await session.Dispatch(async () =>
            {
                Assert.AreEqual(ThemeVariant.Dark, ((App)session.Application).ActualThemeVariant);
                await session.Application.Clipboard.SetTextAsync("local");
                var box = new DrawingTextBox();
                using var scene = new DrawingScene { Content = box };
                var grid = new Grid();
                grid.Children.Add(new DrawingContentView(scene));
                var window = new Window { Content = grid };
                window.Show();
                Assert.AreEqual(2f, window.GetDisplayDensity());
                Assert.AreEqual(2f, window.GetCurrentDisplay()!.Density);
                window.Click(box);
                window.KeyTextInput("测试");
                session.RunFrame();
                Assert.AreEqual("测试", box.Text);
                window.Close();
                Assert.IsFalse(scene.IsPresentationLoaded);
            });
        }
        Assert.IsTrue(owner.Stopped);
        Assert.AreSame(previous, MxuiApplication.SharedApplication);
        await using var next = HeadlessSession.Start(() => ApplicationBuilder.UseMxuiApp<App>());
        Assert.IsNull(await next.Dispatch(() => next.Application.Clipboard.GetTextAsync()));
    }

    private sealed class SnapshotMeasurement : IMeasureCapability<TextLayoutRequest>, IDrawingSnapshotFeature, ITextLayoutProvider
    {
        private readonly IDrawingSnapshotFeature _backend = TestSnapshots.Create();
        private readonly ITextLayoutProvider _provider;
        public SnapshotMeasurement()
        {
            if (!((DrawingSnapshotBackend)_backend).TryGetTextLayoutProvider(1, out var provider) || provider is null)
                throw new InvalidOperationException("Text layout is required for this test.");
            _provider = provider;
        }
        public bool IsSupported => true;
        public Size Measure(TextLayoutRequest request)
        {
            using var layout = CreateTextLayout(request);
            return layout.Metrics.Size;
        }
        public TextLayout CreateTextLayout(TextLayoutRequest request) => _provider.CreateTextLayout(request);
        public ITextFormatter CreateTextFormatter(TextLayoutRequest request) => _provider.CreateTextFormatter(request);
        public DrawingImage Capture(RenderSurfaceInfo info, Action<IDrawingContext> painter) => _backend.Capture(info, painter);
    }

    [TestMethod]
    public async Task NativeSubstitutesRaiseEventsAndRenderPlaceholders()
    {
        await using var session = HeadlessSession.Start<App>(b => b.UseCapability<IMeasureCapability<TextLayoutRequest>>(() => new SnapshotMeasurement()));
        await session.Dispatch(() =>
        {
            var clicks = 0;
            var button = new Button { Width = 80, Height = 40 };
            button.Click += (_, _) => clicks++;
            var window = new Window { Content = button, Width = 200, Height = 100 };
            window.Show();
            HeadlessNative.Click(button);
            button.IsEnabled = false;
            HeadlessNative.Click(button);
            Assert.AreEqual(1, clicks);
            var input = new TextBox { MaxLength = 2 };
            HeadlessNative.SetText(input, "A😀");
            input.IsReadOnly = true;
            HeadlessNative.SetText(input, "no");
            Assert.AreEqual("A", input.Text);
            Assert.IsTrue(window.CaptureFrame().CopyRgba32Pixels().Contains((byte)190));
            window.Close();
            return Task.CompletedTask;
        });
    }

    private sealed class WaitingApp : MxuiApplication
    {
        internal static TaskCompletionSource<bool> Stopping = new();
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(new Window());
        protected override Task<bool> OnStopping() => Stopping.Task;
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ASessionThatDoesNotStopReportsTheFirstErrorAndDoesNotBlockLaterSessions()
    {
        var timeout = HeadlessSession.StopTimeout;
        HeadlessSession.StopTimeout = TimeSpan.FromMilliseconds(500);
        WaitingApp.Stopping = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var session = HeadlessSession.Start<WaitingApp>();
            var first = new InvalidOperationException("first");
            Assert.AreSame(first, await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => session.Dispatch(() => throw first)));
            var error = await Assert.ThrowsExactlyAsync<TimeoutException>(() => session.DisposeAsync().AsTask());
            Assert.AreSame(first, error.InnerException);
            Assert.ThrowsExactly<InvalidOperationException>(() => HeadlessSession.Start<App>());
            WaitingApp.Stopping.SetResult(true);
            await session.DisposeAsync();
            await using var next = HeadlessSession.Start<App>();
            Assert.AreEqual(1, next.Windows.Count);
        }
        finally
        {
            WaitingApp.Stopping.TrySetResult(true);
            HeadlessSession.StopTimeout = timeout;
        }
    }
}
