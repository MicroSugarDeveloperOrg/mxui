using MicroSugar.Mxui;
using MicroSugar.Mxui.CSharpMarkup;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MxuiSingleProject.ViewModels;
using static MicroSugar.Mxui.CSharpMarkup.UI;
namespace MxuiSingleProject.Views;
public sealed class MainView : DrawingUserControl
{
    public MainView()
    {
        var model = new MainViewModel();
        DataContext = model;
        Children.Add(VStack(
            Text("Welcome to MxuiSingleProject").FontSize(28),
            Text(model.Platform),
            Text().StyleId("count").Bind(DrawingTextBlock.TextProperty,
                TypedBinding.Create(model, static vm => vm.CountText, nameof(model.CountText))),
            Button("Increment").Command(model.IncrementCommand).Classes("primary")
        ).Spacing(12).Margin(24));
    }
}
