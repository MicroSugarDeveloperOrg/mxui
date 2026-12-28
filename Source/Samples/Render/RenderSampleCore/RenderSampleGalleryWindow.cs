using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>One lazy component page, with desktop navigation or a compact mobile toolbar.</summary>
public partial class RenderSampleGalleryWindow
{
    private readonly Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? _decorator;
    private readonly Action<Exception>? _failure;
    private DrawingContentView? _host;
    private DrawingScene? _scene;
    private DrawingScrollViewer? _viewport;
    private RenderSampleGalleryPage? _page;
    private int _selected;
    private bool _ready, _adapting, _navigating;
    private int? _pendingNavigation;
    private BusinessWorkflowModel? _businessWorkflow;
    private readonly List<Button> _navigation = new();

    public RenderSampleGalleryWindow(Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? decorator = null,
        Action<Exception>? failure = null)
    {
        _decorator = decorator; _failure = failure;
        InitializeModule();
        // Window-scoped declarations work from native navigation or the focused drawing
        // scene. Use function keys so ordinary native/drawing text editing keeps its keys.
        InputBindings[0].Command = new Command(() => Navigate(0));
        InputBindings[1].Command = new Command(() => Navigate((_selected + RenderSampleGalleryPage.Categories.Length - 1) % RenderSampleGalleryPage.Categories.Length));
        InputBindings[2].Command = new Command(() => Navigate((_selected + 1) % RenderSampleGalleryPage.Categories.Length));
        for (var index = 0; index < RenderSampleGalleryPage.Categories.Length; index++)
        {
            var selected = index;
            var button = new Button { Content = RenderSampleGalleryPage.Categories[index], Width = 164, Height = 40 };
            button.Click += (_, _) => Navigate(selected);
            CategoryNavigation.Children.Add(button); _navigation.Add(button);
        }
        PreviousPage.Click += (_, _) => Navigate((_selected + RenderSampleGalleryPage.Categories.Length - 1) % RenderSampleGalleryPage.Categories.Length);
        OverviewPage.Click += (_, _) => Navigate(0);
        NextPage.Click += (_, _) => Navigate((_selected + 1) % RenderSampleGalleryPage.Categories.Length);
        PropertyChanged += (_, e) => { if (_ready && e.PropertyName is nameof(ClientWidth) or nameof(ClientHeight)) ApplyLayout(); };
        _ready = true;
        var initial = Environment.GetEnvironmentVariable("MXUI_RENDER_PAGE");
        var initialIndex = initial == "datagrid" ? Array.FindIndex(RenderSampleGalleryPage.Categories,
            category => category.Contains("DataGrid", StringComparison.Ordinal)) : -1;
        Navigate(initialIndex >= 0 ? initialIndex : 0);
        GalleryThemeMode.Content = "切换明暗主题";
        GalleryThemeMode.Click += (_, _) =>
        {
            var application = MxuiApplication.SharedApplication;
            application.RequestedThemeVariant = Equals(application.ActualThemeVariant, ThemeVariant.Dark) ? ThemeVariant.Light : ThemeVariant.Dark;
        };
    }
    private void Navigate(int selected)
    {
        if (IsDisposed) return;
        // Popup/focus callbacks may navigate while the previous page is being removed.
        if (_navigating) { _pendingNavigation = selected; return; }
        _navigating = true;
        try
        {
            do
            {
                _pendingNavigation = null;
                NavigateCore(selected);
                if (IsDisposed) return;
                if (_pendingNavigation is not { } pending)
                { EnsureNavigationVisible(); return; }
                selected = pending;
            } while (true);
        }
        finally { _navigating = false; _pendingNavigation = null; }
    }
    private void EnsureNavigationVisible()
    {
        if (!GalleryShell.Children.Contains(CategoryScroll) || _selected >= _navigation.Count) return;
        var bounds = _navigation[_selected].LayoutRect;
        if (bounds.Height <= 0 || CategoryScroll.ViewportHeight <= 0) return;
        var content = CategoryNavigation.LayoutRect;
        CategoryScroll.BringIntoView(new Rect(content.X + bounds.X, content.Y + bounds.Y, bounds.Width, bounds.Height));
    }
    private void NavigateCore(int selected)
    {
        if (_page is not null && selected == _selected) return;
        var pageId = RenderSampleGalleryPage.PageId(selected);
        var page = new RenderSampleGalleryPage(pageId, id => Navigate(RenderSampleGalleryPage.IndexOfPage(id)), pageId == 72 ? _businessWorkflow ??= new() : null);
        if (_host is null)
        {
            _viewport = new DrawingScrollViewer();
            _scene = new DrawingScene
            {
                Content = new DrawingInputPaneAvoidance { Child = _viewport },
                SelectionDragModifiers = Input.ModifierKeys.Alt
            };
            _scene.SetDynamicResource(DrawingElement.BackgroundProperty, "antd.surface");
            _host = new DrawingContentView(_scene, _decorator);
            if (_failure is not null) _host.RenderFailed += (_, _) => { if (_host.LastRenderError is { } error) _failure(error); };
            ExampleScroll.Children.Add(_host);
        }
        _page = page; _selected = selected;
        page.MinHeight = page.PageHeight; page.MinWidth = page.MinimumPageWidth;
        _viewport!.Content = page;
        _viewport.ScrollTo(0, 0);
        ApplyLayout();
    }
    private void ApplyLayout()
    {
        if (!_ready || _adapting) return;
        _adapting = true;
        try
        {
            var width = ClientWidth > 0 ? ClientWidth : Width;
            var mode = Environment.GetEnvironmentVariable("MXUI_SAMPLE_LAYOUT");
            var compact = mode == "mobile" || mode != "desktop" && width < 720;
            if (compact && GalleryShell.Children.Contains(CategoryScroll)) GalleryShell.Children.Remove(CategoryScroll);
            else if (!compact && !GalleryShell.Children.Contains(CategoryScroll)) GalleryShell.Children.Add(CategoryScroll);
            GalleryShell.ColumnDefinitions[0].Width = GridLength.Pixels(compact ? 0 : 180);
            GalleryShell.ColumnSpacing = compact ? 0 : 12;
            GalleryTitle.Text = $"{(compact ? "移动 / 窄屏" : "桌面")} · {RenderSampleGalleryPage.Categories[_selected]}";

        }
        finally { _adapting = false; }
    }
}
