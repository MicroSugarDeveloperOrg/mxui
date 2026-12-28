using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingNotification : DrawingOverlayPopup, IDrawingNotification, IDrawingPopupStackOrder, IDrawingPopupStackParticipant, IDrawingSemanticTraversalBoundary
{
    public bool NewestFirst => true;
    public static readonly BindableProperty<DrawingNotification, NotificationPlacement> PositionProperty =
        BindableProperty<DrawingNotification, NotificationPlacement>.Create(nameof(Position), NotificationPlacement.TopRight,
            validateValue: static (_, value) => value >= NotificationPlacement.TopLeft && value <= NotificationPlacement.BottomCenter,
            options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingNotification, NotificationKind> KindProperty =
        BindableProperty<DrawingNotification, NotificationKind>.Create(nameof(Kind), NotificationKind.Information,
            validateValue: static (_, value) => value >= NotificationKind.Information && value <= NotificationKind.Error,
            options: BindablePropertyOptions.AffectsRender);
    /// <summary>The standard name of <see cref="Kind"/> (declared here so it initializes after <see cref="KindProperty"/>).</summary>
    public static readonly BindableProperty<DrawingNotification, NotificationKind> NotificationTypeProperty = KindProperty;
    public static readonly BindableProperty<DrawingNotification, TimeSpan> DurationProperty =
        BindableProperty<DrawingNotification, TimeSpan>.Create(nameof(Duration), TimeSpan.FromSeconds(4.5),
            validateValue: static (_, value) => value >= TimeSpan.Zero,
            propertyChanged: static (notice, _, _) => notice.StartTimeout());
    public static readonly BindableProperty<DrawingNotification, double> ViewportMarginProperty =
        BindableProperty<DrawingNotification, double>.Create(nameof(ViewportMargin), 16d,
            validateValue: static (_, value) => DrawingRangeBase.Finite(value) && value >= 0, options: BindablePropertyOptions.AffectsArrange);
    public double ViewportMargin { get => GetValue(ViewportMarginProperty); set => SetValue(ViewportMarginProperty, value); }
    public NotificationPlacement Position { get => GetValue(PositionProperty); set => SetValue(PositionProperty, value); }
    public NotificationKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public TimeSpan Duration { get => GetValue(DurationProperty); set => SetValue(DurationProperty, value); }
    public override string? StackGroup => "notification." + Position;
    public static readonly BindableProperty<DrawingNotification, bool> IsStackingEnabledProperty = BindableProperty<DrawingNotification, bool>.Create(nameof(IsStackingEnabled), false, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingNotification, int> StackThresholdProperty = BindableProperty<DrawingNotification, int>.Create(nameof(StackThreshold), 3, validateValue: static (_, value) => value >= 1, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingNotification, int> CollapsedVisibleCountProperty = BindableProperty<DrawingNotification, int>.Create(nameof(CollapsedVisibleCount), 3, validateValue: static (_, value) => value >= 1, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingNotification, double> CollapsedStackSpacingProperty = BindableProperty<DrawingNotification, double>.Create(nameof(CollapsedStackSpacing), 8d, validateValue: static (_, v) => DrawingRangeBase.Finite(v) && v >= 0, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingNotification, bool> IsStackExpandedProperty = BindableProperty<DrawingNotification, bool>.Create(nameof(IsStackExpanded), false, defaultBindingMode: BindingMode.TwoWay, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingNotification, bool> PauseOnHoverProperty = BindableProperty<DrawingNotification, bool>.Create(nameof(PauseOnHover), true);
    public static readonly BindableProperty<DrawingNotification, bool> ShowProgressProperty = BindableProperty<DrawingNotification, bool>.Create(nameof(ShowProgress), false, options: BindablePropertyOptions.AffectsRender);
    private static readonly BindablePropertyKey<DrawingNotification, double> RemainingProgressKey = BindableProperty<DrawingNotification, double>.CreateReadOnly(nameof(RemainingProgress), 1d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingNotification, double> RemainingProgressProperty = RemainingProgressKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingNotification, bool> IsStackCollapsedKey = BindableProperty<DrawingNotification, bool>.CreateReadOnly(nameof(IsStackCollapsed), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingNotification, bool> IsStackCollapsedProperty = IsStackCollapsedKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingNotification, int> StackIndexKey = BindableProperty<DrawingNotification, int>.CreateReadOnly(nameof(StackIndex), 0, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingNotification, int> StackIndexProperty = StackIndexKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingNotification, int> StackCountKey = BindableProperty<DrawingNotification, int>.CreateReadOnly(nameof(StackCount), 1, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingNotification, int> StackCountProperty = StackCountKey.BindableProperty;
    public bool IsStackingEnabled { get => GetValue(IsStackingEnabledProperty); set => SetValue(IsStackingEnabledProperty, value); }
    public int StackThreshold { get => GetValue(StackThresholdProperty); set => SetValue(StackThresholdProperty, value); }
    public int CollapsedVisibleCount { get => GetValue(CollapsedVisibleCountProperty); set => SetValue(CollapsedVisibleCountProperty, value); }
    public double CollapsedStackSpacing { get => GetValue(CollapsedStackSpacingProperty); set => SetValue(CollapsedStackSpacingProperty, value); }
    public bool IsStackExpanded { get => GetValue(IsStackExpandedProperty); set => SetValue(IsStackExpandedProperty, value); }
    public bool PauseOnHover { get => GetValue(PauseOnHoverProperty); set => SetValue(PauseOnHoverProperty, value); }
    public bool ShowProgress { get => GetValue(ShowProgressProperty); set => SetValue(ShowProgressProperty, value); }
    public double RemainingProgress => GetValue(RemainingProgressProperty);
    public bool IsStackCollapsed => GetValue(IsStackCollapsedProperty);
    public int StackIndex => GetValue(StackIndexProperty);
    public int StackCount => GetValue(StackCountProperty);
    private static readonly BindablePropertyKey<DrawingNotification, double> StackFrontHeightKey = BindableProperty<DrawingNotification, double>.CreateReadOnly(nameof(StackFrontHeight), 0d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingNotification, double> StackFrontHeightProperty = StackFrontHeightKey.BindableProperty;
    public double StackFrontHeight => GetValue(StackFrontHeightProperty);
    private static readonly BindablePropertyKey<DrawingNotification, bool> IsStackItemVisibleKey = BindableProperty<DrawingNotification, bool>.CreateReadOnly(nameof(IsStackItemVisible), true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingNotification, bool> IsStackItemVisibleProperty = IsStackItemVisibleKey.BindableProperty;
    public bool IsStackItemVisible => GetValue(IsStackItemVisibleProperty);
    public bool HasSemanticDescendants => IsStackItemVisible && (!IsStackCollapsed || StackIndex == 0);
    public override bool IsInputEnabled => IsStackItemVisible && base.IsInputEnabled;
    private double _stackOffset;
    private bool _stackContext, _stackHovered;
    private Size _stackDesired;
    void IDrawingPopupStackParticipant.PrepareStack(Size viewport, IReadOnlyList<IDrawingViewportPopupPresentation> items, int index)
    {
        if (index != 0) return;
        var members = items.OfType<DrawingNotification>().ToArray();
        if (members.Length != items.Count) { foreach (var member in members) member._stackContext = false; return; }
        var leader = members[0];
        var hovered = members.Any(n => DrawingFocus.IsFocusWithin(n) || VisualRoot is IDrawingPointerPresence presence && presence.IsMouseOver(n));
        var placed = members.Where(n => n.LayoutRect.Width > 0 && n.LayoutRect.Height > 0).ToArray();
        if (!hovered && VisualRoot is IDrawingPointerPosition { MousePosition: { } point } && placed.Length > 0 && members.Any(n => !n.IsStackCollapsed))
        {
            var left = placed.Min(n => n.LayoutRect.Left); var top = placed.Min(n => n.LayoutRect.Top);
            var right = placed.Max(n => n.LayoutRect.Right); var bottom = placed.Max(n => n.LayoutRect.Bottom);
            hovered = point.X >= left && point.X <= right && point.Y >= top && point.Y <= bottom;
        }
        var collapsed = members.All(n => n.IsStackingEnabled) && members.Length > leader.StackThreshold && !hovered && !members.Any(n => n.IsStackExpanded);
        for (var position = 0; position < members.Length; position++)
        {
            var member = members[position]; member._stackHovered = member.IsStackingEnabled && hovered; member._stackContext = true;
            var margin = Math.Min(member.ViewportMargin, Math.Min(viewport.Width, viewport.Height) / 2);
            var width = Math.Min(member.Width > 0 ? member.Width : 384, Math.Max(0, viewport.Width - margin * 2));
            member._stackDesired = member.MeasureForPlacement(width, double.PositiveInfinity);
            member._stackOffset = position == 0 ? 0 : members[position - 1]._stackOffset + (collapsed ? leader.CollapsedStackSpacing : members[position - 1]._stackDesired.Height + members[position - 1].StackGap);
            member.SetValue(StackCountKey, members.Length); member.SetValue(StackIndexKey, position); member.SetValue(IsStackCollapsedKey, collapsed);
            member.SetValue(StackFrontHeightKey, leader._stackDesired.Height);
            member.SetValue(IsStackItemVisibleKey, !collapsed || position < leader.CollapsedVisibleCount);
        }
    }
    private IDisposable? _timeout;
    private TimeSpan _elapsed;
    public DrawingNotification()
    {
        IsModal = false; IsLightDismissEnabled = false;
        InitializeStandardCard();
        Opened += (_, _) => StartTimeout(); Closed += (_, _) => { StopTimeout(); _stackContext = _stackHovered = false; };
        Closing += (_, _) => StopTimeout();
    }
    private void StartTimeout()
    {
        StopTimeout(); _elapsed = TimeSpan.Zero; SetValue(RemainingProgressKey, 1d);
        if (!IsOpen || Duration == TimeSpan.Zero || VisualRoot is not IDrawingFrameClock clock) return;
        _timeout = clock.SubscribeFrames(this, delta =>
        {
            if (DrawingFocus.IsFocusWithin(this) || PauseOnHover && (_stackHovered || VisualRoot is IDrawingPointerPresence pointer && pointer.IsMouseOver(this))) return true;
            _elapsed += delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
            SetValue(RemainingProgressKey, Math.Max(0, 1 - _elapsed.TotalMilliseconds / Duration.TotalMilliseconds));
            if (_elapsed < Duration) return true;
            Close(false); return false;
        }, () => _timeout = null);
    }
    private void StopTimeout() { var timeout = _timeout; _timeout = null; timeout?.Dispose(); }
    public override bool DismissFromKey(KeyEventArgs args) => false;
    public override Rect PlaceInViewport(Size viewport, double stackOffset)
    {
        if (_stackContext) stackOffset = _stackOffset;
        var margin = Math.Min(ViewportMargin, Math.Min(viewport.Width, viewport.Height) / 2);
        var width = Math.Min(Width > 0 ? Width : 384, Math.Max(0, viewport.Width - margin * 2));
        var budget = Math.Max(0, viewport.Height - margin * 2 - stackOffset);
        var desired = MeasureForPlacement(width, double.PositiveInfinity);
        var height = Math.Min(desired.Height, budget);
        var left = Position is NotificationPlacement.TopLeft or NotificationPlacement.BottomLeft;
        var center = Position is NotificationPlacement.TopCenter or NotificationPlacement.BottomCenter;
        var top = Position is NotificationPlacement.TopLeft or NotificationPlacement.TopRight or NotificationPlacement.TopCenter;
        return new Rect(center ? Math.Max(0, (viewport.Width - width) / 2) : left ? Math.Min(margin, Math.Max(0, viewport.Width - width)) : Math.Max(0, viewport.Width - width - margin),
            top ? Math.Min(margin + stackOffset, Math.Max(0, viewport.Height - height)) : Math.Max(0, viewport.Height - height - margin - stackOffset), width, height);
    }
    protected override void OnDispose() { StopTimeout(); base.OnDispose(); }
}
