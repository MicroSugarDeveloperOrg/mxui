using MicroSugar.Mxui.GallerySample.Navigation;

namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

public sealed class ComponentSamplePageViewModel : PageViewModelBase
{
    public ComponentSamplePageViewModel(GalleryComponent component, int category) : base(component.Title, component.Summary)
        => Category = category;
    public int Category { get; }
}
