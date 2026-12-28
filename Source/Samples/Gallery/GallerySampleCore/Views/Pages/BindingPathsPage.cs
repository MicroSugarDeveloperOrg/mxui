using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.GallerySample;

public partial class BindingPathsPage
{
    public BindingPathsPage(BindingPathsPageViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeModule();
        if (TryFindResource("ContactStack", out var stackResource) && stackResource is DrawingControlTemplate stack &&
            TryFindResource("ContactGrid", out var gridResource) && gridResource is DrawingControlTemplate grid)
        {
            Styles.Add(new DrawingStyleSheet([
                new(DrawingStyleSelector.ForId("contact-stack"), [new(DrawingTemplatedControl.TemplateProperty, stack)]),
                new(DrawingStyleSelector.ForId("contact-grid"), [new(DrawingTemplatedControl.TemplateProperty, grid)])
            ]));
            ReplaceContactTemplate.Click += (_, _) =>
                ContactHost.StyleId = ContactHost.StyleId == "contact-stack" ? "contact-grid" : "contact-stack";
        }
    }
}
