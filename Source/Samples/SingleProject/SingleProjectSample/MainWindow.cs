using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;
using MxuiSingleApp.Views;
namespace MxuiSingleApp;
public sealed class MainWindow : Window
{
    public MainWindow(IMxuiApplication application)
    {
        Title = "Mxui single project"; Width = 1000; Height = 720;
        var scene = new DrawingScene(application) { Content = new MainView() };
        scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");
        Content = new DrawingContentView(scene);
    }
}
