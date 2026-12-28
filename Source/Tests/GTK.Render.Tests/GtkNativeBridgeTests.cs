using MicroSugar.Mxui.GTK;
using N = MicroSugar.Mxui.GTK.Native.Gtk;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class GtkNativeBridgeTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void TypedViewsShareNativeWidgetsAndRouteEvents()
    {
        Gtk3DpiInterop.TryEnablePerMonitorAwareness();
        try { Gtk.Application.Init(); }
        catch (DllNotFoundException error) { Assert.Inconclusive(error.Message); }
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp(() => new App())
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var window = new Window { Title = "窗口" };
            using var button = new Button { Content = "执行" };
            using var label = new TextBlock { Text = "文字" };
            using var entry = new TextBox { Text = "输入" };
            using var embedded = new Embedded();
            Assert.AreEqual("窗口", ((WindowHandler)window.Handler!).PlatformView!.View!.Title);
            Assert.AreEqual("文字", ((TextBlockHandler)label.Handler!).PlatformView!.View!.Text);
            var native = ((ButtonHandler)button.Handler!).PlatformView!.View!;
            Assert.AreEqual(native.Handle, ((Gtk.Button)button.Handler!.PlatformView!.View!).Handle);
            Assert.AreEqual("执行", native.Label);
            var clicks = 0;
            button.Click += (_, _) => clicks++;
            native.Click();
            Assert.AreEqual(1, clicks);
            var editor = ((TextBoxHandler)entry.Handler!).PlatformView!.View!;
            Assert.AreEqual("输入", editor.Text);
            editor.Text = "更新";
            Assert.AreEqual("更新", entry.Text);
            var layout = (MicroSugar.Mxui.GTK.Layout)embedded.Handler!.PlatformView!.View!;
            Assert.AreEqual(embedded.Child!.Handle, layout.Children.Single().Handle);
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    sealed class Embedded : NativeViewHost
    {
        public N.Label? Child { get; private set; }
        protected override object CreateNativeViewCore() => Child = new N.Label { Text = "嵌入" };
        protected override void DestroyNativeViewCore(object nativeView) => ((N.Widget)nativeView).Dispose();
    }

    sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
