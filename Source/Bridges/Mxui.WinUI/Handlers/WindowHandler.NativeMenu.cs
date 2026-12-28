using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Window>>;

namespace MicroSugar.Mxui.WinUI;

// Standard NativeMenu on WinUI: a native MenuBar above the window content. A menu root grid (MenuBar in row 0, content
// in row 1) takes the content's place - the window content, or row 1 of the custom title bar wrapper - and the menu
// bar's height is excluded from the client height reported to Core.
public partial class WindowHandler
{
    private Grid? _menuRoot;
    private MenuBar? _menuBar;
    private FrameworkElement? _menuContent;

    static void MapNativeMenu(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyNativeMenu(v.NativeMenu);
    }

    static void MapRefreshNativeMenu(IWindowHandler h, IWindow v, object? args)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyNativeMenu(v.NativeMenu);
    }

    /// <summary>Logical height of the menu bar (0 without a menu).</summary>
    double MenuBandHeight() => _menuBar?.ActualHeight ?? 0;

    void ApplyNativeMenu(INativeMenu? menu)
    {
        if (PlatformView?.View is not Window window) return;
        if (menu is null || menu.Items.Count == 0) { RemoveNativeMenu(window); return; }
        if (_menuRoot is null)
        {
            _menuBar = new MenuBar();
            _menuBar.SizeChanged += (_, _) => UpdateClientSizeFromWindow();
            _menuRoot = new Grid();
            _menuRoot.RowDefinitions.Add(new Microsoft.UI.Xaml.Controls.RowDefinition { Height = Microsoft.UI.Xaml.GridLength.Auto });
            _menuRoot.RowDefinitions.Add(new Microsoft.UI.Xaml.Controls.RowDefinition { Height = new Microsoft.UI.Xaml.GridLength(1, Microsoft.UI.Xaml.GridUnitType.Star) });
            _menuRoot.Children.Add(_menuBar);
            // Move the current content under the menu bar and put the menu root where the content was.
            var content = _titleBarRoot is not null ? _row1Content : window.Content as FrameworkElement;
            if (_titleBarRoot is { } titleRoot)
            {
                if (content is not null) titleRoot.Children.Remove(content);
                Grid.SetRow(_menuRoot, 1);
                titleRoot.Children.Add(_menuRoot);
                _row1Content = _menuRoot;
            }
            else window.Content = _menuRoot;
            SetMenuContent(content);
            if (_titleBarRoot is null) AttachContentRoot(_menuRoot);
        }
        _menuBar!.Items.Clear();
        foreach (var item in menu.Items) _menuBar.Items.Add(CreateMenuBarItem(item));
        UpdateClientSizeFromWindow();
    }

    void SetMenuContent(FrameworkElement? content)
    {
        if (_menuRoot is null || ReferenceEquals(_menuContent, content)) return;
        if (_menuContent is not null) _menuRoot.Children.Remove(_menuContent);
        _menuContent = content;
        if (content is null) return;
        if (content.Parent is Panel parent) parent.Children.Remove(content);
        Grid.SetRow(content, 1);
        _menuRoot.Children.Add(content);
    }

    void RemoveNativeMenu(Window window)
    {
        if (_menuRoot is null) return;
        var content = _menuContent;
        SetMenuContent(null);
        if (_titleBarRoot is { } titleRoot)
        {
            titleRoot.Children.Remove(_menuRoot);
            if (content is not null) { Grid.SetRow(content, 1); titleRoot.Children.Add(content); }
            _row1Content = content;
        }
        else
        {
            window.Content = content;
            if (content is not null) AttachContentRoot(content);
        }
        _menuRoot = null; _menuBar = null; _menuContent = null;
        UpdateClientSizeFromWindow();
    }

    /// <summary>The same attachments MapContent makes for a new content root.</summary>
    void AttachContentRoot(FrameworkElement root)
    {
        AttachKeyRouting(root);
        AttachDragRouting(root);
        AttachPlatformInitialization(root);
        AttachApplicationTheme(root);
        UpdateGpuInputRegion();
    }

    private static MenuBarItem CreateMenuBarItem(ITrayMenuItemBase item)
    {
        var bar = new MenuBarItem { Title = (item as ITrayMenuItem)?.Text ?? string.Empty };
        if (item is ITrayMenuItem menuItem)
        {
            bar.IsEnabled = menuItem.IsEnabled;
            foreach (var child in menuItem.Items) bar.Items.Add(CreateFlyoutItem(child));
        }
        return bar;
    }

    private static MenuFlyoutItemBase CreateFlyoutItem(ITrayMenuItemBase item)
    {
        if (item is ITrayMenuSeparator) return new MenuFlyoutSeparator();
        if (item is not ITrayMenuItem menuItem) throw new NotSupportedException($"Unsupported menu item: {item.GetType().FullName}.");
        if (menuItem.Items.Count > 0)
        {
            var sub = new MenuFlyoutSubItem { Text = menuItem.Text, IsEnabled = menuItem.IsEnabled };
            foreach (var child in menuItem.Items) sub.Items.Add(CreateFlyoutItem(child));
            return sub;
        }
        MenuFlyoutItem native = menuItem.IsChecked ? new ToggleMenuFlyoutItem { IsChecked = true } : new MenuFlyoutItem();
        native.Text = menuItem.Text;
        native.IsEnabled = menuItem.IsEnabled && (menuItem.Command?.CanExecute(null) ?? true);
        native.Click += (_, _) => { if (menuItem.IsEnabled && menuItem.Command?.CanExecute(null) == true) menuItem.Command.Execute(null); };
        return native;
    }
}
