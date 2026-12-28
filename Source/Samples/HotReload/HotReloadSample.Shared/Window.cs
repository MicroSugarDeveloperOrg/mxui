using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.HotReloadSample.Views.Pages;
using MicroSugar.Mxui.HotReloadSample.ViewModels;
#if MXUI_HOT_RELOAD
using MicroSugar.Mxui.HotReload;
#endif
namespace MicroSugar.Mxui.HotReloadSample;
public sealed class SampleWindow : Window
{
    public SampleWindow(IMxuiApplication application)
    {
        Title = "Mxui Hot Reload · C# / mxaml / mxcss"; Width = 1050; Height = 760;
        var scene = new DrawingScene(application);
        scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");
        var model = new EditorViewModel();
        var host = new DrawingDecorator();
        var surface = new DrawingContentView(scene);
        scene.Content = host;
        host.Margin = new Thickness(20);
#if MXUI_HOT_RELOAD
        if (application.TryGetHotReload() is { } reload)
        {
            var styles = reload.RegisterStyles("editor-style", application.Styles, EditorStyles.Create);
            var page = EditorPage.RegisterHotReload(reload, host, model, InitializeEditor);
            var tracked = reload.TrackScene(scene);
            Disposed += (_, _) => { tracked.Dispose(); page.Dispose(); styles.Dispose(); };
        }
        else
#endif
        {
            application.Styles.Add(EditorStyles.Create());
            host.Child = EditorPage.CreateWithContext(model, InitializeEditor);
        }
        Content = surface;
    }
    private static void InitializeEditor(DrawingScrollViewer page, EditorViewModel model)
    {
        var names = DrawingTree.GetNameScope(page);
        if (names?.Find<DrawingButton>("counter") is { } counter)
        {
            counter.Content = $"ViewModel clicks: {model.ClickCount}";
            counter.Click += (_, _) => counter.Content = $"ViewModel clicks: {++model.ClickCount}";
        }
        if (names?.Find<DrawingTemplatedControl>("badge") is { } badge) badge.Template = BadgeTemplate.Create();
    }
}
