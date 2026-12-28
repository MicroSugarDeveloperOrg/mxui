using Microsoft.UI.Xaml;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinUI;
using SampleCore;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Sample.WinUI;
/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Initializes the singleton application object.  This is the first line of authored code
    /// executed, and as such is the logical equivalent of main() or WinMain().
    /// </summary>
    public App()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Invoked when the application is launched.
    /// </summary>
    /// <param name="args">Details about the launch request and process.</param>
    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        // NativeViewHost（① 同进程原生视图托管）演示：托管 WinUI 原生 CalendarView。
        SampleCore.NativeViewHostWindow.ViewHostFactory = static () => new WinUINativeViewHost();

        // 使用 WinUI 桥接层提供的 ApplicationLifeCycle（IHostedLifeCycle 实现），
        // 让 MxuiApplication.Run() 走接管式生命周期分支：
        //   StartApplication 激活窗口并立即返回，应用继续运行；
        //   窗口关闭时由 ApplicationLifeCycle 通过 ApplicationShutdownCallbacks 回调
        //   MxuiApplication.OnStopping / OnStopped。
        try
        {
            await ApplicationBuilder.UseMxuiApp<MxuiApp>()
                              .UseWinUI()
                              .Build()
                              .RunAsync();
        }
        catch (Exception e)
        {
            Console.WriteLine(e.Message.ToString());
        }
    }
}
