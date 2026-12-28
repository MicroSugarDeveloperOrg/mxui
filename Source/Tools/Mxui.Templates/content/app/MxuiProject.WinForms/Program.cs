using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
internal static class Program { [STAThread] private static void Main() => global::MxuiProject.WinForms.PlatformStartup.Configure(ApplicationBuilder.UseMxuiApp<MxuiProject.App>()).Build().RunAsync().GetAwaiter().GetResult(); }
