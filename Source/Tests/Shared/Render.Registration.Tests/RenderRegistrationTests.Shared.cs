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


public sealed partial class RenderRegistrationTests
{
    private static ApplicationBuilder Builder() => ApplicationBuilder.UseMxuiApp<TestApp>().Use(() => new LifeCycle());
    private sealed class TestApp : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private sealed class LifeCycle : IApplicationLifeCycle
    {
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public void RequestShutdown() { }
    }
    private sealed class FakeHost : IRenderSurfaceHost, IRenderSurface
    {
        public IRenderSurface Surface => this;
        public IPlatformView PlatformView { get; } = new PlatformView(new object(), 0, () => { });
        public bool IsVisible => false;
        public bool IsAvailable => false;
        public RenderSurfaceInfo Info { get; } = new(new Size(10, 10), 10, 10, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => null;
        public event EventHandler? StateChanged { add { } remove { } }
        public event EventHandler? Frame { add { } remove { } }
        public void SetFrame(Rect rect) { }
        public void RequestFrame() { }
        public void CancelFrame() { }
        public void Dispose() { }
    }
}
