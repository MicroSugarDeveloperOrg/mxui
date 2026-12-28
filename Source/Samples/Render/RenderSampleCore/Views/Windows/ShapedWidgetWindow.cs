using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample.ViewModels;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.RenderSample.Views.Windows;

public partial class ShapedWidgetWindow
{
    public WidgetContentModel Model { get; }
    public ShapedWidgetWindow(WindowShape? shape, IWindow? owner, bool png = false, bool vector = false)
    {
        InitializeModule();
        Shape = shape; Owner = owner;
        if (png || vector)
        {
            Backdrop = WindowBackdropKind.Transparent;
            WidgetScene.Background = MicroSugar.Mxui.Media.Brushes.Transparent;
        }
        var model = Model = new WidgetContentModel(Close, png, vector);
        WidgetScene.DataContext = model;
        AutoInputRegion = (png || vector) && RenderApplication.For(MxuiApplication.SharedApplication)
            .GetWindowCapabilities(this).GetAvailability(WindowFeatures.InputRegion) == WindowFeatureAvailability.Available;
    }
}
