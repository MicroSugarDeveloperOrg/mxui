using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using Size = MicroSugar.Mxui.Size;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;

namespace Render.Registration.Tests;

[TestClass, DoNotParallelize]
public sealed partial class RenderRegistrationTests
{
    [TestMethod]
    public void MissingPairRejectsAtBuildBeforeServiceCreationAndNeverFallsBack()
    {
        var constructed = 0; var services = 0;
        var builder = ApplicationBuilder.UseMxuiApp(() => { constructed++; return new TestApp(); })
            .Use(() => { services++; return new LifeCycle(); }).UseRender(options => options.Skia = true);
        Assert.ThrowsExactly<NotSupportedException>(() => builder.Build());
        // Shared App configuration needs its instance; invalid options must still reject
        // before native service/device creation, and must never select a fallback mode.
        Assert.AreEqual(1, constructed); Assert.AreEqual(0, services);
    }
    [TestMethod]
    public void HostsAreFreshAndLazyAndOnlySelectedInitializerIsCollected()
    {
        var made = 0;
        var app = Builder().UseRender(options => {
            options.Register(new("test:software", RenderDrawingMode.Software, _ => { made++; return new FakeHost(); },
                null, new ApplicationInitialization("OnlySelected", (_, _) => Task.CompletedTask)));
            // An unselected invalid dependency must never reach the startup plan.
            options.Register(new("test:unused", RenderDrawingMode.NativeGpu, _ => throw new AssertFailedException(),
                null, new ApplicationInitialization("Unused", (_, _) => Task.CompletedTask, dependencies: new[] { "not-registered" })));
        }).Build();
        Assert.AreEqual(0, made);
        using var a = RenderApplication.For(app).CreateHost();
        using var b = RenderApplication.For(app).CreateHost();
        Assert.AreNotSame(a, b); Assert.AreEqual(2, made);
        // Plan validation runs in Build; collecting the unused initialization would already fail.
    }
    [TestMethod]
    public void TwoDRegistrationDoesNotClaimViewport3D()
    {
        var app = Builder().UseRender(options => options.Register(new("fake", RenderDrawingMode.Software, _ => new FakeHost()))).Build();
        Assert.IsNull(app.ViewHandlerProvider.CreateViewHandler<Viewport3D>());
        var handler = app.ViewHandlerProvider.CreateViewHandler<DrawingSurface>();
        Assert.IsNotNull(handler); handler.DisconnectHandler();
    }
    [TestMethod]
    public void ExplicitViewDecoratorOverridesDefaultExactlyOnce()
    {
        Exception? failure = null;
        var thread = new Thread(() => {
            try {
                var defaults = 0; var overrides = 0;
                var app = Builder().UseRender(options => options.Register(new("custom", RenderDrawingMode.Software,
                    _ => new WinFormsRenderSurfaceHost(), renderer => { defaults++; return renderer; }))).Build();
                using var firstScene = new DrawingScene();
                using var first = new DrawingContentView(firstScene);
                using var secondScene = new DrawingScene();
                using var second = new DrawingContentView(secondScene, renderer => { overrides++; return renderer; });
                Assert.AreEqual(1, defaults); Assert.AreEqual(1, overrides);
            } catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [TestMethod]
    public void SurfaceRendererPropertyRefreshDoesNotNestDefaultAdapters()
    {
        var decorated = 0;
        Builder().UseRender(options => options.Register(new("fake", RenderDrawingMode.Software,
            _ => new FakeHost(), renderer => { decorated++; return renderer; }))).Build();
        using var surface = new DrawingSurface { Renderer = new FakeRenderer() };
        surface.Handler!.UpdateValue(nameof(DrawingSurface.Renderer));
        surface.Handler.UpdateValue(nameof(DrawingSurface.Renderer));
        Assert.AreEqual(1, decorated);
        surface.Renderer = new FakeRenderer();
        Assert.AreEqual(2, decorated);
    }
    [TestMethod]
    public void ExtensionRegistrationCannotMutateProvidersAfterBuild()
    {
        ApplicationExtensionContext? captured = null;
        Builder().UseExtension<ProbeExtension>(extension => extension.Capture = context => captured = context).Build();
        Assert.IsNotNull(captured);
        Assert.ThrowsExactly<InvalidOperationException>(() => captured.RegisterInitialization(new ApplicationInitialization("Late", (_, _) => Task.CompletedTask)));
    }
    public sealed class ProbeExtension : IApplicationBuilderExtension
    {
        public Action<ApplicationExtensionContext>? Capture { get; set; }
        public Action<ApplicationExtensionContext> Compile() { var capture = Capture; return context => capture?.Invoke(context); }
    }
    [TestMethod]
    public void NativeBundleEnablesCapabilitiesAndKeepsGranularOverrides()
    {
        Exception? failure = null;
        var thread = new Thread(() => {
            try {
                var keyboard = new FakeKeyboard();
                var app = Builder().UseWinForms().UseKeyboard(() => keyboard).UseWinform().Build();
                Assert.IsFalse(app.Dispatcher.IsInvokeRequired);
                Assert.IsTrue(app.Displays.IsSupported); Assert.IsTrue(app.Clipboard.IsSupported);
                Assert.IsTrue(app.Keyboard.IsKeyDown(MicroSugar.Mxui.Input.Key.None));
                Assert.IsTrue(app.PointerMonitor.IsSupported);
                Assert.IsInstanceOfType<TextMeasurer>(app.Capabilities.Get<IMeasureCapability<TextLayoutRequest>>());
                Assert.IsInstanceOfType<ImageMeasurer>(app.Capabilities.Get<IMeasureCapability<ImageSource>>());
                var handler = app.ViewHandlerProvider.CreateViewHandler<IWindow>();
                Assert.IsNotNull(handler); handler.DisconnectHandler();
                var watch = Stopwatch.StartNew();
                for (var index = 0; index < 100; index++) Builder().UseWinForms().Build();
                watch.Stop();
                Console.WriteLine($"100 complete native bundle builds: {watch.Elapsed.TotalMilliseconds:F1} ms");
                Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(5));
            } catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [TestMethod]
    public void GranularNativeRegistrationDoesNotEnableUnrequestedCapabilities()
    {
        var app = Builder().UseKeyboard(() => new FakeKeyboard()).Build();
        Assert.IsTrue(app.Keyboard.IsSupported);
        Assert.IsFalse(app.Clipboard.IsSupported);
        Assert.IsFalse(app.Displays.IsSupported);
    }
    [TestMethod]
    public void PlatformBundleRejectsASecondPlatform()
    {
        var count = 0;
        var builder = Builder().UsePlatform("first", _ => count++).UsePlatform("first", _ => count++);
        Assert.AreEqual(1, count);
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.UsePlatform("other", _ => count++));
        Assert.AreEqual(1, count);
    }
    private sealed class FakeKeyboard : IKeyboardProvider
    {
        public bool IsSupported => true;
        public bool IsKeyDown(MicroSugar.Mxui.Input.Key key) => true;
    }
    private sealed class FakeRenderer : IRenderSurfaceRenderer
    {
        public void Attach(IRenderSurface surface) { }
        public void Resize(RenderSurfaceInfo info) { }
        public void Render(RenderFrame frame) { }
        public void Detach() { }
    }
}
