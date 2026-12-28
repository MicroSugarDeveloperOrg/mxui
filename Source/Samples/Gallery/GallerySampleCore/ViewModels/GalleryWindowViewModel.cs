using System.Windows.Input;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.GallerySample.ViewModels;

/// <summary>
/// Shell 的唯一后端状态：导航目录、搜索过滤、当前选中项、当前页面。
/// 选中项与 <c>DrawingMenu.SelectedKey</c> 双向绑定、搜索框与 <c>DrawingTextBox.Text</c>
/// 双向绑定，所以导航不写任何事件处理器。
/// </summary>
public sealed class GalleryWindowViewModel : ObservableObject
{
    private object? _selectedKey;
    private PageViewModelBase? _currentPage;
    private bool _isNavigationCollapsed;
    private bool _hasSeparateNavigationPane;
    private bool _isNavigationDrawerOpen;
    private bool _isDarkTheme;
    private readonly IReadOnlyList<GalleryNavNode> _navigation;
    private HashSet<string>? _searchMatches;
    private HashSet<string>? _drawerSearchMatches;
    private string? _searchText;
    public BusinessWorkflowPageViewModel BusinessWorkflow { get; } = new();
    public MobileFormPageViewModel MobileForm { get; } = new();
    public PopupPageViewModel Popup { get; } = new();
    public DrawControls.DrawingElement? AdditionalContent { get; set; }

    public GalleryWindowViewModel(bool compact = false)
    {
        IsNavigationCollapsed = compact;
        ToggleNavigationCommand = new RelayCommand(() => IsNavigationCollapsed = !IsNavigationCollapsed);
        OpenNavigationDrawerCommand = new RelayCommand(() => IsNavigationDrawerOpen = true);
        var closeDrawer = new RelayCommand(() => IsNavigationDrawerOpen = false);
        _navigation = CreateNavigation(closeDrawer);
        DrawerNavigation = CreateNavigation(closeDrawer);
        ToggleThemeCommand = new RelayCommand(ToggleTheme);
        if (MxuiApplication.SharedApplication is MxuiApplication application)
            _isDarkTheme = Equals(application.ActualThemeVariant, ThemeVariant.Dark);
        SelectedKey = GalleryPageKeys.Overview;
    }

    /// <summary>稳定的侧边导航目录；搜索只更新匹配状态，保留导航项与当前页面。</summary>
    public IReadOnlyList<GalleryNavNode> Navigation => _navigation;

    /// <summary>抽屉复用自己的导航节点，关闭时保留上一次显示的匹配状态。</summary>
    public IReadOnlyList<GalleryNavNode> DrawerNavigation { get; }

    private static IReadOnlyList<GalleryNavNode> CreateNavigation(ICommand closeDrawer)
    {
        var navigation = GalleryCatalog.CreateNavigation();
        foreach (var group in navigation)
        {
            if (!group.IsGroup) group.NavigationInvokedCommand = closeDrawer;
            foreach (var node in group.Children) node.NavigationInvokedCommand = closeDrawer;
        }
        return navigation;
    }

    /// <summary>顶栏搜索框：按中英文名、路由键与说明过滤导航。</summary>
    public string? SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value)) return;
            _searchMatches = string.IsNullOrWhiteSpace(value)
                ? null
                : GalleryCatalog.FilterGroups(value).SelectMany(group => group.Items)
                    .Select(item => item.Key).ToHashSet(StringComparer.Ordinal);
            ApplyNavigationSearch(_navigation, _searchMatches);
            if (IsNavigationDrawerOpen) UpdateDrawerSearch();
        }
    }

    private void UpdateDrawerSearch()
    {
        if (ReferenceEquals(_drawerSearchMatches, _searchMatches)) return;
        var matches = _searchMatches;
        ApplyNavigationSearch(DrawerNavigation, matches);
        _drawerSearchMatches = matches;
    }

    private static void ApplyNavigationSearch(IReadOnlyList<GalleryNavNode> navigation, HashSet<string>? matches)
    {
        foreach (var group in navigation)
        {
            foreach (var item in group.Children) item.MatchesSearch = matches is null || matches.Contains(item.Key);
            group.MatchesSearch = !group.IsGroup || group.Children.Any(item => item.MatchesSearch);
        }
    }

    /// <summary>与菜单双向绑定；分组标题（<see cref="GalleryNavNode.IsGroup"/>）不参与选中。</summary>
    public object? SelectedKey
    {
        get => _selectedKey;
        set
        {
            if (Equals(_selectedKey, value)) return;
            SetProperty(ref _selectedKey, value);
            if (value is string key && !key.StartsWith('#'))
                CurrentPage = key switch
                {
                    "business-workflow" => BusinessWorkflow,
                    "mobile-form" => MobileForm,
                    "popup" => Popup,
                    _ => GalleryCatalog.CreatePage(key)
                };
        }
    }

    public PageViewModelBase? CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    /// <summary>宽屏的常驻侧栏是否使用折叠状态。由平台壳传入初始值。</summary>
    public bool IsNavigationCollapsed
    {
        get => !_hasSeparateNavigationPane && _isNavigationCollapsed;
        set
        {
            if (!SetProperty(ref _isNavigationCollapsed, value)) return;
            OnPropertyChanged(nameof(NavigationMenuWidth));
        }
    }
    public double NavigationMenuWidth => _hasSeparateNavigationPane ? double.NaN : IsNavigationCollapsed ? 80 : 240;
    public bool NavigationCollapsedPreference => _isNavigationCollapsed;

    internal void SetSeparateNavigationPane(bool value)
    {
        if (_hasSeparateNavigationPane == value) return;
        _hasSeparateNavigationPane = value;
        OnPropertyChanged(nameof(IsNavigationCollapsed));
        OnPropertyChanged(nameof(NavigationMenuWidth));
    }

    public ICommand ToggleNavigationCommand { get; }
    public ICommand OpenNavigationDrawerCommand { get; }
    public bool IsNavigationDrawerOpen
    {
        get => _isNavigationDrawerOpen;
        set
        {
            if (_isNavigationDrawerOpen == value) return;
            if (value) UpdateDrawerSearch();
            SetProperty(ref _isNavigationDrawerOpen, value);
        }
    }

    public ICommand ToggleThemeCommand { get; }
    public bool IsDarkTheme
    {
        get => _isDarkTheme;
        set
        {
            if (!SetProperty(ref _isDarkTheme, value)) return;
            if (MxuiApplication.SharedApplication is { } application)
                application.RequestedThemeVariant = value ? ThemeVariant.Dark : ThemeVariant.Light;
        }
    }
    internal void SetEffectiveTheme(ThemeVariant variant)
        => SetProperty(ref _isDarkTheme, Equals(variant, ThemeVariant.Dark), nameof(IsDarkTheme));

    private void ToggleTheme() => IsDarkTheme = !IsDarkTheme;
}
