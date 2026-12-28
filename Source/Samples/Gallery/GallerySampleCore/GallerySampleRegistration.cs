namespace MicroSugar.Mxui.GallerySample;

/// <summary>
/// 所有平台壳共用的注册扩展。壳只决定渲染后端与窗口宿主，
/// Gallery 自己的选项（是否紧凑布局）在这里下发。
/// </summary>
public static class GallerySampleRegistration
{
    public static ApplicationBuilder UseGallerySample(this ApplicationBuilder builder, bool compact = false,
        Action<Exception>? renderFailure = null)
    {
        return builder.UseInitialization(new ApplicationInitialization("GallerySample.Options", (context, _) =>
        {
            // 无命令行参数的平台（Wasm）用环境变量传紧凑模式，其余平台由壳直接传参。
            GalleryShellOptions.Compact = compact
                || Environment.GetEnvironmentVariable("MXUI_GALLERY_COMPACT") == "1";
            if (context.Application is GallerySampleApp app) app.Configure(renderFailure);
            return Task.CompletedTask;
        }, configurationKey: $"compact:{compact}"));
    }
}
