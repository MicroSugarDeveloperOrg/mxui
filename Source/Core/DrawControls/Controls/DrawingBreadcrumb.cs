using System.Windows.Input;
using System.Collections;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Data-driven hierarchy navigation. The last item is current unless CurrentIndex is
/// explicitly bound; item content is supplied through the ordinary ItemTemplate contract.</summary>
public class DrawingBreadcrumb : DrawingItemsControl, IDrawingSemanticElement
{
    public static readonly BindableProperty<DrawingBreadcrumb, string?> AutomationNameProperty =
        BindableProperty<DrawingBreadcrumb, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Group;
    public string? SemanticName => AutomationName ?? DrawingControlText.Get(this, "Navigation.Breadcrumb");
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => Focus();
    public static readonly BindableProperty<DrawingBreadcrumb, int> CurrentIndexProperty = BindableProperty<DrawingBreadcrumb, int>.Create(nameof(CurrentIndex), -1,
        validateValue: static (_, value) => value >= -1, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (owner, _, _) => owner.Synchronize());
    public static readonly BindableProperty<DrawingBreadcrumb, string> SeparatorProperty = BindableProperty<DrawingBreadcrumb, string>.Create(nameof(Separator), "/",
        validateValue: static (_, value) => value is not null, propertyChanged: static (owner, _, _) => owner.Synchronize());
    public static readonly BindableProperty<DrawingBreadcrumb, ICommand?> NavigateCommandProperty = BindableProperty<DrawingBreadcrumb, ICommand?>.Create(nameof(NavigateCommand), null,
        propertyChanged: static (owner, _, command) => owner.ObserveCommand(command));
    public static readonly BindableProperty<DrawingBreadcrumb, Func<object?, bool>?> ItemEnabledSelectorProperty = BindableProperty<DrawingBreadcrumb, Func<object?, bool>?>.Create(nameof(ItemEnabledSelector), null,
        propertyChanged: static (owner, _, _) => owner.Synchronize());
    public int CurrentIndex { get => GetValue(CurrentIndexProperty); set => SetValue(CurrentIndexProperty, value); }
    public string Separator { get => GetValue(SeparatorProperty); set => SetValue(SeparatorProperty, value); }
    public ICommand? NavigateCommand { get => GetValue(NavigateCommandProperty); set => SetValue(NavigateCommandProperty, value); }
    public Func<object?, bool>? ItemEnabledSelector { get => GetValue(ItemEnabledSelectorProperty); set => SetValue(ItemEnabledSelectorProperty, value); }
    public static readonly BindableProperty<DrawingBreadcrumb, Func<object?, IEnumerable?>?> ItemMenuSourceSelectorProperty = BindableProperty<DrawingBreadcrumb, Func<object?, IEnumerable?>?>.Create(nameof(ItemMenuSourceSelector), null,
        propertyChanged: static (owner, _, _) => owner.Synchronize());
    public static readonly BindableProperty<DrawingBreadcrumb, IDrawingDataTemplate?> MenuItemTemplateProperty = BindableProperty<DrawingBreadcrumb, IDrawingDataTemplate?>.Create(nameof(MenuItemTemplate), null,
        propertyChanged: static (owner, _, _) => owner.Synchronize());
    public static readonly BindableProperty<DrawingBreadcrumb, ICommand?> MenuNavigateCommandProperty = BindableProperty<DrawingBreadcrumb, ICommand?>.Create(nameof(MenuNavigateCommand), null,
        propertyChanged: static (owner, _, command) => owner.ObserveMenuCommand(command));
    public static readonly BindableProperty<DrawingBreadcrumb, object?> SelectedMenuItemProperty = BindableProperty<DrawingBreadcrumb, object?>.Create(nameof(SelectedMenuItem), null, defaultBindingMode: BindingMode.TwoWay);
    public Func<object?, IEnumerable?>? ItemMenuSourceSelector { get => GetValue(ItemMenuSourceSelectorProperty); set => SetValue(ItemMenuSourceSelectorProperty, value); }
    public IDrawingDataTemplate? MenuItemTemplate { get => GetValue(MenuItemTemplateProperty); set => SetValue(MenuItemTemplateProperty, value); }
    public ICommand? MenuNavigateCommand { get => GetValue(MenuNavigateCommandProperty); set => SetValue(MenuNavigateCommandProperty, value); }
    public object? SelectedMenuItem { get => GetValue(SelectedMenuItemProperty); set => SetValue(SelectedMenuItemProperty, value); }
    private readonly Command<int> _navigate;
    private IDisposable? _commandSubscription;
    private IDisposable? _menuCommandSubscription;
    private static readonly IDrawingDataTemplate TextTemplate = new DrawingDataTemplate(static value =>
    {
        var text = new DrawingTextBlock { Text = value?.ToString() ?? "", Theme = null };
        text.SetBinding(DrawingTextBlock.ForegroundProperty, new DrawingSourceBinding(DrawingSourceReference.Ancestor<DrawingBreadcrumbItem>(),
            static owner => ((DrawingBreadcrumbItem)owner).Foreground, nameof(DrawingBreadcrumbItem.Foreground)));
        return text;
    });
    protected override IDrawingDataTemplate DefaultDataTemplate => TextTemplate;
    public DrawingBreadcrumb()
    {
        _navigate = new Command<int>(Navigate, CanActivateItem);
    }

    public static readonly RoutedCommand MoveLeftCommand = new("MoveLeft", typeof(DrawingBreadcrumb));
    public static readonly RoutedCommand MoveRightCommand = new("MoveRight", typeof(DrawingBreadcrumb));
    public static readonly RoutedCommand MoveFirstCommand = new("MoveFirst", typeof(DrawingBreadcrumb));
    public static readonly RoutedCommand MoveLastCommand = new("MoveLast", typeof(DrawingBreadcrumb));

    static DrawingBreadcrumb()
    {
        ControlKeyMap.Register<DrawingBreadcrumb>(
            static (owner, input, target, action) => owner.MoveRoute(input, target, action),
            GestureModifiers.None,
            (Key.Left, MoveLeftCommand),
            (Key.Right, MoveRightCommand),
            (Key.Home, MoveFirstCommand),
            (Key.End, MoveLastCommand));
    }

    private void MoveRoute(KeyEventArgs args, IDrawingElement source, Key action)
    {
        if (args.Handled || !IsInputEnabled || args.IsComposing || args.IsTextInputReserved) return;
        var key = DrawingFlowLayout.LogicalKey(this, action);
        if (key is not (Key.Left or Key.Right or Key.Home or Key.End)) return;
        var index = -1;
        for (var element = source; element is not null && !ReferenceEquals(element, this); element = element.VisualParent)
            if (element is DrawingBreadcrumbItem { CommandParameter: int current }) { index = current; break; }
        if (index < 0) return;
        var direction = key is Key.Left or Key.End ? -1 : 1;
        var next = key == Key.Home ? 0 : key == Key.End ? ItemContainers.Count - 1 : index + direction;
        args.Handled = FocusRoute(next, direction);
    }

    private bool FocusRoute(int index, int direction)
    {
        for (; index >= 0 && index < ItemContainers.Count; index += direction)
            if (ItemContainers[index].TemplateRoot is DrawingBreadcrumbItem { CanActivate: true } item && item.Focus()) return true;
        return false;
    }
    private sealed class BreadcrumbContainer : DrawingItemContainer
    {
        private readonly IDisposable? _modelSubscription;
        private readonly DrawingBreadcrumb _owner;
        internal BreadcrumbContainer(DrawingBreadcrumb owner, object? item, IDrawingDataTemplate template) : base(item, template)
        {
            _owner = owner;
            if (item is INotifyPropertyChanged notifier)
                _modelSubscription = new DrawingWeakPropertySubscription<BreadcrumbContainer>(notifier, this,
                    static (target, _, _, _) => { if (target._owner.ItemContainers.Contains(target)) target._owner.Synchronize(); }, 0);
        }
        internal override bool CanRecycle => false;
        protected override void OnDispose() { _modelSubscription?.Dispose(); base.OnDispose(); }
    }
    protected override DrawingItemContainer CreateContainer(object? item, IDrawingDataTemplate template)
        => new BreadcrumbContainer(this, item, new DrawingDataTemplate(value =>
        {
            var root = new DrawingBreadcrumbItem { Content = value, ContentTemplate = template, CommandParameter = -1, Command = _navigate };
            root.MenuNavigateCommand = new Command<object?>(option => SelectMenu(root, value, option), option => CanSelectMenu(root, value, option));
            return root;
        }));
    protected override void OnContainersChanged() { base.OnContainersChanged(); Synchronize(); }
    protected override void OnItemsChanged() { base.OnItemsChanged(); Synchronize(); }
    private bool Synchronize()
    {
        if (IsDisposed) return false;
        var changed = false;
        var count = ItemContainers.Count; var current = CurrentIndex < 0 || CurrentIndex >= count ? count - 1 : CurrentIndex;
        for (var index = 0; index < count; index++)
            if (ItemContainers[index].TemplateRoot is DrawingBreadcrumbItem item)
            {
                changed |= !Equals(item.CommandParameter, index) || item.IsCurrent != (index == current) || item.HasSeparator != (index < count - 1) || item.Separator != Separator;
                item.CommandParameter = index; item.IsCurrent = index == current; item.HasSeparator = index < count - 1; item.Separator = Separator;
                item.MenuItemsSource = ItemMenuSourceSelector?.Invoke(ItemContainers[index].Item);
                item.MenuItemTemplate = MenuItemTemplate;
                item.RefreshMenuCommand();
            }
        _navigate?.RaiseCanExecuteChanged();
        return changed;
    }
    protected override Size MeasureOverride(Size constraint)
    { var size = base.MeasureOverride(constraint); return Synchronize() ? base.MeasureOverride(constraint) : size; }
    private bool CanNavigate(int index)
    {
        var count = ItemContainers.Count;
        return !IsDisposed && IsInputEnabled && index >= 0 && index < count && index != (CurrentIndex < 0 || CurrentIndex >= count ? count - 1 : CurrentIndex)
            && ItemEnabledSelector?.Invoke(ItemContainers[index].Item) != false && (NavigateCommand?.CanExecute(ItemContainers[index].Item) ?? true);
    }
    private bool CanActivateItem(int index) => CanNavigate(index) || !IsDisposed && IsInputEnabled && index >= 0 && index < ItemContainers.Count &&
        ItemEnabledSelector?.Invoke(ItemContainers[index].Item) != false && ItemContainers[index].TemplateRoot is DrawingBreadcrumbItem { HasMenu: true };
    private bool CanSelectMenu(DrawingBreadcrumbItem root, object? route, object? option)
        => !IsDisposed && IsInputEnabled && !root.IsDisposed && root.IsEnabled && ItemEnabledSelector?.Invoke(route) != false &&
           ItemContainers.Any(container => ReferenceEquals(container.TemplateRoot, root) && ReferenceEquals(container.Item, route)) &&
           root.MenuItemsSource?.Cast<object?>().Any(item => Equals(item, option)) == true &&
           (MenuNavigateCommand?.CanExecute(new DrawingBreadcrumbMenuSelection(route, option)) ?? true);
    private void SelectMenu(DrawingBreadcrumbItem root, object? route, object? option)
    {
        if (!CanSelectMenu(root, route, option)) return;
        SelectedMenuItem = option; MenuNavigateCommand?.Execute(new DrawingBreadcrumbMenuSelection(route, option));
    }
    private void ObserveMenuCommand(ICommand? command)
    {
        _menuCommandSubscription?.Dispose(); _menuCommandSubscription = null;
        if (command is not null) _menuCommandSubscription = new WeakEventSubscription<ICommand, DrawingBreadcrumb>(command, this,
            static (source, handler) => source.CanExecuteChanged += handler, static (source, handler) => source.CanExecuteChanged -= handler,
            static (owner, _, _) => owner.Synchronize());
        Synchronize();
    }
    public bool NavigateTo(int index) { if (!CanNavigate(index)) return false; Navigate(index); return true; }
    private void Navigate(int index)
    {
        if (!CanNavigate(index)) return;
        var value = ItemContainers[index].Item; var command = NavigateCommand;
        var item = ItemContainers[index].TemplateRoot as DrawingBreadcrumbItem;
        var restoreFocus = item is not null && DrawingFocus.IsFocusWithin(item);
        CurrentIndex = index; command?.Execute(value);
        if (restoreFocus && !IsDisposed && DrawingTree.GetVisualRoot(this) is IDrawingScene scene &&
            (scene.FocusedElement is null || ReferenceEquals(scene.FocusedElement, item) && !item!.IsInputEnabled))
        {
            if (!FocusRoute(index - 1, -1)) FocusRoute(index + 1, 1);
        }
    }
    private void ObserveCommand(ICommand? command)
    {
        _commandSubscription?.Dispose(); _commandSubscription = null;
        if (command is not null) _commandSubscription = new WeakEventSubscription<ICommand, DrawingBreadcrumb>(command, this,
            static (source, handler) => source.CanExecuteChanged += handler, static (source, handler) => source.CanExecuteChanged -= handler,
            static (owner, _, _) => owner.Synchronize());
        Synchronize();
    }
    protected override void OnEffectiveInputStateChanged() { base.OnEffectiveInputStateChanged(); _navigate?.RaiseCanExecuteChanged(); }
    protected override void OnDispose() { _commandSubscription?.Dispose(); _menuCommandSubscription?.Dispose(); _commandSubscription = _menuCommandSubscription = null; base.OnDispose(); }
}

/// <summary>The chosen candidate and its owning path node; the application decides how to change the path.</summary>
public sealed record DrawingBreadcrumbMenuSelection(object? Route, object? Item);

/// <summary>Navigation action container. Its template owns icon/text and separator presentation.</summary>
public partial class DrawingBreadcrumbItem : DrawingButton
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingBreadcrumbItem);
    public static readonly BindableProperty<DrawingBreadcrumbItem, bool> IsCurrentProperty = BindableProperty<DrawingBreadcrumbItem, bool>.Create(nameof(IsCurrent), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingBreadcrumbItem, bool> HasSeparatorProperty = BindableProperty<DrawingBreadcrumbItem, bool>.Create(nameof(HasSeparator), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingBreadcrumbItem, string> SeparatorProperty = BindableProperty<DrawingBreadcrumbItem, string>.Create(nameof(Separator), "/", options: BindablePropertyOptions.AffectsMeasure);
    public bool IsCurrent { get => GetValue(IsCurrentProperty); set => SetValue(IsCurrentProperty, value); }
    public override string? SemanticName => base.SemanticName ?? Content?.ToString();
    public bool HasSeparator { get => GetValue(HasSeparatorProperty); set => SetValue(HasSeparatorProperty, value); }
    public string Separator { get => GetValue(SeparatorProperty); set => SetValue(SeparatorProperty, value); }
}
