using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;
using MicroSugar.Mxui.WinForms;
using Family = MicroSugar.Mxui.Typography.FontFamily;

namespace MicroSugar.Mxui.WinForms.Render.Tests;


public partial class FontAssetRenderingTests
{
    private sealed class FontTestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
