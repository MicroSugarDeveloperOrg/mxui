using MicroSugar.Mxui.Imaging;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.RenderSample;
#if MXUI_HOT_RELOAD
using MicroSugar.Mxui.HotReload;
#endif

namespace MicroSugar.Mxui.GallerySample;

/// <summary>
/// 平台无关的应用入口。八个平台壳共用这一个 Application，
/// 差异只在各壳的 builder 链（UseWinForms / UseGTK4 / UseWasm / UseIOS …）。
/// </summary>
public sealed partial class GallerySampleApp : MxuiApplication
{
    private Action<Exception>? _renderFailure;
    public static Func<GallerySampleApp, GalleryWindowViewModel, IGalleryWindowSession>? SessionFactory { get; set; }
    private IGalleryWindowSession? _windowSession;

    public GallerySampleApp() => InitializeModule();
    protected override void OnConfigureApplication(ApplicationBuilder builder)
    {
        base.OnConfigureApplication(builder);
        builder.UseImageLoading(configuration => configuration.Options.Assets ??=
            new EmbeddedImageAssetReader(typeof(RenderSampleGalleryPage).Assembly, "MicroSugar.Mxui.RenderSample.Assets."));
        builder.UseDrawingSoftKeyboard(options =>
        {
            options.InputMethodFactory = static _ => RenderSampleRegistration.InputMethodFactory?.Invoke();
            options.KeyboardFactory = static _ => new DrawingSoftKeyboard { Mode = RenderSampleRegistration.DefaultKeyboardMode };
        });
#if MXUI_HOT_RELOAD
        builder.UseHotReload();
#endif
    }

    /// <summary>由 <see cref="GallerySampleRegistration"/> 在初始化阶段调用。</summary>
    internal void Configure(Action<Exception>? renderFailure) => _renderFailure = renderFailure;

    protected override Task<bool> OnStarting() => Task.FromResult(true);

    protected override async Task<bool> OnStopping()
    {
        if (_windowSession is { } session)
        {
            await session.SaveAsync(closing: true);
        }
        return true;
    }

    protected override Task<bool> OnStopped()
    {
        _windowSession?.Dispose();
        _windowSession = null;
        return Task.FromResult(true);
    }

    protected override async Task<IVirtualView?> OnCreating()
    {
        if (_windowSession is { } previous)
        {
            await previous.SaveAsync(closing: false);
            previous.Dispose();
        }
        var model = new GalleryWindowViewModel(GalleryShellOptions.Compact);
        _windowSession = SessionFactory?.Invoke(this, model);
        var window = new GalleryWindow(model, _renderFailure);
        if (OperatingSystem.IsLinux())
        {
            var icon = Path.Combine(AppContext.BaseDirectory, "share", "icons", "hicolor", "256x256", "apps", "mxui-app.png");
            if (File.Exists(icon))
            {
                window.AppId = "com.microsugar.singleproject";
                window.Icon = ImageSource.FromFile(icon);
            }
        }
        else if (OperatingSystem.IsWindows())
        {
            var icon = Path.Combine(AppContext.BaseDirectory, "assets", "mxui-app.ico");
            if (File.Exists(icon)) window.Icon = ImageSource.FromFile(icon);
        }
        return window;
    }
}
