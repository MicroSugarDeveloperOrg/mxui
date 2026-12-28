using MicroSugar.Mxui.RenderSample.ViewModels;

namespace MicroSugar.Mxui.RenderSample.Views.Windows;

public partial class TitleBarSampleWindow
{
    public TitleBarViewModel Model { get; }
    public TitleBarSampleWindow(IWindow? owner = null)
    {
        InitializeModule();
        Owner = owner;
        Model = new TitleBarViewModel(this, TitleBarContent!);
        TitleScene.DataContext = BodyScene.DataContext = Model;
    }
}
