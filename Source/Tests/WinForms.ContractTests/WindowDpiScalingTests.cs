using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;

namespace WinForms.ContractTests;

[TestClass]
public class WindowDpiScalingTests
{
    private const int WmGetDpiScaledSize = 0x02E4;

    [TestMethod]
    public void TopLevelWindowLeavesCrossMonitorSizeToLinearDpiScaling() => Sta(() =>
    {
        _ = ApplicationBuilder.UseMxuiApp<TestApplication>()
            .Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider())
            .UseDispatcher<MxuiDispatcher>()
            .Build();

        using var window = new MicroSugar.Mxui.Window { Width = 1100, Height = 760 };
        var handler = (WindowHandler)window.Handler!;
        try
        {
            var form = ((PlatformView<Form>)handler.PlatformView!).View!;
            Assert.AreEqual(AutoScaleMode.None, form.AutoScaleMode);

            // WinForms 在 PerMonitorV2 跨屏前会收到此消息。返回 0 才会让 Windows
            // 根据旧/新 DPI 线性计算外窗尺寸，而不是使用 WinForms 的 AutoScaleFactor。
            foreach (var dpi in new[] { 96, 120, 144, 192 })
            {
                if (dpi == form.DeviceDpi) continue;
                var proposed = new NativeSize { Width = form.Width, Height = form.Height };
                var result = SendMessage(form.Handle, WmGetDpiScaledSize, (nint)dpi, ref proposed);
                Assert.AreEqual(nint.Zero, result, $"DPI {form.DeviceDpi} → {dpi}");
                Assert.AreEqual(form.Width, proposed.Width);
                Assert.AreEqual(form.Height, proposed.Height);
            }
        }
        finally
        {
            ((IViewHandler)handler).DisconnectHandler();
        }
    });

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width;
        public int Height;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint handle, int message, nint wParam, ref NativeSize size);

    private static void Sta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception e) { failure = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
