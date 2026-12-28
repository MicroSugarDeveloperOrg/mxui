using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.GallerySample;

public partial class NativeHostPage
{
    public NativeHostPage(NativeHostPageViewModel model)
    {
        DataContext = model;
        InitializeModule();
        // The native form is declared in XAML inside DrawingNativeViewHost. Native controls have no
        // Binding yet, so their named instances forward user input to the ViewModel.
        NativeInput.Text = model.NativeText;
        NativeInput.TextChanged += (_, _) => model.NativeText = NativeInput.Text ?? string.Empty;
        NativeButton.Click += (_, _) => model.CountCommand.Execute(null);
    }
}
