using MicroSugar.Mxui;
using MicroSugar.Mxui.HotReload;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HotReloadTests;

public sealed partial class ReloadTests
{
    [TestMethod]
    [DoNotParallelize]
    public async Task RegistrationProbeTracksTheApplicationInitializationLifetime()
    {
        var created = false;
        var application = ApplicationBuilder.UseMxuiApp(() => new ReloadRegistrationApp(app =>
        {
            var service = app.TryGetHotReload();
            Assert.IsNotNull(service);
            Assert.AreSame(service, app.GetHotReload());
            created = true;
        })).Use(() => new WindowTestLifeCycle()).UseViewHandler(() => new WindowTestProvider()).UseHotReload().Build();

        Assert.IsNull(application.TryGetHotReload());
        Assert.IsFalse(await application.RunAsync());
        Assert.IsTrue(created);
        Assert.IsNull(application.TryGetHotReload());
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => application.GetHotReload());
        Assert.AreEqual("Register UseHotReload in the Debug application builder first.", error.Message);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task ProbeWithoutRegistrationLeavesNormalStartupAvailable()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => HotReloadExtensions.TryGetHotReload(null!));
        var created = false;
        var application = ApplicationBuilder.UseMxuiApp(() => new ReloadRegistrationApp(app =>
        {
            Assert.IsNull(app.TryGetHotReload());
            created = true;
        })).Use(() => new WindowTestLifeCycle()).UseViewHandler(() => new WindowTestProvider()).Build();

        Assert.IsFalse(await application.RunAsync());
        Assert.IsTrue(created);
    }

    private sealed class ReloadRegistrationApp(Action<IMxuiApplication> onCreate) : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating()
        {
            onCreate(this);
            return Task.FromResult<IVirtualView?>(null);
        }
    }
}
