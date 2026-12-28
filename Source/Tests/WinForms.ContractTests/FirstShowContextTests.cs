using System.Runtime.ExceptionServices;
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;

namespace WinForms.ContractTests;

/// <summary>Awaiting in the first Shown handler must resume on the UI thread, as in every later event.</summary>
[TestClass, DoNotParallelize]
public sealed class FirstShowContextTests
{
    [TestMethod]
    public void AwaitInTheFirstShownHandlerResumesOnTheUiThread()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = MxuiApplication.SharedApplication;
            try
            {
                ApplicationBuilder.UseMxuiApp<App>().UseWinForms().Build().RunAsync().GetAwaiter().GetResult();
                Assert.AreEqual(Environment.CurrentManagedThreadId, App.Resumed);
                Assert.IsNull(SynchronizationContext.Current, "The context ends with the message loop.");
            }
            catch (Exception error) { failure = error; }
            finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(60)), "The application did not end.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class App : MxuiApplication
    {
        internal static int Resumed;
        protected override Task<IVirtualView?> OnCreating()
        {
            var window = new Window { Width = 200, Height = 120 };
            window.Shown += async (_, _) =>
            {
                var form = (System.Windows.Forms.Form)window.Handler!.PlatformView!.View!;
                await Task.Delay(20);
                Resumed = Environment.CurrentManagedThreadId;
                form.BeginInvoke(form.Close);
            };
            return Task.FromResult<IVirtualView?>(window);
        }
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
