using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Template-owned outline wave and focus halo. No private timer, raster blur or input interception.</summary>
public sealed class AntDesignInteractionBorder : DrawingBorder, IDrawingInputPolicyTracking
{
    protected override Type? LayoutInkBoundsOwner => typeof(AntDesignInteractionBorder);
    public Type InputPolicyStateOwner => typeof(AntDesignInteractionBorder);
    public static readonly BindableProperty<AntDesignInteractionBorder, bool> IsUnderlinedProperty =
        BindableProperty<AntDesignInteractionBorder, bool>.Create(nameof(IsUnderlined), false, options: BindablePropertyOptions.AffectsRender);
    public bool IsUnderlined { get => GetValue(IsUnderlinedProperty); set => SetValue(IsUnderlinedProperty, value); }
    public static readonly BindableProperty<AntDesignInteractionBorder, bool> IsDashedProperty =
        BindableProperty<AntDesignInteractionBorder, bool>.Create(nameof(IsDashed), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignInteractionBorder, bool> FocusOutlineEnabledProperty =
        BindableProperty<AntDesignInteractionBorder, bool>.Create(nameof(FocusOutlineEnabled), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignInteractionBorder, Brush?> FocusOutlineBrushProperty =
        BindableProperty<AntDesignInteractionBorder, Brush?>.Create(nameof(FocusOutlineBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignInteractionBorder, Brush?> ShadowBrushProperty =
        BindableProperty<AntDesignInteractionBorder, Brush?>.Create(nameof(ShadowBrush), null, options: BindablePropertyOptions.AffectsRender);
    public bool IsDashed { get => GetValue(IsDashedProperty); set => SetValue(IsDashedProperty, value); }
    public bool FocusOutlineEnabled { get => GetValue(FocusOutlineEnabledProperty); set => SetValue(FocusOutlineEnabledProperty, value); }
    public Brush? FocusOutlineBrush { get => GetValue(FocusOutlineBrushProperty); set => SetValue(FocusOutlineBrushProperty, value); }
    public Brush? ShadowBrush { get => GetValue(ShadowBrushProperty); set => SetValue(ShadowBrushProperty, value); }
    protected override bool DrawOwnBackground => !IsDashed && !IsUnderlined;
    public static readonly BindableProperty<AntDesignInteractionBorder, bool> WaveEnabledProperty =
        BindableProperty<AntDesignInteractionBorder, bool>.Create(nameof(WaveEnabled), true,
            propertyChanged: static (part, _, value) => { if (!value) part.StopWave(); });
    public static readonly BindableProperty<AntDesignInteractionBorder, Brush?> WaveBrushProperty =
        BindableProperty<AntDesignInteractionBorder, Brush?>.Create(nameof(WaveBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignInteractionBorder, Brush?> HaloBrushProperty =
        BindableProperty<AntDesignInteractionBorder, Brush?>.Create(nameof(HaloBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignInteractionBorder, bool> HaloEnabledProperty =
        BindableProperty<AntDesignInteractionBorder, bool>.Create(nameof(HaloEnabled), false, options: BindablePropertyOptions.AffectsRender);
    public bool WaveEnabled { get => GetValue(WaveEnabledProperty); set => SetValue(WaveEnabledProperty, value); }
    public Brush? WaveBrush { get => GetValue(WaveBrushProperty); set => SetValue(WaveBrushProperty, value); }
    public Brush? HaloBrush { get => GetValue(HaloBrushProperty); set => SetValue(HaloBrushProperty, value); }
    public bool HaloEnabled { get => GetValue(HaloEnabledProperty); set => SetValue(HaloEnabledProperty, value); }

    private DrawingControl? _owner;
    private IDisposable? _wave;
    private double _elapsed;
    private bool _unloaded;
    private DrawingPath? _dashOutline;
    private Rect _dashBounds;
    private CornerRadius _dashCorners;
    private double _dashWidth;
    public bool IsWaveActive => _wave is not null;

    public AntDesignInteractionBorder()
    {
        ClipToBounds = false;
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        // Keep both previous and current wave ink inside damage/effect accounting.
        LocalInkBounds = new Rect(-6, -6, LayoutRect.Width + 12, LayoutRect.Height + 12);
    }
    private void Connect()
    {
        if (IsDisposed) return;
        var owner = !_unloaded && VisualRoot is not null ? DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingControl : null;
        if (ReferenceEquals(owner, _owner)) return;
        Disconnect(); _owner = owner;
        if (owner is null) return;
        owner.PropertyChanged += OwnerChanged;
        if (owner is DrawingButton button) button.Click += Clicked;
    }
    private void OwnerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_owner is not { IsInputEnabled: true, IsVisible: true } || _owner is DrawingButton { IsLoading: true } || !IsMotionEnabled) StopWave();
        if (e.PropertyName is nameof(IsFocused) or nameof(IsEnabled) or nameof(IsVisible)) InvalidateVisual();
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if ((property == IsReducedMotionPreferredProperty || property == AreAnimationsEnabledProperty) && !IsMotionEnabled) StopWave();
    }
    private void Clicked(object? sender, ClickEventArgs e)
    {
        StopWave();
        if (!WaveEnabled || !IsMotionEnabled || _owner is not DrawingButton { CanActivate: true, IsVisible: true } ||
            VisualRoot is not IDrawingFrameClock clock || IsDisposed) return;
        _elapsed = 0;
        _wave = clock.SubscribeFrames(this, AdvanceWave, StopWave, DrawingFrameOptions.CancelWhenHidden);
        InvalidateVisual();
    }
    private bool AdvanceWave(TimeSpan delta)
    {
        if (!IsMotionEnabled || !WaveEnabled || _owner is not { IsInputEnabled: true }) { StopWave(); return false; }
        _elapsed += Math.Max(0, delta.TotalSeconds);
        InvalidateVisual();
        if (_elapsed < 2) return true;
        _wave = null; return false;
    }
    private void StopWave()
    {
        var wave = _wave; _wave = null; wave?.Dispose();
        if (!IsDisposed) InvalidateVisual();
    }
    protected override void OnDraw(IDrawingContext context)
    {
        if (LayoutRect.Width > 0 && LayoutRect.Height > 0 && _owner is { IsInputEnabled: true } &&
            ShadowBrush is SolidColorBrush shadow && shadow.Color.A > 0)
        {
            const double shadowOffset = 2;
            using var state = context.Save();
            // The cast shadow is visible only below the button's own bounds.
            context.ClipRectangle(new Rect(0, LayoutRect.Height, LayoutRect.Width, shadowOffset));
            var outline = DrawingRoundedRectangle.GetPath(
                new Rect(0, shadowOffset, LayoutRect.Width, LayoutRect.Height), CornerRadius);
            context.FillPath(outline, shadow.Color);
        }
        base.OnDraw(context);
        if (IsUnderlined && LayoutRect.Width > 0 && LayoutRect.Height > 0)
        {
            var bounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
            Fill(context, DrawingRoundedRectangle.GetPath(bounds, CornerRadius), bounds, Background);
            var bottom = BorderThickness.Bottom;
            if (BorderBrush is SolidColorBrush line && bottom > 0)
                context.DrawLine(new Point(0, LayoutRect.Height - bottom / 2), new Point(LayoutRect.Width, LayoutRect.Height - bottom / 2), line.Color, bottom);
        }
        if (IsDashed) DrawDashed(context);
        if (_owner is not { IsInputEnabled: true, IsVisible: true }) return;
        if (FocusOutlineEnabled && FocusOutlineBrush is SolidColorBrush focus)
            context.StrokePath(DrawingRoundedRectangle.GetPath(new Rect(-3, -3, LayoutRect.Width + 6, LayoutRect.Height + 6),
                CornerRadius.Deflate(-3)), focus.Color, 2);
        if (HaloEnabled && DrawingFocus.IsFocusWithin(_owner)) PaintRing(context, HaloBrush, 2, .1);
        if (_wave is null || !IsMotionEnabled) return;
        var spread = 6 * EaseOutCircle(Math.Min(1, _elapsed / .4));
        var alpha = .2 * (1 - EaseOutCircle(Math.Min(1, _elapsed / 2)));
        PaintRing(context, WaveBrush, spread, alpha);
    }
    private static void Fill(IDrawingContext context, DrawingPath path, Rect bounds, Brush? brush)
    {
        if (brush is SolidColorBrush solid) context.FillPath(path, solid.Color);
        else if (brush is DrawingImageBrush image && context is IImageBrushDrawingContext imageContext) imageContext.FillPath(path, bounds, image);
        else if (brush is not null && context is IBrushDrawingContext brushContext) brushContext.FillPath(path, bounds, brush);
    }
    private void DrawDashed(IDrawingContext context)
    {
        var bounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        Fill(context, DrawingRoundedRectangle.GetPath(bounds, CornerRadius), bounds, Background);
        var width = Math.Min(BorderThickness.Max, Math.Min(bounds.Width, bounds.Height));
        if (width <= 0 || BorderBrush is null) return;
        var half = width / 2;
        var path = DrawingRoundedRectangle.GetPath(new Rect(half, half, bounds.Width - width, bounds.Height - width),
            CornerRadius.Deflate(half));
        var stroke = new DrawingStrokeStyle(width, dashPattern: new[] { width * 3, width * 3 });
        if (BorderBrush is SolidColorBrush solid && context is IStyledStrokeDrawingContext styled) styled.StrokePath(path, solid.Color, stroke);
        else
        {
            if (_dashOutline is null || _dashBounds != bounds || _dashCorners != CornerRadius || _dashWidth != width)
            { _dashOutline = path.StrokeToFillPath(stroke); _dashBounds = bounds; _dashCorners = CornerRadius; _dashWidth = width; }
            Fill(context, _dashOutline, bounds, BorderBrush);
        }
    }
    private static double EaseOutCircle(double value) => Math.Sqrt(1 - (value - 1) * (value - 1));
    private void PaintRing(IDrawingContext context, Brush? brush, double width, double alpha)
    {
        if (brush is not SolidColorBrush solid || width <= 0 || alpha <= 0) return;
        var color = solid.Color;
        color = Color.FromArgb((byte)Math.Round(color.A * alpha), color.R, color.G, color.B);
        var half = width / 2;
        var corners = CornerRadius.Deflate(-half);
        context.StrokePath(DrawingRoundedRectangle.GetPath(
            new Rect(-half, -half, LayoutRect.Width + width, LayoutRect.Height + width), corners), color, width);
    }
    private void Disconnect()
    {
        StopWave();
        if (_owner is { } owner)
        { owner.PropertyChanged -= OwnerChanged; if (owner is DrawingButton button) button.Click -= Clicked; }
        _owner = null;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
