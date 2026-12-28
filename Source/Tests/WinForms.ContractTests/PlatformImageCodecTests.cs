using MicroSugar.Mxui;
using MicroSugar.Mxui.TestSupport;
using MicroSugar.Mxui.WinForms;

namespace WinForms.ContractTests;

/// <summary>Images decoded by the Windows Imaging Component.</summary>
[TestClass]
[DoNotParallelize]
public sealed class PlatformImageCodecTests : PlatformImageCodecContract
{
    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    private static readonly Lazy<IMxuiApplication> Shared = new(static () => ApplicationBuilder.UseMxuiApp<App>().UseWinForms().Build());
    protected override IMxuiApplication Application => Shared.Value;
}
