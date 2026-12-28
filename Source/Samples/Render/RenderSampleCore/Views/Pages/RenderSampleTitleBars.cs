using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample.ViewModels;

namespace MicroSugar.Mxui.RenderSample.Views.Pages;

public partial class RenderSampleTitleBars
{
    private DrawingScene? _scene;
    private Window? _window;

    public RenderSampleTitleBars() { InitializeModule(); DataContext = TitleBarLauncherModel.ForCurrentWindow(); }

    public override void OnVisualRootChanged(DrawingRootChangedEventArgs args)
    {
        if (_scene is not null) _scene.WindowChanged -= OnSceneWindowChanged;
        _scene = null;
        base.OnVisualRootChanged(args);
        _scene = VisualRoot as DrawingScene;
        if (_scene is not null) _scene.WindowChanged += OnSceneWindowChanged;
        OnSceneWindowChanged(this, EventArgs.Empty);
    }

    private void OnSceneWindowChanged(object? sender, EventArgs args)
    {
        if (_scene?.Window is not Window window || ReferenceEquals(window, _window)) return;
        _window = window;
        DataContext = TitleBarLauncherModel.ForWindow(window);
    }
}
