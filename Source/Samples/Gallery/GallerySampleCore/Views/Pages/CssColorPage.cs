using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.GallerySample;

public partial class CssColorPage
{
    public CssColorPage(CssColorPageViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeModule();
    }
}
