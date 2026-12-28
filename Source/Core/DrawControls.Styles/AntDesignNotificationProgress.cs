using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Paints the Core lifetime fraction. It owns no timer and is independent of decorative motion.</summary>
public sealed class AntDesignNotificationProgress : DrawingControl
{
    public static readonly BindableProperty<AntDesignNotificationProgress, double> RemainingProperty = BindableProperty<AntDesignNotificationProgress, double>.Create(nameof(Remaining), 1d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignNotificationProgress, TimeSpan> DurationProperty = BindableProperty<AntDesignNotificationProgress, TimeSpan>.Create(nameof(Duration), TimeSpan.Zero, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignNotificationProgress, Brush?> ForegroundProperty = BindableProperty<AntDesignNotificationProgress, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public double Remaining { get => GetValue(RemainingProperty); set => SetValue(RemainingProperty, value); }
    public TimeSpan Duration { get => GetValue(DurationProperty); set => SetValue(DurationProperty, value); }
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    protected override bool DrawOwnBackground => false;
    protected override void OnDraw(IDrawingContext context)
    {
        if (DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) is DrawingNotification { IsStackCollapsed: true, StackIndex: > 0 }) return;
        if (Duration <= TimeSpan.Zero || Foreground is not { } brush) return;
        var width = Math.Max(0, LayoutRect.Width - 16); var length = width * Math.Max(0, Math.Min(1, Remaining)); if (length <= 0) return;
        var rect = new Rect(DrawingFlowLayout.IsRightToLeft(this) ? LayoutRect.Width - 8 - length : 8, 0, length, LayoutRect.Height);
        AntDesignBrushPainter.FillRoundedRectangle(context, rect, new CornerRadius(1.5), brush);
    }
}
