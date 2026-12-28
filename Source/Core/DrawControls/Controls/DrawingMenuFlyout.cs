using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.DrawControls;
[Flags]
public enum DrawingDropdownTrigger { None = 0, Hover = 1, Click = 2, ContextMenu = 4 }
public enum DrawingDropdownPlacement { Top, TopLeft, TopRight, Bottom, BottomLeft, BottomRight, Left, LeftTop, LeftBottom, Right, RightTop, RightBottom }
/// <summary>Action dropdown with the same retained menu nodes, commands and templates as ContextMenu.</summary>
public class DrawingMenuFlyout : DrawingContextMenu, IDrawingFlyout, IDrawingAnchoredPopupPlacement, IDrawingNativePopupPlacement, IDrawingFlyoutShowMode
{
    public override Type StyleKey => typeof(DrawingContextMenu);
    public static readonly BindableProperty<DrawingMenuFlyout, FlyoutShowMode> ShowModeProperty = BindableProperty<DrawingMenuFlyout, FlyoutShowMode>.Create(nameof(ShowMode), FlyoutShowMode.Standard,
        validateValue: static (_, value) => value is >= FlyoutShowMode.Standard and <= FlyoutShowMode.TransientWithDismissOnPointerMoveAway);
    /// <summary>Standard FlyoutShowMode: Transient modes leave focus in place; the pointer-away mode also closes when the pointer leaves.</summary>
    public FlyoutShowMode ShowMode { get => GetValue(ShowModeProperty); set => SetValue(ShowModeProperty, value); }
    public override bool TakesFocusOnOpen => ShowMode == FlyoutShowMode.Standard && base.TakesFocusOnOpen;
    public static readonly BindableProperty<DrawingMenuFlyout, DrawingDropdownPlacement?> MenuPlacementProperty = BindableProperty<DrawingMenuFlyout, DrawingDropdownPlacement?>.Create(nameof(MenuPlacement), null,
        validateValue: static (_, v) => v is null || v >= DrawingDropdownPlacement.Top && v <= DrawingDropdownPlacement.RightBottom, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingMenuFlyout, double> PlacementGapProperty = BindableProperty<DrawingMenuFlyout, double>.Create(nameof(PlacementGap), 4d,
        validateValue: static (_, v) => DrawingRangeBase.Finite(v) && v >= 0, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingMenuFlyout, bool> PointAtCenterProperty = BindableProperty<DrawingMenuFlyout, bool>.Create(nameof(PointAtCenter), false, options: BindablePropertyOptions.AffectsArrange);
    private static readonly BindablePropertyKey<DrawingMenuFlyout, DrawingDropdownPlacement> ActualPlacementKey = BindableProperty<DrawingMenuFlyout, DrawingDropdownPlacement>.CreateReadOnly(nameof(ActualPlacement), DrawingDropdownPlacement.BottomLeft);
    public static readonly BindableProperty<DrawingMenuFlyout, DrawingDropdownPlacement> ActualPlacementProperty = ActualPlacementKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingMenuFlyout, Point> AnchorPointKey = BindableProperty<DrawingMenuFlyout, Point>.CreateReadOnly(nameof(AnchorPoint), Point.Zero);
    public static readonly BindableProperty<DrawingMenuFlyout, Point> AnchorPointProperty = AnchorPointKey.BindableProperty;
    public DrawingDropdownPlacement? MenuPlacement { get => GetValue(MenuPlacementProperty); set => SetValue(MenuPlacementProperty, value); }
    public double PlacementGap { get => GetValue(PlacementGapProperty); set => SetValue(PlacementGapProperty, value); }
    public bool PointAtCenter { get => GetValue(PointAtCenterProperty); set => SetValue(PointAtCenterProperty, value); }
    public DrawingDropdownPlacement ActualPlacement => GetValue(ActualPlacementProperty);
    public Point AnchorPoint => GetValue(AnchorPointProperty);
    protected override void OnNativePlacementResolved(PopupPlacementResult result)
    {
        base.OnNativePlacementResolved(result);
        var side = result.Placement switch { PopupPlacement.Top => 0, PopupPlacement.Bottom => 1, PopupPlacement.Left => 2, PopupPlacement.Right => 3, _ => -1 };
        if (side < 0) return;
        var requested=MenuPlacement ?? (Placement switch { PopupPlacement.Top=>DrawingDropdownPlacement.TopLeft,
            PopupPlacement.Left=>DrawingDropdownPlacement.LeftTop,PopupPlacement.Right=>DrawingDropdownPlacement.RightTop,_=>DrawingDropdownPlacement.BottomLeft });
        var alignment = (int)requested % 3;
        if ((int)requested/3<2 && alignment!=0 && DrawingFlowLayout.IsRightToLeft(PlacementTarget)) alignment=3-alignment;
        var b=result.ContentBounds; var a=result.AnchorBounds;
        var ax=alignment==1 && !PointAtCenter ? a.Left+Math.Min(20,a.Width/2) : alignment==2 && !PointAtCenter ? a.Right-Math.Min(20,a.Width/2) : a.Left+a.Width/2;
        var ay=alignment==1 && !PointAtCenter ? a.Top+Math.Min(20,a.Height/2) : alignment==2 && !PointAtCenter ? a.Bottom-Math.Min(20,a.Height/2) : a.Top+a.Height/2;
        var w=LayoutRect.Width; var h=LayoutRect.Height;
        double Clamp(double v,double extent) => Math.Max(Math.Min(14,extent/2),Math.Min(v,extent-Math.Min(14,extent/2)));
        var arrow=side<2 ? new Point(Clamp((ax-b.Left)*w/b.Width,w),side==0 ? h : 0)
            : new Point(side==2 ? w : 0,Clamp((ay-b.Top)*h/b.Height,h));
        SetValue(ActualPlacementKey,(DrawingDropdownPlacement)(side*3+alignment));
        SetValue(AnchorPointKey,arrow);
    }
    private bool _hoverOpening;
    public static readonly RoutedCommand OpenFirstCommand = new("OpenFirst", typeof(DrawingMenuFlyout));
    public static readonly RoutedCommand OpenLastCommand = new("OpenLast", typeof(DrawingMenuFlyout));
    private TriggerAttachment? _keyTrigger;
    static DrawingMenuFlyout()
    {
        ControlKeyMap.Register<DrawingMenuFlyout>(
            static (menu, key, _, action) => menu._keyTrigger?.OpenFromKey(key, action == Key.Up),
            GestureModifiers.Alt, (Key.Down, OpenFirstCommand), (Key.Up, OpenLastCommand));
    }
    private readonly List<TriggerAttachment> _triggers = new();
    protected override bool FocusOnOpen => !_hoverOpening;
    protected override PopupPlacement DefaultOpenPlacement => Placement;
    public bool ShowAt(IDrawingElement target) => Open(target);
    public void Hide() => Close();
    public DrawingNativePopupPlacement GetNativePlacement(Size targetSize, Size popupSize, bool rtl)
    {
        if (PlacementAnchor is not null) return new(PopupPlacement.Relative,rtl ? -HorizontalOffset : HorizontalOffset,VerticalOffset);
        var anchor = new Rect(0,0,targetSize.Width,targetSize.Height);
        var p = MenuPlacement is { } menu ? (ToolTipPlacement)menu : Placement switch
        { PopupPlacement.Top => ToolTipPlacement.TopLeft, PopupPlacement.Left => ToolTipPlacement.LeftTop, PopupPlacement.Right => ToolTipPlacement.RightTop, _ => ToolTipPlacement.BottomLeft };
        var rect = DrawingPopupAnchorLayout.Place(anchor,Size.Zero,popupSize,rtl,p,PlacementGap,PointAtCenter,HorizontalOffset,VerticalOffset,out var actual,out _,constrainToViewport:false);
        var side = (int)actual / 3;
        var direction = side switch { 0 => PopupPlacement.Top, 1 => PopupPlacement.Bottom, 2 => PopupPlacement.Left, _ => PopupPlacement.Right };
        var origin = PopupAnchorPlacement.Place(anchor,popupSize,direction);
        return new(direction,rect.X-origin.X,rect.Y-origin.Y);
    }
    Rect IDrawingAnchoredPopupPlacement.PlaceAtAnchor(Rect anchor, Size viewport, Size desired, bool rtl)
    {
        if (PlacementAnchor is { } point) return new Rect(Math.Max(0, Math.Min(anchor.Left + point.X, viewport.Width - desired.Width)), Math.Max(0, Math.Min(anchor.Top + point.Y, viewport.Height - desired.Height)), desired.Width, desired.Height);
        var p = MenuPlacement is { } menu ? (ToolTipPlacement)menu : Placement switch { PopupPlacement.Top => ToolTipPlacement.TopLeft, PopupPlacement.Left => ToolTipPlacement.LeftTop, PopupPlacement.Right => ToolTipPlacement.RightTop, _ => ToolTipPlacement.BottomLeft };
        var result = DrawingPopupAnchorLayout.Place(anchor, viewport, desired, rtl, p, PlacementGap, PointAtCenter, HorizontalOffset, VerticalOffset, out var actual, out var arrow);
        SetValue(ActualPlacementKey, (DrawingDropdownPlacement)actual); SetValue(AnchorPointKey, arrow); return result;
    }
    /// <summary>Attach automatic triggers to a target. Dispose the lease to revoke them; neither target nor menu is owned by the lease.</summary>
    public IDisposable AttachTrigger(DrawingElement target, DrawingDropdownTrigger triggers = DrawingDropdownTrigger.Hover)
    {
        if (IsDisposed || target.IsDisposed) throw new ObjectDisposedException(nameof(DrawingMenuFlyout));
        if (((int)triggers & ~7) != 0) throw new ArgumentOutOfRangeException(nameof(triggers));
        var lease = new TriggerAttachment(this, target, triggers); _triggers.Add(lease); return lease;
    }
    private sealed class TriggerAttachment : IDisposable
    {
        private DrawingMenuFlyout? _menu; private DrawingElement? _target; private readonly DrawingDropdownTrigger _triggers;
        private readonly List<IDisposable> _input = new(); private IDisposable? _leave; private bool _touchActivation; private bool _attachedScope;
        internal TriggerAttachment(DrawingMenuFlyout menu, DrawingElement target, DrawingDropdownTrigger triggers)
        {
            _menu = menu; _target = target; _triggers = triggers;
            if (menu.LogicalParent is null) { target.LogicalOnlyChildren.Add(menu); _attachedScope = true; }
            target.Disposed += Retire; target.Unloaded += Unload;
            _input.Add(DrawingTree.AddHandler(target, DrawingInputRoutedEvents.PointerEntered, (_, e) => { if (e.Pointer.Device == PointerDeviceType.Mouse && Has(DrawingDropdownTrigger.Hover)) { CancelLeave(); menu._hoverOpening = true; try { menu.ShowAt(target); } finally { menu._hoverOpening = false; } } }));
            _input.Add(DrawingTree.AddHandler(target, DrawingInputRoutedEvents.PointerExited, (_, e) => { if (e.Pointer.Device == PointerDeviceType.Mouse && Has(DrawingDropdownTrigger.Hover)) ScheduleLeave(); }));
            _input.Add(DrawingTree.AddHandler(menu, DrawingInputRoutedEvents.PointerEntered, (_, _) => CancelLeave()));
            _input.Add(DrawingTree.AddHandler(menu, DrawingInputRoutedEvents.PointerExited, (_, _) => { if (Has(DrawingDropdownTrigger.Hover)) ScheduleLeave(); }));
            _input.Add(DrawingTree.AddHandler(target, DrawingInputRoutedEvents.PointerPressed, (_, e) => _touchActivation = e.Pointer.Device != PointerDeviceType.Mouse));
            if (target is DrawingButton button) button.Click += Click;
            _input.Add(DrawingTree.AddHandler(target, DrawingInputRoutedEvents.KeyDown, (_, e) =>
            {
                if (e.Handled || e.Key.IsComposing || triggers == DrawingDropdownTrigger.None || !target.IsInputEnabled || !target.IsFocused ||
                    !DrawingInputOwnership.BelongsTo(e.OriginalSource, target)) return;
                var previous = menu._keyTrigger;
                menu._keyTrigger = this;
                try
                {
                    e.Handled = ControlKeyMap.Forward(menu, e.Key, OpenFirstCommand) ||
                        ControlKeyMap.Forward(menu, e.Key, OpenLastCommand);
                }
                finally { menu._keyTrigger = previous; }
            }));
            if (Has(DrawingDropdownTrigger.ContextMenu))
            {
                _input.Add(DrawingTree.AddHandler(target, DrawingScene.ContextRequestedEvent, (_, e) =>
                {
                    if (e.Handled || !target.IsInputEnabled || !DrawingInputOwnership.BelongsTo(e.OriginalSource, target)) return;
                    var position = e.Position is { } point && DrawingTree.GetVisualRoot(target) is { } root
                        ? DrawingVisualGeometry.ToLocal(root, target, point) : null;
                    CancelLeave();
                    e.Handled = menu.Open(target, position);
                }));
            }
            _input.Add(DrawingTree.AddHandler(target, DrawingInputRoutedEvents.PointerReleased, (_, e) =>
            {
                if (e.Handled || !e.Pointer.IsPrimaryPress || e.Pointer.IsOutsidePointerTarget ||
                    !DrawingInputOwnership.BelongsTo(e.OriginalSource, target)) return;
                if (target is not DrawingButton && (Has(DrawingDropdownTrigger.Click) || e.Pointer.Device != PointerDeviceType.Mouse && Has(DrawingDropdownTrigger.Hover))) { Toggle(); e.Handled = true; }
            }));
        }
        internal void OpenFromKey(KeyEventArgs key, bool last)
        {
            if (_menu is not { } menu || _target is not { } target) return;
            if (!key.IsRepeat)
            {
                CancelLeave();
                if (menu.IsOpen && ReferenceEquals(menu.PlacementTarget, target) || menu.ShowAt(target))
                    DrawingMenuNavigation.FocusEdge(menu.Items, last);
            }
            key.Handled = true;
        }
        private bool Has(DrawingDropdownTrigger flag) => (_triggers & flag) != 0;
        private void Click(object? sender, ClickEventArgs e) { if (Has(DrawingDropdownTrigger.Click) || Has(DrawingDropdownTrigger.Hover) && (e.IsKeyboardOriginated || _touchActivation)) Toggle(); }
        private void Toggle() { if (_menu is { } menu && _target is { IsInputEnabled: true } target) { CancelLeave(); if (menu.IsOpen) menu.Close(); else menu.ShowAt(target); } }
        private void ScheduleLeave()
        {
            CancelLeave(); if (_target is not { } target || _menu is not { } menu || DrawingTree.GetVisualRoot(target) is not IDrawingFrameClock clock) return;
            double elapsed = 0;
            _leave = clock.SubscribeFrames(target, delta =>
            {
                elapsed += Math.Max(0, delta.TotalSeconds); if (elapsed < .1) return true;
                if (DrawingTree.GetVisualRoot(target) is IDrawingPointerPresence mouse && (mouse.IsMouseOver(target) || mouse.IsMouseOver(menu) || menu.Items.OfType<DrawingMenuItem>().Any(item => item.ContainsMouse(mouse)))) return false;
                menu.Close(false); _leave = null; return false;
            });
        }
        private void CancelLeave() { var leave = _leave; _leave = null; leave?.Dispose(); }
        private void Unload(object? sender, EventArgs e) { CancelLeave(); _menu?.CloseImmediately(); }
        private void Retire(object? sender, EventArgs e) => Dispose();
        public void Dispose()
        {
            var menu = _menu; var target = _target; _menu = null; _target = null; CancelLeave();
            if (target is not null) { target.Disposed -= Retire; target.Unloaded -= Unload; if (target is DrawingButton button) button.Click -= Click; }
            if (_attachedScope && menu is not null && target is not null && ReferenceEquals(menu.LogicalParent, target)) target.LogicalOnlyChildren.Remove(menu);
            foreach (var input in _input) input.Dispose(); _input.Clear(); menu?._triggers.Remove(this);
            if (menu is { IsDisposed: false } && ReferenceEquals(menu.PlacementTarget, target)) menu.CloseImmediately();
        }
    }
    protected override void OnDispose() { foreach (var trigger in _triggers.ToArray()) trigger.Dispose(); base.OnDispose(); }
}
