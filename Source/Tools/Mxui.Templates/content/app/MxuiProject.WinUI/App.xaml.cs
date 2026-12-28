using Microsoft.UI.Xaml;
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinUI;
using MicroSugar.Mxui.WinUI.Rendering;

namespace MxuiProject.WinUI;

public partial class App : Application
{
    public App() => InitializeComponent();
    protected override async void OnLaunched(LaunchActivatedEventArgs args) =>
        await global::MxuiProject.WinUI.PlatformStartup.Configure(ApplicationBuilder.UseMxuiApp<MxuiProject.App>()).Build().RunAsync();
}
