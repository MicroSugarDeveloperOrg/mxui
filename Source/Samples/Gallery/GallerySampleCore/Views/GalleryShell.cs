using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;

namespace MicroSugar.Mxui.GallerySample;

/// <summary>
/// Gallery 的外壳视图（顶栏 / 侧边导航 / 内容区）。
/// 所有文案、导航项、当前页都来自 <see cref="GalleryWindowViewModel"/>；
/// 这里把当前页装配到 PageHost，并把窄屏导航附到共享的 DrawingDrawer。
/// </summary>
public partial class GalleryShell
{
    private GalleryWindowViewModel? _viewModel;
    private bool _themeViewMounted;

    private readonly DrawingDrawer _navigationDrawer;

    public GalleryShell()
    {
        InitializeModule();
        Disposed += (_, _) => ObserveScene(null);
        LayoutUpdated += RestoreNavigationFocus;
        Loaded += BeginFollowingTheme;
        Unloaded += EndFollowingTheme;
        _navigationDrawer = new DrawingDrawer
        {
            PlacementTarget = NavigationToggle,
            Title = "组件导航",
            Edge = DrawerEdge.Left,
            Extent = 304,
            Padding = new Thickness(8)
        };
        NavigationToggle.LogicalOnlyChildren.Add(_navigationDrawer);
        _navigationDrawer.SetStaticResource(DrawingContentControl.ContentTemplateProperty, "GalleryDrawerNavigation");
    }

    /// <summary>挂接 VM：先设 DataContext，再渲染当前页。</summary>
    public void Attach(GalleryWindowViewModel viewModel)
    {
        if (_viewModel is not null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = viewModel;
        _navigationDrawer.DeferredContent = viewModel;
        _navigationDrawer.SetBinding(DrawingPopup.IsOpenProperty,
            new TypedBinding<GalleryWindowViewModel, bool>(viewModel, static model => model.IsNavigationDrawerOpen,
                nameof(GalleryWindowViewModel.IsNavigationDrawerOpen), BindingMode.TwoWay,
                static (model, value) => model.IsNavigationDrawerOpen = value));
        DataContext = viewModel;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        UpdateEffectiveTheme();
        ShowCurrentPage();
        AdditionalHost.Child = viewModel.AdditionalContent;
    }

    private void BeginFollowingTheme(object? sender, EventArgs args)
    {
        _themeViewMounted = true;
        ActualThemeVariantChanged += OnEffectiveThemeChanged;
        UpdateEffectiveTheme();
    }

    private void EndFollowingTheme(object? sender, EventArgs args)
    {
        _themeViewMounted = false;
        ActualThemeVariantChanged -= OnEffectiveThemeChanged;
    }

    private void OnEffectiveThemeChanged(object? sender, EventArgs args) => UpdateEffectiveTheme();

    private void UpdateEffectiveTheme()
    {
        if (_themeViewMounted && VisualRoot is DrawingScene { Application: not null })
            _viewModel?.SetEffectiveTheme(ActualThemeVariant);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GalleryWindowViewModel.CurrentPage)) ShowCurrentPage();
    }

    private void ShowCurrentPage()
    {
        PageHost.Child = CreateCurrentPage();
        PageScroll.ScrollTo(0);
    }

    private DrawControls.DrawingElement? CreateCurrentPage()
        => _viewModel?.CurrentPage is { } page ? GalleryRoutes.Create(page) : null;

#if MXUI_HOT_RELOAD
    internal void RegisterPageUpdates(HotReload.HotReloadService reload)
        => reload.RegisterView("Gallery.CurrentPage", PageHost,
            () => CreateCurrentPage() ?? new DrawControls.DrawingGrid());
#endif
}
