//-:cnd:noEmit
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;
using MxuiProject.Views;
#if MXUI_HOT_RELOAD
using MicroSugar.Mxui.HotReload;
#endif

namespace MxuiProject;

public sealed class MainWindow : Window
{
    public MainWindow(IMxuiApplication application)
    {
        Title = "MxuiProject"; Width = 1000; Height = 720;
        var scene = new DrawingScene(application);
        scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");
#if MXUI_HOT_RELOAD
        scene.Content = application.TryGetHotReload() is { } reload
            ? new HotReloadView(reload, static () => new MainView())
            : new MainView();
#else
        scene.Content = new MainView();
#endif
        Content = new DrawingContentView(scene);
    }
}
