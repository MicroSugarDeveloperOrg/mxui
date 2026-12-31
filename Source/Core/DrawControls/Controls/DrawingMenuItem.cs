using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless command/header node. Child nodes remain logical children when their popup is closed.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Items))]
[DrawingPseudoClasses("checked", "expanded", "group-header", "horizontal-menu", "icon", "navigation-selected", "open", "radio", "selected", "selected-path", "toggle", "toplevel")]
public partial class DrawingMenuItem : DrawingButton, IDrawingMenuItem, IDrawingSemanticRadioElement, IDrawingSemanticExpandCollapseElement
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingMenuItem);
    public DrawingSemanticExpansionState SemanticExpansionState => !HasSubMenu ? DrawingSemanticExpansionState.Leaf : IsGroupHeader ? DrawingSemanticExpansionState.Expanded : (UsesInlineChildren ? IsExpanded : IsSubMenuOpen) ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed;
    public bool SetSemanticExpanded(bool expanded) { if (IsGroupHeader || IsDisposed || !IsVisible || !IsInputEnabled || !HasSubMenu) return false; if (UsesInlineChildren) { IsExpanded = expanded; return IsExpanded == expanded; } IsSubMenuOpen = expanded; return !IsDisposed && IsSubMenuOpen == expanded; }
    // Closed submenu/context-menu nodes keep commands, bindings and logical ownership,
    // but have no reason to construct their full chrome while the page is navigating.
    protected override bool DeferTemplateApplication => VisualParent is null &&
        LogicalParent is DrawingMenuItem or DrawingContextMenu;
    public override void OnVisualParentChanged(DrawingParentChangedEventArgs e)
    {
        base.OnVisualParentChanged(e);
        if (!IsDisposed) { RefreshMenuState(); if (e.NewParent is not null) ApplyTemplate(); }
    }
    // Header is the menu vocabulary for the same borrowed content slot, not a second content owner.
    public static readonly BindableProperty<DrawingContentControl, object?> HeaderProperty = ContentProperty;
    public object? Header { get => Content; set => Content = value; }
    public static readonly BindableProperty<DrawingContentControl, IDrawingDataTemplate?> HeaderTemplateProperty = ContentTemplateProperty;
    public IDrawingDataTemplate? HeaderTemplate { get => ContentTemplate; set => ContentTemplate = value; }
    public static readonly BindableProperty<DrawingMenuItem, object?> IconProperty =
        BindableProperty<DrawingMenuItem, object?>.Create(nameof(Icon), null,
            validateValue: static (item, value) => CanAcceptSlot(item, value, item.Icon),
            propertyChanged: static (item, old, value) => item.ChangeIcon(old, value), options: BindablePropertyOptions.AffectsMeasure);
    public object? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    private void ChangeIcon(object? old, object? value)
    {
        if (old is IDrawingElement before) { before.Disposed -= IconDisposed; LogicalOnlyChildren.Remove(before); }
        if (value is IDrawingElement after) { LogicalOnlyChildren.Add(after); after.Disposed += IconDisposed; }
    }
    private void IconDisposed(object? sender, EventArgs e) { if (ReferenceEquals(Icon, sender)) Icon = null; }
    public static readonly BindableProperty<DrawingMenuItem, bool> IsSubMenuOpenProperty =
        BindableProperty<DrawingMenuItem, bool>.Create(nameof(IsSubMenuOpen), false,
            propertyChanged: static (item, old, open) => { item.SynchronizePopup(); if (open && !old && !item.IsDisposed) item.SubmenuOpened?.Invoke(item, EventArgs.Empty); }, defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingMenuItem, MenuItemToggleType> ToggleTypeProperty =
        BindableProperty<DrawingMenuItem, MenuItemToggleType>.Create(nameof(ToggleType), MenuItemToggleType.None,
            validateValue: static (_, value) => value is MenuItemToggleType.None or MenuItemToggleType.CheckBox or MenuItemToggleType.Radio);
    public static readonly BindableProperty<DrawingMenuItem, bool> IsCheckedProperty =
        BindableProperty<DrawingMenuItem, bool>.Create(nameof(IsChecked), false,
            propertyChanged: static (item, _, value) => { if (value) item.SynchronizeRadioGroup(); }, defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingMenuItem, string?> GroupNameProperty =
        BindableProperty<DrawingMenuItem, string?>.Create(nameof(GroupName), null);
    public static readonly BindableProperty<DrawingMenuItem, string?> InputGestureProperty =
        BindableProperty<DrawingMenuItem, string?>.Create(nameof(InputGesture), null, options: BindablePropertyOptions.AffectsMeasure);
    private static readonly BindablePropertyKey<DrawingMenuItem, bool> HasSubMenuKey =
        BindableProperty<DrawingMenuItem, bool>.CreateReadOnly(nameof(HasSubMenu), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMenuItem, bool> HasSubMenuProperty = HasSubMenuKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingMenuItem, bool> IsSelectedKey =
        BindableProperty<DrawingMenuItem, bool>.CreateReadOnly(nameof(IsSelected), false);
    public static readonly BindableProperty<DrawingMenuItem, bool> IsSelectedProperty = IsSelectedKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingMenuItem, bool> IsTopLevelKey =
        BindableProperty<DrawingMenuItem, bool>.CreateReadOnly(nameof(IsTopLevel), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMenuItem, bool> IsTopLevelProperty = IsTopLevelKey.BindableProperty;
    public bool IsSubMenuOpen { get => GetValue(IsSubMenuOpenProperty); set { SetValue(IsSubMenuOpenProperty, value); if (!value) _popup?.Close(false); } }
    public MenuItemToggleType ToggleType { get => GetValue(ToggleTypeProperty); set => SetValue(ToggleTypeProperty, value); }
    public bool IsChecked { get => GetValue(IsCheckedProperty); set => SetValue(IsCheckedProperty, value); }
    public string? GroupName { get => GetValue(GroupNameProperty); set => SetValue(GroupNameProperty, value); }
    /// <summary>A display hint only. Use HotKey to activate a shortcut.</summary>
    public string? InputGesture { get => GetValue(InputGestureProperty); set => SetValue(InputGestureProperty, value); }
    public bool HasSubMenu => GetValue(HasSubMenuProperty);
    public bool IsSelected => GetValue(IsSelectedProperty);
    public bool IsTopLevel => GetValue(IsTopLevelProperty);
    public DrawingMenuItemCollection Items { get; }
    IDrawingElementCollection IDrawingMenuItem.Items => Items;
    private DrawingMenuPopup? _popup;
    private readonly DrawingMenuItemsSource _sourceBinding;
    public static readonly BindableProperty<DrawingMenuItem, IEnumerable?> ItemsSourceProperty =
        BindableProperty<DrawingMenuItem, IEnumerable?>.Create(nameof(ItemsSource), null,
            validateValue: static (item, source) => item._sourceBinding?.CanAccept(source) ?? true,
            propertyChanged: static (item, _, _) => item._sourceBinding?.SourceChanged());
    public static readonly BindableProperty<DrawingMenuItem, IDrawingDataTemplate?> ItemTemplateProperty =
        BindableProperty<DrawingMenuItem, IDrawingDataTemplate?>.Create(nameof(ItemTemplate), null,
            propertyChanged: static (item, _, _) => item._sourceBinding?.Refresh());
    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public IDrawingDataTemplate? ItemTemplate { get => GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public void RefreshItems() => _sourceBinding.Refresh();
    private bool _syncing, _pendingClose;
    private enum HoverOpenSuppression { None, UntilMouseExit, UntilHoverExit }
    private HoverOpenSuppression _hoverSuppression;
    internal void SuppressHoverOpenUntilExit(bool onlyWhenHovered = false)
    {
        // Native teardown can cancel the input session while the same keyboard
        // close is in progress. It must not downgrade the physical-exit guard.
        if (onlyWhenHovered && _hoverSuppression == HoverOpenSuppression.UntilMouseExit) return;
        // Pointer commands can close after the mouse already entered a child
        // popup: that header has no outstanding exit to wait for. Keyboard
        // dismissal must still survive synthetic re-entry on focus restoration.
        var root = VisualRoot;
        _hoverSuppression = onlyWhenHovered && (root is null ||
            root is IDrawingPointerPresence pointer && !pointer.IsMouseOver(this))
            ? HoverOpenSuppression.None
            : onlyWhenHovered ? HoverOpenSuppression.UntilHoverExit : HoverOpenSuppression.UntilMouseExit;
    }
    internal bool OwnsMenuFocus =>
        VisualRoot is IDrawingScene { IsFocused: true, FocusedElement: { } focused } &&
            DrawingInputOwnership.IsWithin(focused, this) ||
        (IsGroupHeader || IsSubMenuOpen) && Items.OfType<DrawingMenuItem>().Any(item => item.OwnsMenuFocus);
    public DrawingMenuItem()
    {
        Items = new(this);
        _sourceBinding = new(this, Items, () => ItemsSource, () => ItemTemplate, UpdateHasSubMenu);
        Items.ContentsChanged += (_, _) => UpdateHasSubMenu();
        HorizontalContentAlignment = HorizontalAlignment.Left;
        PointerEntered += (_, e) =>
        {
            RaisePointerItem(true, e);
            if (e.Device != PointerDeviceType.Mouse || !IsEnabledEffective || _hoverSuppression != HoverOpenSuppression.None) return;
            CancelHoverCloseChain();
            var wasOpen = DrawingMenuNavigation.Siblings(this)?.OfType<DrawingMenuItem>().Any(item => item.IsSubMenuOpen) == true;
            Select();
            if (!UsesInlineChildren && HasSubMenu && (!IsTopLevel || wasOpen || NavigationMenu?.SubMenuTrigger == DrawingMenuOpenTrigger.Hover))
            {
                _openingOnHover = true;
                try { IsSubMenuOpen = true; }
                finally { _openingOnHover = false; }
            }
        };
        PointerExited += (_, e) =>
        {
            RaisePointerItem(false, e);
            // Unknown is the scene's focus/ancestry cleanup. Retire an ordinary
            // hover episode, but keep keyboard dismissal across focus handoffs.
            // A touch exit is unrelated to the mouse's presence.
            if (e.Device == PointerDeviceType.Mouse || e.Device == PointerDeviceType.Unknown &&
                _hoverSuppression == HoverOpenSuppression.UntilHoverExit)
                _hoverSuppression = HoverOpenSuppression.None;
            if (e.Device == PointerDeviceType.Mouse) ScheduleHoverClose();
        };
    }
    private void UpdateHasSubMenu()
    { if (!IsDisposed) { SetValue(HasSubMenuKey, _sourceBinding?.HasItems ?? Items.Count > 0); SynchronizePopup(); } }
    internal void Select()
    {
        if (DrawingMenuNavigation.NavigationSiblings(this) is { } siblings)
            foreach (var item in siblings.ToArray().OfType<DrawingMenuItem>())
                if (!ReferenceEquals(item, this)) { item.CloseSubMenu(); item.SetSelected(false); }
        SetSelected(true);
    }
    internal void SetSelected(bool value) { if (!IsDisposed) SetValue(IsSelectedKey, value); }
    internal void RefreshMenuState()
    {
        if (IsDisposed) return;
        SetValue(IsTopLevelKey, !IsInOverflow && DrawingMenuNavigation.NavigationParent(this) is DrawingMenu);
        if (IsFocused && !Focusable) OnLostFocus(EventArgs.Empty);
        SynchronizeRadioGroup();
    }
    private void SynchronizeRadioGroup()
    {
        if (!IsChecked || ToggleType != MenuItemToggleType.Radio || DrawingMenuNavigation.Siblings(this) is not { } siblings) return;
        foreach (var item in siblings.ToArray().OfType<DrawingMenuItem>())
            if (!ReferenceEquals(item, this) && item.ToggleType == MenuItemToggleType.Radio && item.GroupName == GroupName && item.IsChecked) item.IsChecked = false;
    }
    private void EnsurePopup()
    {
        if (_popup is not null) { _popup.ResumePresentation(); return; }
        _popup = new DrawingMenuPopup(this);
        LogicalOnlyChildren.Add(_popup);
        _popup.PointerEntered += (_, _) => CancelHoverCloseChain();
        _popup.PointerExited += (_, _) => ScheduleHoverClose();
        _popup.Closed += (_, _) =>
        {
            DrawingMenuNavigation.CloseItems(Items);
            if (!IsDisposed) { SetValue(IsSubMenuOpenProperty, false); _pendingClose = IsSubMenuOpen; }
        };
    }
    private bool _openingOnHover;
    private void SynchronizePopup()
    {
        if (_syncing || IsDisposed) return;
        _syncing = true;
        try
        {
            if (UsesInlineChildren || !IsSubMenuOpen || !HasSubMenu || !IsEnabledEffective || VisualRoot is not IDrawingPopupHost)
            { _popup?.Close(false); return; }
            using var timing = Rendering.RenderPerformanceDiagnostics.Sink is not null && _popup?.MountedHost is null ?
                Rendering.RenderPerformanceDiagnostics.Begin("Menu.Open", Header as string ?? nameof(DrawingMenuItem)) : default;
            // Preparing borrowed menu children also changes the live scene. Keep
            // input validation outside the complete prepare/select/mount operation.
            using var update = BeginSceneUpdate();
            using (Rendering.RenderPerformanceDiagnostics.Sink is not null && _popup is null ?
                Rendering.RenderPerformanceDiagnostics.Begin("Menu.Prepare", Header as string ?? nameof(DrawingMenuItem)) : default) EnsurePopup();
            Select();
            _popup!.Placement = SubMenuPlacement ?? NavigationMenu?.SubMenuPlacement ?? (IsTopLevel && NavigationMenu?.Mode is null or DrawingMenuMode.Horizontal ? PopupPlacement.Bottom : PopupPlacement.Right);
            if (!_popup.IsOpen) _popup.FocusOnOpen = !_openingOnHover;
            _popup.IsOpen = true;
        }
        catch { SetValue(IsSubMenuOpenProperty,false); _pendingClose = IsSubMenuOpen; throw; }
        finally { _syncing = false; }
    }
    internal void OpenSubMenu(bool last = false)
    {
        if (!IsEnabledEffective || !HasSubMenu) return;
        CancelHoverCloseChain();
        if (UsesInlineChildren) { IsExpanded = true; DrawingMenuNavigation.FocusEdge(Items, last); return; }
        using var update = BeginSceneUpdate();
        (DrawingMenuNavigation.Root(this) as DrawingMenu)?.BeginSession();
        IsSubMenuOpen = true;
        if (_popup?.MountedHost is not null) DrawingMenuNavigation.FocusEdge(Items, last);
    }
    internal void CloseSubMenu()
    {
        CancelHoverClose();
        using var update = BeginSceneUpdate();
        DrawingMenuNavigation.CloseItems(Items);
        _popup?.Close(false);
        if (UsesInlineChildren) { _popup?.CloseImmediately(); _popup?.SuspendPresentation(); }
        if (!IsDisposed) SetValue(IsSubMenuOpenProperty, false);
    }
    public override bool TryHandleKeyGesture(KeyEventArgs args) => !HasSubMenu && base.TryHandleKeyGesture(args);
    public override void OnClick(ClickEventArgs? e = null)
    {
        if (IsDisposed || !CanActivate || !IsInputEnabled || !IsVisible) return;
        var target = Command is IInputTargetCommand ? ResolveTarget() : null;
        using var timing = Rendering.RenderPerformanceDiagnostics.Sink is not null && HasSubMenu && !IsSubMenuOpen ?
            Rendering.RenderPerformanceDiagnostics.Begin("Menu.Activate", Header as string ?? nameof(DrawingMenuItem)) : default;
        using (BeginSceneUpdate())
        {
            Select();
            if (HasSubMenu && UsesInlineChildren) { IsExpanded = !IsExpanded; return; }
            if (HasSubMenu) { if (IsSubMenuOpen && !(NavigationMenu?.SubMenuTrigger == DrawingMenuOpenTrigger.Hover && e is { IsKeyboardOriginated: false })) CloseSubMenu(); else OpenSubMenu(); return; }
            if (NavigationMenu is { IsNavigationEnabled: true } navigation) navigation.SelectedKey = Key ?? this;
            if (ToggleType == MenuItemToggleType.CheckBox) IsChecked = !IsChecked;
            else if (ToggleType == MenuItemToggleType.Radio) IsChecked = true;
            // Restore focus and unmount the chain before user code may close the window or mutate Items.
            if (!UsesInlineChildren && !StaysOpenOnClick)
                DrawingMenuNavigation.CloseRoot(this, fromPointer: e is { IsKeyboardOriginated: false },
                    restoreNativeActivation: e is { IsKeyboardOriginated: true } && VisualRoot is DrawingScene { NativePopupNavigationRoot: not null });
        }
        // Complete input validation before invoking an external command/click handler.
        DispatchMenuClick(e, target);
    }
    // Include sibling selection and focus-path changes in the same scene batch.
    // Logical-only items and scene teardown have no live presentation to update.
    private IDisposable? BeginSceneUpdate()
        => DrawingUpdates.Begin(this);
    public static readonly RoutedCommand MoveLeftCommand = new("MoveLeft", typeof(DrawingMenuItem));
    public static readonly RoutedCommand MoveRightCommand = new("MoveRight", typeof(DrawingMenuItem));
    public static readonly RoutedCommand MoveUpCommand = new("MoveUp", typeof(DrawingMenuItem));
    public static readonly RoutedCommand MoveDownCommand = new("MoveDown", typeof(DrawingMenuItem));
    public static readonly RoutedCommand MoveFirstCommand = new("MoveFirst", typeof(DrawingMenuItem));
    public static readonly RoutedCommand MoveLastCommand = new("MoveLast", typeof(DrawingMenuItem));
    public static readonly RoutedCommand CancelInputCommand = new("CancelInput", typeof(DrawingMenuItem));
    public static readonly RoutedCommand CloseMenuCommand = new("CloseMenu", typeof(DrawingMenuItem));
    public static readonly RoutedCommand ConfirmInputCommand = new("ConfirmInput", typeof(DrawingMenuItem));

    static DrawingMenuItem()
    {
        ControlKeyMap.Register<DrawingMenuItem>(
            static (owner, input, target, action) => owner.NavigateMenu(input, action),
            GestureModifiers.Shift,
            (Input.Key.Left, MoveLeftCommand),
            (Input.Key.Right, MoveRightCommand),
            (Input.Key.Up, MoveUpCommand),
            (Input.Key.Down, MoveDownCommand),
            (Input.Key.Home, MoveFirstCommand),
            (Input.Key.End, MoveLastCommand),
            (Input.Key.Escape, CancelInputCommand),
            (Input.Key.F10, CloseMenuCommand),
            (Input.Key.Return, ConfirmInputCommand));
    }

    private KeyEventArgs? _submenuKey;
    internal bool RouteSubmenuKey(KeyEventArgs input)
    {
        var previous = _submenuKey;
        _submenuKey = input;
        try { return TryInvokeInputBinding(input, true, this); }
        finally { _submenuKey = previous; }
    }

    internal virtual void NavigateMenu(KeyEventArgs input, Key action)
    {
        if (ReferenceEquals(input, _submenuKey))
        {
            input.Handled = DrawingMenuNavigation.HandleOpenSubMenuKey(this, input, action);
            if (!input.Handled && action == Input.Key.Escape)
            { SuppressHoverOpenUntilExit(); CloseSubMenu(); Focus(); input.Handled = true; }
            return;
        }
        if (!input.Handled && !input.IsComposing && IsEnabledEffective)
            input.Handled = DrawingMenuNavigation.HandleOpenSubMenuKey(this, input, action)
                || NavigationMenu?.HandleNavigationKey(this, input, action) == true
                || DrawingMenuNavigation.HandleKey(this, input, action);
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        if (!e.Handled && !e.IsComposing && IsEnabledEffective && DrawingMenuNavigation.HandleMnemonic(this, e))
        { e.Handled = true; return; }
        base.OnKeyDown(e);
    }
    public override void OnGotFocus(EventArgs e)
    { Select(); base.OnGotFocus(e); if (VisualParent is IDrawingMenuPresenter presenter) presenter.EnsureVisible(this); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { if (e.OldRoot is not null && !ReferenceEquals(e.OldRoot, e.NewRoot)) CloseSubMenu(); base.OnVisualRootChanged(e); SynchronizePopup(); }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); RefreshMenuState(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        if (property == CommandProperty)
        {
            if (newValue is RoutedCommand command && command.OwnerType == typeof(ApplicationCommands))
                SetControlText(HeaderProperty, "Text." + command.Name);
            else if (oldValue is RoutedCommand old && old.OwnerType == typeof(ApplicationCommands))
                SetControlText(HeaderProperty, null);
        }
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (Items is null) return;
        if (property == ToggleTypeProperty || property == GroupNameProperty) SynchronizeRadioGroup();
        if (property == IsVisibleProperty && !IsVisible) CloseSubMenu();
    }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        if (property == IsSubMenuOpenProperty && _pendingClose) { _pendingClose = false; SetValue(IsSubMenuOpenProperty, false); }
    }
    protected override void OnEffectiveInputStateChanged() { if (!IsEnabledEffective) CloseSubMenu(); base.OnEffectiveInputStateChanged(); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e) { CloseSubMenu(); base.OnTemplateRemoving(e); }
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsSelected) yield return "selected";
        if (IsSubMenuOpen) yield return "open";
        if (IsTopLevel) yield return "toplevel";
        if (IsChecked) yield return "checked";
        if (IsGroupHeader) yield return "group-header";
        if (IsNavigationSelected) yield return "navigation-selected";
        if (HasSelectedDescendant) yield return "selected-path";
        if (PresentationMode == DrawingMenuMode.Horizontal && IsTopLevel) yield return "horizontal-menu";
        if (UsesInlineChildren && IsExpanded) yield return "expanded";
        // MenuItem :icon / :toggle / :radio
        if (Icon is not null) yield return "icon";
        if (ToggleType == MenuItemToggleType.CheckBox) yield return "toggle";
        else if (ToggleType == MenuItemToggleType.Radio) yield return "radio";
    }
    protected override bool IsPseudoClassSource(BindableProperty property) =>
        property == IconProperty || property == ToggleTypeProperty || base.IsPseudoClassSource(property);
    public override DrawingSemanticRole SemanticRole => ToggleType switch
    { MenuItemToggleType.Radio => DrawingSemanticRole.RadioButton, MenuItemToggleType.CheckBox => DrawingSemanticRole.CheckBox, _ => DrawingSemanticRole.Button };
    public bool? SemanticIsChecked => ToggleType == MenuItemToggleType.None ? null : IsChecked;
    public IDrawingElement SemanticGroupScope => LogicalParent ?? this;
    public string? SemanticGroupName => GroupName;
    protected override void OnDispose()
    {
        if (Icon is IDrawingElement icon) icon.Disposed -= IconDisposed;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => _popup?.Dispose()); cleanup.Run(_sourceBinding.Dispose); cleanup.Run(Items.Clear); cleanup.Run(() => base.OnDispose()); cleanup.ThrowIfAny();
    }
}

internal sealed class DrawingMenuPopup : DrawingPopup
{
    internal bool FocusOnOpen { get; set; } = true;
    public override bool TakesFocusOnOpen => FocusOnOpen;
    internal DrawingMenuItem Owner { get; }
    private readonly DrawingMenuPresenter _presenter = new();
    private bool _presenting;
    internal void SuspendPresentation() { if (!_presenting) return; _presenting = false; _presenter.Bind(null); }
    internal void ResumePresentation()
    {
        if (_presenting) return;
        DrawingMenuPresenter.ReleaseRetiringItems(Owner.Items);
        _presenter.Bind(Owner.Items); _presenting = true;
    }
    public override Type StyleKey => typeof(DrawingPopup);
    internal DrawingMenuPopup(DrawingMenuItem owner)
    {
        Owner = owner; PlacementTarget = owner; MatchTargetWidth = false; MaxPopupHeight = 480;
        Content = _presenter; ResumePresentation();
    }
    public override bool ContainsInputTarget(IDrawingElement? hit) =>
        DrawingMenuNavigation.Root(Owner) is { } root && DrawingMenuNavigation.BelongsTo(hit, root) || base.ContainsInputTarget(hit);
    public override void DismissFromPointer()
    {
        if (!IsUsingOverlayLayer && Owner.NavigationMenu is { } menu)
        {
            var trigger = Owner;
            while (DrawingMenuNavigation.NavigationParent(trigger) is DrawingMenuItem parent) trigger = parent;
            menu.Close(restoreFocus: true, nativeTrigger: trigger);
        }
        else DrawingMenuNavigation.CloseRoot(Owner);
    }
    public override bool DismissFromKey(KeyEventArgs args)
    {
        if (Owner.RouteSubmenuKey(args)) return true;
        if (args.Key == Key.Tab) DrawingMenuNavigation.CloseRoot(Owner);
        return false;
    }
    protected override void OnDispose() { _presenter.Bind(null); base.OnDispose(); _presenter.Dispose(); }
}
