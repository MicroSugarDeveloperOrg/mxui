using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;
using MxuiSingleProject.Views;
#if MXUI_HOT_RELOAD
using MicroSugar.Mxui.HotReload;
#endif
namespace MxuiSingleProject;
public sealed class MainWindow : Window
{
    public MainWindow(IMxuiApplication application)
    {
        Title = "Mxui single project"; Width = 1000; Height = 720;
        var scene = new DrawingScene(application);
#if MXUI_HOT_RELOAD
        scene.Content = application.TryGetHotReload() is { } reload
            ? new HotReloadView(reload, static () => new MainView())
            : new MainView();
#else
        scene.Content = new MainView();
#endif
        scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");
        Content = new DrawingContentView(scene);
    }
}
