using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Vector indicator and chevron; hit areas remain ordinary command buttons.</summary>
public sealed class AntDesignCarouselInk : DrawingControl
{
    public static readonly BindableProperty<AntDesignCarouselInk, bool> IsArrowProperty = BindableProperty<AntDesignCarouselInk, bool>.Create(nameof(IsArrow), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignCarouselInk, bool> IsCurrentProperty = BindableProperty<AntDesignCarouselInk, bool>.Create(nameof(IsCurrent), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignCarouselInk, bool> IsVerticalProperty = BindableProperty<AntDesignCarouselInk, bool>.Create(nameof(IsVertical), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignCarouselInk, int> DirectionProperty = BindableProperty<AntDesignCarouselInk, int>.Create(nameof(Direction), 1, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignCarouselInk, double> ProgressProperty = BindableProperty<AntDesignCarouselInk, double>.Create(nameof(Progress), 0d, options: BindablePropertyOptions.AffectsRender);
    public bool IsArrow { get => GetValue(IsArrowProperty); set => SetValue(IsArrowProperty, value); }
    public bool IsCurrent { get => GetValue(IsCurrentProperty); set => SetValue(IsCurrentProperty, value); }
    public bool IsVertical { get => GetValue(IsVerticalProperty); set => SetValue(IsVerticalProperty, value); }
    public int Direction { get => GetValue(DirectionProperty); set => SetValue(DirectionProperty, value); }
    public double Progress { get => GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context); var w = LayoutRect.Width; var h = LayoutRect.Height;
        if (IsArrow)
        {
            var direction = Direction * (!IsVertical && DrawingFlowLayout.IsRightToLeft(this) ? -1 : 1);
            var start = IsVertical ? new Point(w / 2 - 6, h / 2 - direction * 3) : new Point(w / 2 - direction * 3, h / 2 - 6);
            var middle = IsVertical ? new Point(w / 2, h / 2 + direction * 3) : new Point(w / 2 + direction * 3, h / 2);
            var end = IsVertical ? new Point(w / 2 + 6, h / 2 - direction * 3) : new Point(w / 2 - direction * 3, h / 2 + 6);
            context.DrawLine(start, middle, Color.FromRgb(255, 255, 255), 2); context.DrawLine(middle, end, Color.FromRgb(255, 255, 255), 2); return;
        }
        var extent = IsCurrent ? 24d : 16d;
        var rect = IsVertical ? new Rect((w - 3) / 2, (h - extent) / 2, 3, extent) : new Rect((w - extent) / 2, (h - 3) / 2, extent, 3);
        var dot = DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingCarouselDot;
        var owner = dot?.VisualParent is { } parent ? DrawingTree.ResolveSource(parent, DrawingSourceReference.TemplatedParent) as DrawingElement : null;
        var showProgress = owner is not null && CarouselAssist.GetShowProgress(owner);
        context.FillPath(DrawingRoundedRectangle.GetPath(rect, new CornerRadius(2)), Color.FromArgb((byte)(IsCurrent && !showProgress ? 255 : 77), 255, 255, 255));
        if (IsCurrent && showProgress && Progress > 0)
        {
            var progress = IsVertical ? new Rect(rect.X, rect.Y, rect.Width, rect.Height * Progress) : new Rect(rect.X, rect.Y, rect.Width * Progress, rect.Height);
            context.FillPath(DrawingRoundedRectangle.GetPath(progress, new CornerRadius(2)), Color.FromRgb(255, 255, 255));
        }
    }
}
