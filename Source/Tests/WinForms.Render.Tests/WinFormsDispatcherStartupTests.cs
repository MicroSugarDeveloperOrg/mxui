using System.Runtime.ExceptionServices;
using MicroSugar.Mxui.WinForms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class WinFormsDispatcherStartupTests
{
    [TestMethod]
    public void FirstBackgroundInvocationUsesTheApplicationUiThread()
        => RunApplication(queueBeforeStartup: false);

    [TestMethod]
    public void WorkPostedBeforeTheHandleExistsRunsInOrder()
        => RunApplication(queueBeforeStartup: true);

    [TestMethod]
    public void BackgroundSlicesYieldToNormalCallbacksAndPaint()
    {
        Exception? failure = null;
        var ui = new Thread(() =>
        {
            try
            {
                using var window = new InactiveForm { ShowInTaskbar = false, Width = 160, Height = 100 };
                var dispatcher = new MxuiDispatcher(window);
                var order = new List<string>();
                window.Paint += (_, _) =>
                {
                    if (order.Contains("first") && !order.Contains("paint")) order.Add("paint");
                };
                dispatcher.PostBackground(() =>
                {
                    order.Add("first");
                    dispatcher.PostBackground(() =>
                    {
                        order.Add("second");
                        window.Close();
                    });
                    window.BeginInvoke(new Action(() => order.Add("normal")));
                    window.Invalidate();
                });
                System.Windows.Forms.Application.Run(window);
                CollectionAssert.AreEqual(new[] { "first", "normal", "paint", "second" }, order);
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        Assert.IsTrue(ui.Join(TimeSpan.FromSeconds(20)), "The idle queue did not make progress.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class InactiveForm : System.Windows.Forms.Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    private static void RunApplication(bool queueBeforeStartup)
    {
        Exception? failure = null;
        var ui = new Thread(() =>
        {
            var previousApp = MxuiApplication.SharedApplication;
            var previousContext = SynchronizationContext.Current;
            try
            {
                var app = new App();
                ApplicationBuilder.UseMxuiApp(() => app).UseWinForms().Build();
                if (queueBeforeStartup)
                    app.EarlyPosts = Task.Run(app.QueueBeforeStartup).GetAwaiter().GetResult();

                Assert.IsTrue(app.RunAsync().GetAwaiter().GetResult());
                if (app.Failure is not null)
                    ExceptionDispatchInfo.Capture(app.Failure).Throw();

                if (queueBeforeStartup)
                    CollectionAssert.AreEqual(new[] { 1, 2, 3 }, app.Order);
            }
            catch (Exception error) { failure = error; }
            finally
            {
                MxuiApplication.SharedApplication = previousApp;
                SynchronizationContext.SetSynchronizationContext(previousContext);
            }
        }) { IsBackground = true };
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        Assert.IsTrue(ui.Join(TimeSpan.FromSeconds(20)), "WinForms message loop did not exit.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class App : MxuiApplication
    {
        private readonly int _uiThread = Environment.CurrentManagedThreadId;
        public Task[]? EarlyPosts { get; set; }
        public List<int> Order { get; } = new();
        public Exception? Failure { get; private set; }

        public Task[] QueueBeforeStartup()
            => new[] { Queue(1), Queue(2), Queue(3) };

        private Task Queue(int number) => Dispatcher.InvokeAsync(() =>
        {
            Assert.AreEqual(_uiThread, Environment.CurrentManagedThreadId);
            Order.Add(number);
        });

        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating()
            => Task.FromResult<IVirtualView?>(new Window { Width = 640, Height = 420 });
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);

        protected override void OnRunning() => _ = CheckAndCloseAsync();

        private async Task CheckAndCloseAsync()
        {
            try
            {
                var work = EarlyPosts is { } posts ? Task.WhenAll(posts) : Task.Run(CheckOverloadsAsync);
                await work.WaitAsync(TimeSpan.FromSeconds(8));
            }
            catch (Exception error) { Failure = error; }
            finally { System.Windows.Forms.Application.ExitThread(); }
        }

        private async Task CheckOverloadsAsync()
        {
            await Dispatcher.InvokeAsync(() => Assert.AreEqual(_uiThread, Environment.CurrentManagedThreadId));
            Assert.AreEqual(_uiThread, await Dispatcher.InvokeAsync(() => Environment.CurrentManagedThreadId));
            var asyncThread = await Dispatcher.InvokeAsync(async () =>
            {
                Assert.AreEqual(_uiThread, Environment.CurrentManagedThreadId);
                await Task.Yield();
                return Environment.CurrentManagedThreadId;
            });
            Assert.AreEqual(_uiThread, asyncThread);
        }
    }
}
