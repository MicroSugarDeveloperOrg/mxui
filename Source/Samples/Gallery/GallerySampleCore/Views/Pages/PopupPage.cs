using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.GallerySample;
public partial class PopupPage
{
    public PopupPage(PopupPageViewModel model) { DataContext = model; InitializeModule(); }
}
