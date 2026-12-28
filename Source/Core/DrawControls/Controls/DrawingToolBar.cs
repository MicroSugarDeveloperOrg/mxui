using System.Collections;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless command strip with bounded data realization and scene-local overflow.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Items))]
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ItemsPresenter", typeof(IDrawingToolBarPresenter), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_OverflowButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_OverflowPopup", typeof(DrawingFlyout), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_OverflowPresenter", typeof(IDrawingBorrowedItemsPresenter), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingToolBar : DrawingTemplatedControl, IDrawingToolBar, IDrawingSemanticElement
{
    protected override bool DrawOwnBackground => false;
    public DrawingToolBarItemCollection Items { get; }
    IDrawingElementCollection IDrawingToolBar.Items => Items;
    public static readonly BindableProperty<DrawingToolBar, Orientation> OrientationProperty =
        BindableProperty<DrawingToolBar, Orientation>.Create(nameof(Orientation), Orientation.Horizontal,
            validateValue: static (_, value) => value is Orientation.Horizontal or Orientation.Vertical,
            options: BindablePropertyOptions.AffectsMeasure, propertyChanged: static (control, _, _) => control.SynchronizePresenter());
    public static readonly BindableProperty<DrawingToolBar, double> SpacingProperty =
        BindableProperty<DrawingToolBar, double>.Create(nameof(Spacing), 8d,
            validateValue: static (_, value) => DrawingRangeBase.Finite(value) && value >= 0,
            options: BindablePropertyOptions.AffectsMeasure, propertyChanged: static (control, _, _) => control.SynchronizePresenter());
    public static readonly BindableProperty<DrawingToolBar, IEnumerable?> ItemsSourceProperty =
        BindableProperty<DrawingToolBar, IEnumerable?>.Create(nameof(ItemsSource), null,
            validateValue: static (control, source) => control._source.CanAccept(source),
            propertyChanged: static (control, _, _) => control._source.SourceChanged());
    public static readonly BindableProperty<DrawingToolBar, IDrawingDataTemplate?> ItemTemplateProperty =
        BindableProperty<DrawingToolBar, IDrawingDataTemplate?>.Create(nameof(ItemTemplate), null,
            propertyChanged: static (control, _, _) => control._source.Refresh());
    private static readonly BindablePropertyKey<DrawingToolBar, bool> HasOverflowItemsKey =
        BindableProperty<DrawingToolBar, bool>.CreateReadOnly(nameof(HasOverflowItems), false);
    public static readonly BindableProperty<DrawingToolBar, bool> HasOverflowItemsProperty = HasOverflowItemsKey.BindableProperty;
    public static readonly BindableProperty<DrawingToolBar, bool> IsOverflowOpenProperty =
        BindableProperty<DrawingToolBar, bool>.Create(nameof(IsOverflowOpen), false,
            propertyChanged: static (control, _, _) => control.SynchronizeOverflow(), defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingToolBar, double> OverflowButtonExtentProperty =
        BindableProperty<DrawingToolBar, double>.Create(nameof(OverflowButtonExtent), 32d,
            validateValue: static (_, value) => DrawingRangeBase.Positive(value), options: BindablePropertyOptions.AffectsMeasure,
            propertyChanged: static (control, _, _) => control.SynchronizePresenter());
    public static readonly BindableProperty<DrawingElement, DrawingToolBarOverflowMode> OverflowModeProperty =
        BindableProperty<DrawingElement, DrawingToolBarOverflowMode>.CreateAttached("OverflowMode", DrawingToolBarOverflowMode.Auto,
            validateValue: static (_, value) => value is DrawingToolBarOverflowMode.Auto or DrawingToolBarOverflowMode.Never or DrawingToolBarOverflowMode.Always,
            options: BindablePropertyOptions.AffectsMeasure,
            propertyChanged: static (element, _, _) => { if (element.LogicalParent is DrawingToolBar bar) bar.SynchronizePresenter(); });
    public static DrawingToolBarOverflowMode GetOverflowMode(DrawingElement element) => element.GetValue(OverflowModeProperty);
    public static void SetOverflowMode(DrawingElement element, DrawingToolBarOverflowMode value) => element.SetValue(OverflowModeProperty, value);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public IDrawingDataTemplate? ItemTemplate { get => GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public static readonly BindableProperty<DrawingToolBar, string?> AutomationNameProperty =
        BindableProperty<DrawingToolBar, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Group;
    public string? SemanticName => AutomationName ?? DrawingControlText.Get(this, "Toolbar.Label");
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => !IsDisposed && IsVisible && IsInputEnabled && Focus();
    public bool HasOverflowItems => GetValue(HasOverflowItemsProperty);
    public bool IsOverflowOpen { get => GetValue(IsOverflowOpenProperty); set => SetValue(IsOverflowOpenProperty, value); }
    public double OverflowButtonExtent { get => GetValue(OverflowButtonExtentProperty); set => SetValue(OverflowButtonExtentProperty, value); }
    public IReadOnlyList<IDrawingElement> OverflowItems { get; private set; } = Array.Empty<IDrawingElement>();
    private readonly DrawingToolBarItemsSource _source;
    private IDrawingToolBarPresenter? _presenter;
    private PresentationContext? _presentation;
    private IReadOnlyList<IDrawingElement> _inlineItems = Array.Empty<IDrawingElement>();
    private DrawingButton? _overflowButton;
    private DrawingFlyout? _popup;
    private IDrawingBorrowedItemsPresenter? _overflowPresenter;
    private IDisposable? _overflowKeys;
    private bool _synchronizing, _pendingClose;
    internal DrawingButton? OverflowButton => _overflowButton;
    internal DrawingFlyout? OverflowPopup => _popup;
    internal bool CanOverflow => _overflowButton is { IsDisposed: false } && _popup is { IsDisposed: false } && _overflowPresenter is { IsDisposed: false };
    public DrawingToolBar()
    {
        Items = new(this); _source = new(this);
    }

    public static readonly RoutedCommand MoveLeftCommand = new("MoveLeft", typeof(DrawingToolBar));
    public static readonly RoutedCommand MoveRightCommand = new("MoveRight", typeof(DrawingToolBar));
    public static readonly RoutedCommand MoveUpCommand = new("MoveUp", typeof(DrawingToolBar));
    public static readonly RoutedCommand MoveDownCommand = new("MoveDown", typeof(DrawingToolBar));
    public static readonly RoutedCommand MoveFirstCommand = new("MoveFirst", typeof(DrawingToolBar));
    public static readonly RoutedCommand MoveLastCommand = new("MoveLast", typeof(DrawingToolBar));
    public static readonly RoutedCommand TogglePopupCommand = new("TogglePopup", typeof(DrawingToolBar));

    static DrawingToolBar()
    {
        ControlKeyMap.RegisterWithBindings<DrawingToolBar>(
            static (owner, input, target, action) => owner.HandleNavigation(input, target, action),
            GestureModifiers.None,
            static () => new[] { new KeyBinding { Gesture = new KeyGesture(Key.Down, GestureModifiers.Alt),
                Command = TogglePopupCommand, AllowRepeat = true } },
            (Key.Left, MoveLeftCommand),
            (Key.Right, MoveRightCommand),
            (Key.Up, MoveUpCommand),
            (Key.Down, MoveDownCommand),
            (Key.Home, MoveFirstCommand),
            (Key.End, MoveLastCommand),
            (Key.F4, TogglePopupCommand));
    }

    private void HandleNavigation(KeyEventArgs args, IDrawingElement source, Key action)
    {
        if (args.Handled || !IsInputEnabled || args.IsComposing || args.IsTextInputReserved || _presenter is null) return;
        if (_overflowPresenter is not null && DrawingInputOwnership.BelongsTo(source, _overflowPresenter))
        {
            Navigate(OverflowItems, Orientation.Vertical, args, source, action);
            return;
        }
        if (!ReferenceEquals(source, this) &&
            !_inlineItems.Any(item => DrawingInputOwnership.BelongsTo(source, item)) &&
            !(_overflowButton is not null && DrawingInputOwnership.BelongsTo(source, _overflowButton))) return;
        if (action == Key.F4)
        { if (args.IsRepeat) { args.Handled = HasOverflowItems && CanOverflow; return; } var open = !IsOverflowOpen; IsOverflowOpen = open; args.Handled = !open || IsOverflowOpen; return; }

        var candidates = _inlineItems.Concat(_overflowButton is { IsVisible: true } button ? new[] { button } : Array.Empty<IDrawingElement>());
        Navigate(candidates, Orientation, args, source, action);
    }
    private void Navigate(IEnumerable<IDrawingElement> items, Orientation orientation, KeyEventArgs args, IDrawingElement source, Key action)
    {
        if (args.IsComposing || args.IsTextInputReserved) return;
        var horizontal = orientation == Orientation.Horizontal;
        var key = DrawingFlowLayout.LogicalKey(this, action);
        var direction = key == (horizontal ? Key.Right : Key.Down) ? 1 : key == (horizontal ? Key.Left : Key.Up) ? -1 : 0;
        if (direction == 0 && key is not (Key.Home or Key.End)) return;
        var candidates = items.Where(item => item.Focusable && item.IsVisible && item.IsInputEnabled && !item.IsDisposed).ToArray();
        if (candidates.Length == 0) return;
        if (!candidates.Any(item => DrawingInputOwnership.BelongsTo(source, item))) return;
        var focused = DrawingTree.GetVisualRoot(candidates[0]) is IDrawingScene scene ? scene.FocusedElement : null;
        bool ContainsFocus(IDrawingElement item)
        { for (var current = focused; current is not null; current = current.VisualParent) if (ReferenceEquals(current, item)) return true; return item.IsFocused; }
        var index = Array.FindIndex(candidates, ContainsFocus);
        var next = key == Key.Home ? 0 : key == Key.End ? candidates.Length - 1 : Math.Max(0, Math.Min(candidates.Length - 1, index + direction));
        if (candidates[next].Focus()) args.Handled = true;
    }
    protected override Size MeasureOverride(Size constraint)
    {
        // Measure and arrange must partition against the same bounded strip.
        // Otherwise MaxWidth causes every hit test to move commands out and back.
        var width = IsExplicitLayoutLength(Width) ? Math.Min(constraint.Width, Width) : constraint.Width;
        var height = IsExplicitLayoutLength(Height) ? Math.Min(constraint.Height, Height) : constraint.Height;
        if (IsExplicitLayoutLength(MaxWidth)) width = Math.Min(width, MaxWidth);
        if (IsExplicitLayoutLength(MaxHeight)) height = Math.Min(height, MaxHeight);
        return base.MeasureOverride(new Size(width, height));
    }
    internal IDisposable? BeginItemsUpdate() => DrawingUpdates.Begin(this);
    public void RefreshItems() => _source.Refresh();
    internal void SetOverflowItems(IReadOnlyList<IDrawingElement> items)
    {
        if (IsDisposed) return;
        if (OverflowItems.Count == items.Count && !items.Where((item, index) => !ReferenceEquals(item, OverflowItems[index])).Any()) return;
        OverflowItems = items;
        SetValue(HasOverflowItemsKey, items.Count != 0);
        OnOverflowItemsChanged();
        if (IsDisposed) return;
        if (items.Count == 0 && IsOverflowOpen) { SetValue(IsOverflowOpenProperty, false); _pendingClose = IsOverflowOpen; }
    }
    /// <summary>Called after <see cref="OverflowItems"/> changes (derived command bars mark their items).</summary>
    protected virtual void OnOverflowItemsChanged() { }
    private void SynchronizePresenter()
    { _presentation?.Invalidate(); }
    private void OverflowClicked(object? sender, ClickEventArgs args) => IsOverflowOpen = !IsOverflowOpen;
    private void PopupClosed(object? sender, EventArgs args)
    {
        if (!IsDisposed) { SetValue(IsOverflowOpenProperty, false); _pendingClose = IsOverflowOpen; }
        _presentation?.SynchronizeOverflow();
    }
    private void SynchronizeOverflow()
    {
        if (_synchronizing || IsDisposed) return;
        _synchronizing = true;
        try
        {
            if (!IsOverflowOpen) { _popup?.Hide(); _presentation?.SynchronizeOverflow(); return; }
            if (!IsInputEnabled || !HasOverflowItems || _popup is null || _overflowButton is null)
            { _pendingClose = true; return; }
            var popup = _popup; var button = _overflowButton;
            _presentation?.SynchronizeOverflow();
            if (IsDisposed || popup.IsDisposed || button.IsDisposed || !ReferenceEquals(_popup, popup)) return;
            var opened = popup.ShowAt(button);
            if (IsDisposed) return;
            if (!opened) { _pendingClose = true; return; }
            OverflowItems.FirstOrDefault(item => item.Focusable && item.IsInputEnabled && item.IsVisible)?.Focus();
        }
        finally { _synchronizing = false; }
    }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        if (!IsDisposed && property == IsOverflowOpenProperty && _pendingClose)
        { _pendingClose = false; SetValue(IsOverflowOpenProperty, false); }
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _presenter = e.NameScope.Find<IDrawingToolBarPresenter>("PART_ItemsPresenter");
        _overflowButton = e.NameScope.Find<DrawingButton>("PART_OverflowButton");
        _popup = e.NameScope.Find<DrawingFlyout>("PART_OverflowPopup");
        _overflowPresenter = e.NameScope.Find<IDrawingBorrowedItemsPresenter>("PART_OverflowPresenter");
        if (_overflowButton is not null) _overflowButton.Click += OverflowClicked;
        if (_popup is not null) _popup.Closed += PopupClosed;
        if (_overflowPresenter is not null)
            _overflowKeys = DrawingTree.AddHandler(_overflowPresenter, DrawingInputRoutedEvents.KeyDown, (_, args) =>
            { if (!args.Handled && IsInputEnabled) args.Handled = TryInvokeInputBinding(args.Key, true, args.OriginalSource); });
        if (_presenter is not null)
        {
            try
            {
                var presentation = new PresentationContext(this, _presenter, _overflowPresenter);
                _presentation = presentation;
                RegisterTemplateCleanup(presentation);
                presentation.Attach();
            }
            catch (Exception error)
            {
                var cleanup = new DrawingNotificationBatch();
                cleanup.Run(() => throw error); cleanup.Run(DetachParts); cleanup.ThrowIfAny();
            }
        }
    }
    private void DetachParts()
    {
        var popup = _popup; var button = _overflowButton; var presentation = _presentation; var keys = _overflowKeys;
        _popup = null; _presenter = null; _overflowButton = null; _overflowPresenter = null; _overflowKeys = null; _presentation = null;
        _inlineItems = Array.Empty<IDrawingElement>();
        presentation?.Revoke();
        var cleanup = new DrawingNotificationBatch();
        if (popup is not null) { popup.Closed -= PopupClosed; cleanup.Run(popup.Hide); }
        if (button is not null) button.Click -= OverflowClicked;
        if (keys is not null) cleanup.Run(keys.Dispose);
        if (presentation is not null) cleanup.Run(presentation.Dispose);
        OverflowItems = Array.Empty<IDrawingElement>();
        if (!IsDisposed)
        {
            cleanup.Run(() => SetValue(HasOverflowItemsKey, false));
            cleanup.Run(OnOverflowItemsChanged);
            if (!IsDisposed) { cleanup.Run(() => SetValue(IsOverflowOpenProperty, false)); _pendingClose = IsOverflowOpen; }
        }
        cleanup.ThrowIfAny();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(DetachParts); cleanup.Run(() => base.OnTemplateRemoving(e)); cleanup.ThrowIfAny();
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { if (e.OldRoot is not null && !IsDisposed) IsOverflowOpen = false; base.OnVisualRootChanged(e); }
    protected override void OnEffectiveInputStateChanged()
    { if (!IsInputEnabled && !IsDisposed) IsOverflowOpen = false; base.OnEffectiveInputStateChanged(); }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(DetachParts); cleanup.Run(Items.Clear); cleanup.Run(_source.Dispose); cleanup.Run(base.OnDispose);
        cleanup.ThrowIfAny();
    }
}
