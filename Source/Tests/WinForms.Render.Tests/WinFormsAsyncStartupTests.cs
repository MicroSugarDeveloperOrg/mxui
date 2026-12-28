using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui.WinForms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class WinFormsAsyncStartupTests
{
    private sealed class App(string file) : MxuiApplication
    {
        public int ExpectedThread, ResumedThread;
        public bool ConstructedNativeWindow;
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override async Task<IVirtualView?> OnCreating()
        {
            using var window = new MicroSugar.Mxui.Window { Width = 500, Height = 300 };
            ConstructedNativeWindow = window.Handler?.PlatformView?.View is Form;
            await File.WriteAllTextAsync(file, "saved-before-native-loop");
            await Task.Delay(5);
            ResumedThread = Environment.CurrentManagedThreadId;
            Assert.AreEqual(ExpectedThread, ResumedThread);
            return null;
        }
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    [TestMethod]
    public void AsyncFileWriteAfterCreatingNativeWindowDoesNotRequireAMessageLoop()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previousApp = MxuiApplication.SharedApplication;
            var previousContext = SynchronizationContext.Current;
            var path = Path.Combine(Path.GetTempPath(), "mxui-winforms-startup-" + Guid.NewGuid().ToString("N") + ".txt");
            var life = new ApplicationLifeCycle();
            try
            {
                var app = new App(path) { ExpectedThread = Environment.CurrentManagedThreadId };
                ApplicationBuilder.UseMxuiApp(() => app).Use(() => life).UseDispatcher<MxuiDispatcher>()
                    .UseViewHandler(() => new ViewHandlerProvider()).Build();
                var task = app.RunAsync();
                Assert.IsTrue(task.IsCompleted, "Startup must not depend on a native loop that has not started.");
                Assert.IsFalse(task.GetAwaiter().GetResult());
                Assert.IsTrue(app.ConstructedNativeWindow);
                Assert.AreEqual(app.ExpectedThread, app.ResumedThread);
                Assert.AreEqual("saved-before-native-loop", File.ReadAllText(path));
            }
            catch (Exception error) { failure = error; }
            finally
            {
                ((IApplicationLifeCycle)life).OnStopped().GetAwaiter().GetResult();
                SynchronizationContext.SetSynchronizationContext(previousContext);
                typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previousApp);
                if (File.Exists(path)) File.Delete(path);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)), "WinForms startup thread timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
