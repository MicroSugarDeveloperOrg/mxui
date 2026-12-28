using MicroSugar.Mxui;
namespace MxuiSingleApp;
public static partial class MxuiStartup
{
    public static ApplicationBuilder Create()
    {
        var builder = App.Create();
        ConfigurePlatform(builder);
        return builder;
    }
    static partial void ConfigurePlatform(ApplicationBuilder builder);
}
