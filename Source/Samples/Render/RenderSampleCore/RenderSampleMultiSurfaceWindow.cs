using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Opt-in multi-surface example; the component gallery never uses this window.</summary>
public partial class RenderSampleMultiSurfaceWindow
{
    private readonly List<DrawingContentView> _hosts = new();
    public RenderSampleMultiSurfaceWindow(Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? decorator = null,
        Action<Exception>? failure = null)
    {
        InitializeModule();
        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(ClientWidth) or nameof(Width))
                foreach (var host in _hosts) host.Width = Math.Max(1, (ClientWidth > 0 ? ClientWidth : Width) - 24);
        };
        AddSurface("Surface A / Light", ThemeVariant.Light, decorator, failure);
        AddSurface("Surface B / Dark", ThemeVariant.Dark, decorator, failure);
    }
    private void AddSurface(string title, ThemeVariant variant,
        Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? decorator, Action<Exception>? failure)
    {
        var scene = new DrawingScene { RequestedThemeVariant = variant };
        scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");
        var stack = new DrawingStack { Spacing = 8, Margin = new Thickness(12) };
        scene.Content = stack;
        stack.Children.Add(new DrawingTextBlock { Text = title, FontSize = 20 });
        var button = new DrawingButton { Content = "Increment this scene", Height = 40 };
        var status = new DrawingTextBlock { Text = "Count: 0" };
        var count = 0;
        button.Click += (_, _) => status.Text = "Count: " + ++count;
        stack.Children.Add(button); stack.Children.Add(status);
        stack.Children.Add(new DrawingTextBox { Placeholder = "Independent editor / IME focus", Height = 40 });
        
        var host = new DrawingContentView(scene, decorator) { Width = Math.Max(1, Width - 24), Height = 200 };
        _hosts.Add(host);
        if (failure is not null) host.RenderFailed += (_, _) => { if (host.LastRenderError is { } error) failure(error); };
        SurfaceSlots.Children.Add(host);
    }
}
