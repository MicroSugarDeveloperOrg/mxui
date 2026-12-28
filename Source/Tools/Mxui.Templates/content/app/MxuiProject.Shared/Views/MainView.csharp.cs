using MicroSugar.Mxui;
using MicroSugar.Mxui.CSharpMarkup;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using static MicroSugar.Mxui.CSharpMarkup.UI;
namespace MxuiProject.Views;
public sealed class MainView : DrawingUserControl
{
    public MainView()
    {
        Children.Add(VStack(
            Text("Welcome to MxuiProject").FontSize(28),
            Text("Edit this C# file to build your application.")
        ).Spacing(12).Margin(24));
    }
}
