using MicroSugar.Mxui;
using MicroSugar.Mxui.Linux.Drm;

await ApplicationBuilder.UseMxuiApp<MxuiProject.App>().UseLinuxDrm().Build().RunAsync();
