using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.GallerySample;

/// <summary>规划中控件的占位页。只做绑定，不需要额外逻辑。</summary>
public partial class PlaceholderPage
{
    public PlaceholderPage(PlaceholderPageViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeModule();
    }
}
