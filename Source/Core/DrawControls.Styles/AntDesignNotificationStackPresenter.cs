using MicroSugar.Mxui.Data;
using System.ComponentModel;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Stack reflow motion on a separate template layer, independent of entry/exit motion.</summary>
public sealed class AntDesignNotificationStackPresenter : DrawingBorder
{
    // Let damage tracking include the transformed child and its shadow during reflow.
    static AntDesignNotificationStackPresenter() => ClipToBoundsProperty.OverrideMetadata<AntDesignNotificationStackPresenter, bool>(false);
    public static readonly BindableProperty<AntDesignNotificationStackPresenter, bool> MotionEnabledProperty =
        BindableProperty<AntDesignNotificationStackPresenter, bool>.Create(nameof(MotionEnabled), true,
            propertyChanged: static (part, _, value) => { if (!value) part.Stop(); });
    public AntDesignNotificationStackPresenter() { Loaded += (_, _) => Connect(); Unloaded += (_, _) => { Disconnect(); _owner = null; }; }
    public bool MotionEnabled { get => GetValue(MotionEnabledProperty); set => SetValue(MotionEnabledProperty, value); }
    private readonly object _appearance = new();
    private DrawingPopup? _owner;
    private DrawingElement? _content;
    private bool _updating;
    private DrawingValueAnimationHandle? _motion;
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = VisualRoot is not null ? TemplatedParent as DrawingPopup : null;
        if (ReferenceEquals(owner, _owner)) return;
        Disconnect();
        Stop(); _owner = owner;
        if (owner is not null) { owner.PlacementChanged += Placed; owner.PropertyChanged += Changed; }
        UpdateStack();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName is nameof(DrawingNotification.IsStackItemVisible) or nameof(DrawingNotification.IsStackingEnabled) or nameof(DrawingNotification.IsStackCollapsed) or nameof(DrawingNotification.StackIndex) or nameof(DrawingNotification.StackCount) or nameof(DrawingNotification.StackFrontHeight)) UpdateStack(); }
    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        // Declare only our own ink. The bounds walker unions the child's transformed
        // shadow on each frame, even when the stack itself is not rearranged.
        LocalInkBounds = BoxShadow.Count == 0 ? new Rect(size) : null;
        UpdateStack();
    }
    private void UpdateStack()
    {
        if (_updating || _owner is not DrawingNotification notice || notice.IsDisposed) return;
        _updating = true;
        try
        {
            if (notice.IsStackingEnabled) notice.SetValueFromProvider(ZIndexProperty, notice.StackCount - notice.StackIndex, BindableValuePriority.ThemeTrigger, _appearance);
            else notice.ClearValueFromProvider(ZIndexProperty, _appearance);
            SetValueFromProvider(OpacityProperty, notice.IsStackItemVisible ? 1d : 0d, BindableValuePriority.ThemeTrigger, _appearance);
            var peek = notice.IsStackCollapsed && notice.StackIndex > 0;
            if (Child is DrawingElement child && !ReferenceEquals(child, _content)) { if (_content is { IsDisposed: false }) _content.ClearValueFromProvider(IsEnabledProperty, _appearance); _content = child; }
            if (_content is { IsDisposed: false }) _content.SetValueFromProvider(IsEnabledProperty, !peek, BindableValuePriority.ThemeTrigger, _appearance);
            var scale = peek ? Math.Max(.8, 1 - Math.Min(2, notice.StackIndex) * .04) : 1;
            var scaleY = peek && LayoutRect.Height > 0 && notice.StackFrontHeight > 0 ? scale * notice.StackFrontHeight / LayoutRect.Height : scale;
            var bottom = notice.Position is NotificationPlacement.BottomLeft or NotificationPlacement.BottomRight or NotificationPlacement.BottomCenter;
            var transform = new DrawingTransform(scale, 0, 0, scaleY, LayoutRect.Width * (1 - scale) / 2, bottom ? LayoutRect.Height * (1 - scaleY) : 0);
            SetValueFromProvider(RenderTransformProperty, transform, BindableValuePriority.ThemeTrigger, _appearance);
        }
        finally { _updating = false; }
    }
    private void Disconnect()
    {
        Stop();
        if (_owner is { } owner) { owner.PlacementChanged -= Placed; owner.PropertyChanged -= Changed; if (!owner.IsDisposed) owner.ClearValueFromProvider(ZIndexProperty, _appearance); }
        if (_content is { IsDisposed: false }) _content.ClearValueFromProvider(IsEnabledProperty, _appearance);
        _content = null; ClearValueFromProvider(OpacityProperty, _appearance); ClearValueFromProvider(RenderTransformProperty, _appearance);
    }
    private void Placed(object? sender, DrawingPopupPlacementEventArgs args)
    {
        var current = RenderTransform; Stop();
        if (args.PreviousBounds.Width <= 0 || args.PreviousBounds.Height <= 0 || !MotionEnabled || !IsMotionEnabled ||
            VisualRoot is not DrawingScene scene || GetValueSource(RenderTransformProperty) is ValueSource.Local or ValueSource.Binding) return;
        var delta = DrawingTransform.Translation(args.PreviousBounds.X - args.Bounds.X, args.PreviousBounds.Y - args.Bounds.Y);
        _motion = scene.Animations.StartTransform(this, RenderTransformProperty,
            new DrawingTransformTimeline(delta.Concat(current), RenderTransform, TimeSpan.FromMilliseconds(240), easing: DrawingEasing.EaseOut));
    }
    private void Stop() { var motion = _motion; _motion = null; motion?.Dispose(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == BoxShadowProperty) LocalInkBounds = null;
        if ((property == IsReducedMotionPreferredProperty || property == AreAnimationsEnabledProperty) && !IsMotionEnabled) Stop();
    }
    protected override void OnDispose()
    { Disconnect(); _owner = null; base.OnDispose(); }
}
