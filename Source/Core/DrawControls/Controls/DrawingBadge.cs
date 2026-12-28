using System.Globalization;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless count/status annotation. Content retains normal content-control ownership.</summary>
public class DrawingBadge : DrawingContentControl, IDrawingBadge
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingBadge);
    public override Type? ChildClipStateOwner => typeof(DrawingBadge);
    public static readonly BindableProperty<DrawingBadge, int?> CountProperty =
        BindableProperty<DrawingBadge, int?>.Create(nameof(Count), null,
            validateValue: static (_, value) => value is null || value >= 0,
            propertyChanged: static (badge, _, _) => badge.RefreshIndicator());
    public static readonly BindableProperty<DrawingBadge, int> OverflowCountProperty =
        BindableProperty<DrawingBadge, int>.Create(nameof(OverflowCount), 99,
            validateValue: static (_, value) => value >= 0,
            propertyChanged: static (badge, _, _) => badge.RefreshIndicator());
    public static readonly BindableProperty<DrawingBadge, bool> ShowZeroProperty =
        BindableProperty<DrawingBadge, bool>.Create(nameof(ShowZero), false,
            propertyChanged: static (badge, _, _) => badge.RefreshIndicator());
    public static readonly BindableProperty<DrawingBadge, bool> DotProperty =
        BindableProperty<DrawingBadge, bool>.Create(nameof(Dot), false,
            propertyChanged: static (badge, _, _) => badge.RefreshIndicator());
    public static readonly BindableProperty<DrawingBadge, BadgeStatus> StatusProperty =
        BindableProperty<DrawingBadge, BadgeStatus>.Create(nameof(Status), BadgeStatus.None,
            validateValue: static (_, value) => value >= BadgeStatus.None && value <= BadgeStatus.Warning,
            propertyChanged: static (badge, _, _) => badge.RefreshIndicator());
    public static readonly BindableProperty<DrawingBadge, BadgeSize> SizeProperty =
        BindableProperty<DrawingBadge, BadgeSize>.Create(nameof(Size), BadgeSize.Default,
            validateValue: static (_, value) => value is BadgeSize.Default or BadgeSize.Small,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingBadge, string?> TextProperty =
        BindableProperty<DrawingBadge, string?>.Create(nameof(Text), null, options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Logical inline and vertical displacement of an overlay indicator, in device-independent units.</summary>
    public static readonly BindableProperty<DrawingBadge, Point> OffsetProperty =
        BindableProperty<DrawingBadge, Point>.Create(nameof(Offset), new Point(0, 0),
            validateValue: static (_, value) => Finite(value.X) && Finite(value.Y), options: BindablePropertyOptions.AffectsArrange);
    private static readonly BindablePropertyKey<DrawingBadge, string> DisplayCountKey =
        BindableProperty<DrawingBadge, string>.CreateReadOnly(nameof(DisplayCount), "", options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingBadge, string> DisplayCountProperty = DisplayCountKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingBadge, bool> IsIndicatorVisibleKey =
        BindableProperty<DrawingBadge, bool>.CreateReadOnly(nameof(IsIndicatorVisible), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingBadge, bool> IsIndicatorVisibleProperty = IsIndicatorVisibleKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingBadge, bool> IsDotKey =
        BindableProperty<DrawingBadge, bool>.CreateReadOnly(nameof(IsDot), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingBadge, bool> IsDotProperty = IsDotKey.BindableProperty;

    public int? Count { get => GetValue(CountProperty); set => SetValue(CountProperty, value); }
    public int OverflowCount { get => GetValue(OverflowCountProperty); set => SetValue(OverflowCountProperty, value); }
    public bool ShowZero { get => GetValue(ShowZeroProperty); set => SetValue(ShowZeroProperty, value); }
    public bool Dot { get => GetValue(DotProperty); set => SetValue(DotProperty, value); }
    public BadgeStatus Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public BadgeSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public Point Offset { get => GetValue(OffsetProperty); set => SetValue(OffsetProperty, value); }
    public string DisplayCount => GetValue(DisplayCountProperty);
    public bool IsIndicatorVisible => GetValue(IsIndicatorVisibleProperty);
    public bool IsDot => GetValue(IsDotProperty);
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private void RefreshIndicator()
    {
        var dot = Dot || (Status != BadgeStatus.None && Count is null);
        SetValue(IsDotKey, dot);
        SetValue(DisplayCountKey, dot || Count is null ? "" : Count > OverflowCount
            ? OverflowCount.ToString(CultureInfo.CurrentCulture) + "+" : Count.Value.ToString(CultureInfo.CurrentCulture));
        SetValue(IsIndicatorVisibleKey, (dot || Count is not null) && (Count != 0 || ShowZero));
    }
}
