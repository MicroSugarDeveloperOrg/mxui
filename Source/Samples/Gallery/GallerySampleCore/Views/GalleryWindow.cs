using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering.Hosting;
#if MXUI_HOT_RELOAD
using MicroSugar.Mxui.HotReload;
#endif

namespace MicroSugar.Mxui.GallerySample;

/// <summary>
/// 平台无关的宿主窗口。八个平台都创建同一个窗口，
/// 差异只在各平台壳选择哪个渲染后端。
/// </summary>
public partial class GalleryWindow
{
    // 样式租约必须在窗口生命周期内保持存活，否则 CSS 会被回收。
    private readonly IDisposable? _appearanceLease;

    public GalleryWindow(bool compact = false, Action<Exception>? renderFailure = null)
        : this(new GalleryWindowViewModel(compact), renderFailure) { }

    internal GalleryWindow(GalleryWindowViewModel model, Action<Exception>? renderFailure)
    {
        InitializeModule();

        var avoid = new DrawingInputPaneAvoidance();
        var scene = new DrawingScene { Content = avoid };
#if MXUI_HOT_RELOAD
        var reload = MxuiApplication.SharedApplication?.TryGetHotReload();
        if (reload is not null)
        {
            reload.RegisterStyles("Gallery.Appearance", scene.Styles, GalleryAppearance.Create);
            reload.TrackScene(scene);
        }
        else
#endif
        {
            _appearanceLease = GalleryAppearance.Create().AttachScope(scene);
        }

        var shell = new GalleryShell();
#if MXUI_HOT_RELOAD
        if (reload is not null) shell.RegisterPageUpdates(reload);
#endif
        shell.Attach(model);
        avoid.Child = shell;
        // Extend the themed surface behind the native safe-area insets.
        this.SetBinding(BackgroundProperty, new TypedBinding<GalleryShell, Brush?>(
            shell, static surface => surface.Background, nameof(GalleryShell.Background)));

        var host = new DrawingContentView(scene);
        if (renderFailure is not null)
            host.RenderFailed += (_, _) => { if (host.LastRenderError is { } error) renderFailure(error); };

        WindowRoot.Children.Add(host);
    }
}
