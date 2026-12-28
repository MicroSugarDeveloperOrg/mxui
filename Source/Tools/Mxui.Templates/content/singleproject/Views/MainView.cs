using MicroSugar.Mxui.DrawControls;
using MxuiSingleProject.ViewModels;
namespace MxuiSingleProject.Views;
public partial class MainView : DrawingUserControl
{
    public MainView() { DataContext = new MainViewModel(); InitializeModule(); }
}
