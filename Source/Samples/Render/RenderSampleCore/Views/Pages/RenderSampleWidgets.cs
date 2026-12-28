using MicroSugar.Mxui.RenderSample.ViewModels;

namespace MicroSugar.Mxui.RenderSample.Views.Pages;

public partial class RenderSampleWidgets
{
    public RenderSampleWidgets() { InitializeModule(); DataContext = new WidgetViewModel(); }
}
