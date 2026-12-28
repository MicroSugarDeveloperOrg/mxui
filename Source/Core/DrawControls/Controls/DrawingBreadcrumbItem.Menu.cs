using System.Collections;
using System.Collections.Specialized;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

[DrawingTemplatePart("PART_SecondaryButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingBreadcrumbItem
{
    private DrawingButton? _menuButton;
    internal DrawingButton? MenuButton => _menuButton;
    public IDrawingFlyout? DropDownFlyout => _menu;
    public static readonly RoutedCommand OpenMenuCommand = new("OpenMenu", typeof(DrawingBreadcrumbItem));
    static DrawingBreadcrumbItem()
    {
        ControlKeyMap.RegisterWithBindings<DrawingBreadcrumbItem>(
            static (item, key, target, _) =>
            {
                if (DrawingInputOwnership.BelongsTo(target, item) ||
                    item._menuButton is not null && DrawingInputOwnership.BelongsTo(target, item._menuButton))
                    key.Handled = item.OpenDropDown();
            }, SelectionKeyBindings.Any,
            static () => new[] { new KeyBinding { Gesture = new KeyGesture(Key.Down, GestureModifiers.Alt),
                Command = OpenMenuCommand, AllowRepeat = true } }, (Key.F4, OpenMenuCommand));
    }
    public bool OpenDropDown() => !IsDisposed && CanActivate && HasMenu && _menu is { IsDisposed: false } menu && menu.ShowAt(this);
    public void CloseDropDown() { if (_menu is { IsDisposed: false } menu) menu.Hide(); }
    private void OpenMenu(object? sender, ClickEventArgs args) => OpenDropDown();
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e); _menuButton = e.NameScope.Find<DrawingButton>("PART_SecondaryButton");
        if (_menuButton is not null) _menuButton.Click += OpenMenu;
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        CloseDropDown(); if (_menuButton is not null) _menuButton.Click -= OpenMenu; _menuButton = null;
        base.OnTemplateRemoving(e);
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { if (e.OldRoot is not null) CloseDropDown(); base.OnVisualRootChanged(e); }
    protected override void OnEffectiveInputStateChanged()
    { if (!CanActivate) CloseDropDown(); base.OnEffectiveInputStateChanged(); }
    public static readonly BindableProperty<DrawingBreadcrumbItem, IEnumerable?> MenuItemsSourceProperty = BindableProperty<DrawingBreadcrumbItem, IEnumerable?>.Create(nameof(MenuItemsSource), null,
        propertyChanged: static (owner, _, _) => owner.MenuSourceChanged());
    public static readonly BindableProperty<DrawingBreadcrumbItem, IDrawingDataTemplate?> MenuItemTemplateProperty = BindableProperty<DrawingBreadcrumbItem, IDrawingDataTemplate?>.Create(nameof(MenuItemTemplate), null,
        propertyChanged: static (owner, _, _) => owner.UpdateMenuTemplate());
    public static readonly BindableProperty<DrawingBreadcrumbItem, ICommand?> MenuNavigateCommandProperty = BindableProperty<DrawingBreadcrumbItem, ICommand?>.Create(nameof(MenuNavigateCommand), null,
        propertyChanged: static (owner, _, command) => owner.MenuCommandChanged(command));
    private static readonly BindablePropertyKey<DrawingBreadcrumbItem, bool> HasMenuKey = BindableProperty<DrawingBreadcrumbItem, bool>.CreateReadOnly(nameof(HasMenu), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingBreadcrumbItem, bool> HasMenuProperty = HasMenuKey.BindableProperty;
    public IEnumerable? MenuItemsSource { get => GetValue(MenuItemsSourceProperty); set => SetValue(MenuItemsSourceProperty, value); }
    public IDrawingDataTemplate? MenuItemTemplate { get => GetValue(MenuItemTemplateProperty); set => SetValue(MenuItemTemplateProperty, value); }
    public ICommand? MenuNavigateCommand { get => GetValue(MenuNavigateCommandProperty); set => SetValue(MenuNavigateCommandProperty, value); }
    public bool HasMenu => GetValue(HasMenuProperty);
    private DrawingMenuFlyout? _menu;
    private IDisposable? _menuSourceLease, _menuCommandLease;
    private Command<object?>? _menuAction;

    private void MenuSourceChanged()
    {
        _menuSourceLease?.Dispose(); _menuSourceLease = null;
        if (MenuItemsSource is INotifyCollectionChanged collection)
            _menuSourceLease = new DrawingWeakCollectionSubscription<DrawingBreadcrumbItem>(collection, this, static (owner, _, _) => owner.UpdateHasMenu());
        if (MenuItemsSource is not null)
        {
            if (_menu is null)
            {
                _menuAction = new Command<object?>(option => MenuNavigateCommand?.Execute(option), option => MenuNavigateCommand?.CanExecute(option) ?? true);
                _menu = new DrawingMenuFlyout { MenuPlacement = DrawingDropdownPlacement.BottomLeft };
                UpdateMenuTemplate(); LogicalOnlyChildren.Add(_menu);
            }
            _menu.ItemsSource = MenuItemsSource;
        }
        else if (_menu is not null) _menu.ItemsSource = null;
        UpdateHasMenu();
    }
    private void UpdateHasMenu()
    {
        var hasItems = false;
        if (MenuItemsSource is { } source)
        {
            var iterator = source.GetEnumerator();
            try { hasItems = iterator.MoveNext(); } finally { (iterator as IDisposable)?.Dispose(); }
        }
        SetValue(HasMenuKey, hasItems);
        if (!hasItems) CloseDropDown();
        if (Command is Command<int> command) command.RaiseCanExecuteChanged();
    }
    private void UpdateMenuTemplate()
    {
        if (_menu is not null) _menu.ItemTemplate = new DrawingDataTemplate(value => new DrawingMenuItem
        { Content = value, ContentTemplate = MenuItemTemplate, AutomationName = value?.ToString(), Command = _menuAction, CommandParameter = value });
    }
    private void MenuCommandChanged(ICommand? command)
    {
        _menuCommandLease?.Dispose(); _menuCommandLease = null;
        if (command is not null) _menuCommandLease = new WeakEventSubscription<ICommand, DrawingBreadcrumbItem>(command, this,
            static (source, handler) => source.CanExecuteChanged += handler, static (source, handler) => source.CanExecuteChanged -= handler,
            static (owner, _, _) => owner.RefreshMenuCommand());
        RefreshMenuCommand();
    }
    internal void RefreshMenuCommand() => _menuAction?.RaiseCanExecuteChanged();
    protected override void OnDispose()
    {
        CloseDropDown();
        if (_menuButton is not null) _menuButton.Click -= OpenMenu; _menuButton = null;
        _menuSourceLease?.Dispose(); _menuCommandLease?.Dispose();
        _menuSourceLease = _menuCommandLease = null; base.OnDispose(); _menu = null; _menuAction = null;
    }
}
