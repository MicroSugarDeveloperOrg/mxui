using MicroSugar.Mxui;
using MicroSugar.Mxui.Linux.Drm;

namespace MxuiSingleProject;
public static partial class MxuiStartup
{
    static partial void ConfigurePlatform(ApplicationBuilder builder) => builder.UseLinuxDrm();
}
