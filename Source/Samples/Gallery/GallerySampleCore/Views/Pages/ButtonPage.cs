using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.GallerySample;

/// <summary>Button 组件页：示例变体写在 mxaml，交互全部走 VM 的命令。</summary>
public partial class ButtonPage
{
    public ButtonPage(ButtonPageViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeModule();
    }
}
