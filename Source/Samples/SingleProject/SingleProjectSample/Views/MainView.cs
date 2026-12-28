using MicroSugar.Mxui.DrawControls;
using MxuiSingleApp.ViewModels;
namespace MxuiSingleApp.Views;
public partial class MainView : DrawingUserControl
{
    public MainView() { DataContext = new MainViewModel(); InitializeModule(); }
}
