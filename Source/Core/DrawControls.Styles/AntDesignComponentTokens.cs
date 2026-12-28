using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Typed component appearance keys; defaults preserve the accepted templates.</summary>
public static class AntDesignComponentTokens
{
    private static readonly ThemeTokenBuilder DefaultsBuilder = new();
    private static readonly List<ThemeTokenKey> Keys = new();
    private static ThemeTokenKey<T> Add<T>(string name, T value, Func<T, bool>? validate = null)
    { var key = new ThemeTokenKey<T>("antd." + name, validate); DefaultsBuilder.Set(key, value); Keys.Add(key); return key; }
    private static bool Nonnegative(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0;
    private static bool Positive(double value) => Nonnegative(value) && value > 0;
    private static bool Insets(Thickness value) => Nonnegative(value.Left) && Nonnegative(value.Top) && Nonnegative(value.Right) && Nonnegative(value.Bottom);
    private static bool Corners(CornerRadius value) => Nonnegative(value.TopLeft) && Nonnegative(value.TopRight) && Nonnegative(value.BottomRight) && Nonnegative(value.BottomLeft) && Nonnegative(value.TopLeftY) && Nonnegative(value.TopRightY) && Nonnegative(value.BottomRightY) && Nonnegative(value.BottomLeftY);
    private static bool Duration(TimeSpan value) => value >= TimeSpan.Zero;

    public static readonly ThemeTokenKey<double> MenuWidth = Add("menu.width", 256d, Positive);
    public static readonly ThemeTokenKey<double> MenuCollapsedWidth = Add("menu.collapsed-width", 80d, Positive);
    public static readonly ThemeTokenKey<double> MenuItemHeight = Add("menu.item-height", 40d, Positive);
    public static readonly ThemeTokenKey<double> MenuHorizontalHeight = Add("menu.horizontal-height", 46d, Positive);
    public static readonly ThemeTokenKey<double> MenuGroupHeight = Add("menu.group-height", 32d, Positive);
    public static readonly ThemeTokenKey<Thickness> MenuItemPadding = Add("menu.item-padding", new Thickness(16, 8), Insets);
    public static readonly ThemeTokenKey<Thickness> MenuInlinePadding = Add("menu.inline-padding", new Thickness(24, 8), Insets);
    public static readonly ThemeTokenKey<Thickness> MenuHorizontalPadding = Add("menu.horizontal-padding", new Thickness(20, 8), Insets);
    public static readonly ThemeTokenKey<Thickness> MenuGroupPadding = Add("menu.group-padding", new Thickness(16, 8, 16, 4), Insets);
    public static readonly ThemeTokenKey<Thickness> MenuItemMargin = Add("menu.item-margin", new Thickness(4, 2), Insets);
    public static readonly ThemeTokenKey<CornerRadius> MenuRadius = Add("menu.radius", new CornerRadius(8), Corners);
    public static readonly ThemeTokenKey<double> MenuSlotGap = Add("menu.slot-gap", 8d, Nonnegative);
    public static readonly ThemeTokenKey<double> MenuInlineIndent = Add("menu.inline-indent", 24d, Nonnegative);
    public static readonly ThemeTokenKey<double> MenuGroupIndent = Add("menu.group-indent", 16d, Nonnegative);
    public static readonly ThemeTokenKey<TimeSpan> MenuMotionDuration = Add("menu.motion-duration", TimeSpan.FromMilliseconds(200), Duration);
    public static readonly ThemeTokenKey<TimeSpan> MenuIndicatorDuration = Add("menu.indicator-duration", TimeSpan.FromMilliseconds(180), Duration);

    public static readonly ThemeTokenKey<double> SelectHeight = Add("select.height", 32d, Positive);
    public static readonly ThemeTokenKey<double> SelectFontSize = Add("select.font-size", 14d, Positive);
    public static readonly ThemeTokenKey<CornerRadius> SelectRadius = Add("select.radius", new CornerRadius(6), Corners);
    public static readonly ThemeTokenKey<Thickness> SelectPadding = Add("select.padding", new Thickness(11, 0), Insets);
    public static readonly ThemeTokenKey<double> SelectGap = Add("select.gap", 4d, Nonnegative);
    public static readonly ThemeTokenKey<Thickness> MultiSelectPadding = Add("select.multiple-padding", new Thickness(4, 3), Insets);
    public static readonly ThemeTokenKey<Thickness> SelectPopupPadding = Add("select.popup-padding", new Thickness(4), Insets);
    public static readonly ThemeTokenKey<CornerRadius> SelectPopupRadius = Add("select.popup-radius", new CornerRadius(8), Corners);
    public static readonly ThemeTokenKey<Thickness> SelectOptionPadding = Add("select.option-padding", new Thickness(12, 5), Insets);
    public static readonly ThemeTokenKey<CornerRadius> SelectOptionRadius = Add("select.option-radius", new CornerRadius(4), Corners);
    public static readonly ThemeTokenKey<TimeSpan> SelectMotionDuration = Add("select.motion-duration", TimeSpan.FromMilliseconds(200), Duration);
    public static readonly ThemeTokenKey<DrawingBoxShadowCollection?> SelectShadow = Add<DrawingBoxShadowCollection?>("select.shadow", null);

    public static readonly ThemeTokenKey<double> SwitchWidth = Add("switch.width", 44d, Positive);
    public static readonly ThemeTokenKey<double> SwitchHeight = Add("switch.height", 22d, Positive);
    public static readonly ThemeTokenKey<CornerRadius> SwitchRadius = Add("switch.radius", new CornerRadius(11), Corners);
    public static readonly ThemeTokenKey<double> SwitchSmallWidth = Add("switch.small-width", 28d, Positive);
    public static readonly ThemeTokenKey<double> SwitchSmallHeight = Add("switch.small-height", 16d, Positive);
    public static readonly ThemeTokenKey<CornerRadius> SwitchSmallRadius = Add("switch.small-radius", new CornerRadius(8), Corners);
    public static readonly ThemeTokenKey<double> SwitchThumbInset = Add("switch.thumb-inset", 2d, Nonnegative);
    public static readonly ThemeTokenKey<TimeSpan> SwitchMotionDuration = Add("switch.motion-duration", TimeSpan.FromMilliseconds(200), Duration);

    public static readonly ThemeTokenKey<double> SliderTrackThickness = Add("slider.track-thickness", 4d, Positive);
    public static readonly ThemeTokenKey<double> SliderHandleDiameter = Add("slider.handle-diameter", 10d, Positive);
    public static readonly ThemeTokenKey<double> SliderActiveScale = Add("slider.active-scale", 1.2d, Positive);
    public static readonly ThemeTokenKey<double> SliderHandleBorder = Add("slider.handle-border", 2d, Nonnegative);
    public static readonly ThemeTokenKey<double> SliderActiveBorder = Add("slider.active-border", 2.5d, Nonnegative);
    public static readonly ThemeTokenKey<CornerRadius> SliderRadius = Add("slider.radius", new CornerRadius(2), Corners);
    public static readonly ThemeTokenKey<TimeSpan> SliderMotionDuration = Add("slider.motion-duration", TimeSpan.FromMilliseconds(200), Duration);

    public static readonly ThemeTokenKey<CornerRadius> OverlayRadius = Add("overlay.radius", new CornerRadius(8), Corners);
    public static readonly ThemeTokenKey<Thickness> OverlayPadding = Add("overlay.padding", new Thickness(24), Insets);
    public static readonly ThemeTokenKey<double> OverlayTitleFontSize = Add("overlay.title-font-size", 16d, Positive);
    public static readonly ThemeTokenKey<Thickness> DrawerHeaderPadding = Add("drawer.header-padding", new Thickness(24, 16), Insets);
    public static readonly ThemeTokenKey<double> DrawerLargeExtent = Add("drawer.large-extent", 736d, Positive);
    public static readonly ThemeTokenKey<Thickness> ModalPadding = Add("modal.padding", new Thickness(24, 20), Insets);
    public static readonly ThemeTokenKey<double> ModalFooterSpacing = Add("modal.footer-spacing", 8d, Nonnegative);
    public static readonly ThemeTokenKey<TimeSpan> OverlayMotionDuration = Add("overlay.motion-duration", TimeSpan.FromMilliseconds(200), Duration);
    public static readonly ThemeTokenKey<TimeSpan> DrawerMotionDuration = Add("drawer.motion-duration", TimeSpan.FromMilliseconds(300), Duration);
    public static readonly ThemeTokenKey<DrawingBoxShadowCollection?> OverlayShadow = Add<DrawingBoxShadowCollection?>("overlay.shadow", null);
    public static readonly ThemeTokenKey<Thickness> ToolTipPadding = Add("tooltip.padding", new Thickness(8, 6), Insets);
    public static readonly ThemeTokenKey<TimeSpan> ToolTipMotionDuration = Add("tooltip.motion-duration", TimeSpan.FromMilliseconds(100), Duration);

    public static readonly ThemeTokenKey<double> InputNumberHeight = Add("input-number.height", 32d, Positive);
    public static readonly ThemeTokenKey<double> InputNumberFontSize = Add("input-number.font-size", 14d, Positive);
    public static readonly ThemeTokenKey<CornerRadius> InputNumberRadius = Add("input-number.radius", new CornerRadius(6), Corners);
    public static readonly ThemeTokenKey<Thickness> InputNumberPadding = Add("input-number.padding", new Thickness(11, 4), Insets);
    public static readonly ThemeTokenKey<TimeSpan> InputNumberMotionDuration = Add("input-number.motion-duration", TimeSpan.FromMilliseconds(200), Duration);
    public static readonly ThemeTokenKey<double> PickerHeight = Add("picker.height", 32d, Positive);
    public static readonly ThemeTokenKey<double> PickerFontSize = Add("picker.font-size", 14d, Positive);
    public static readonly ThemeTokenKey<CornerRadius> PickerRadius = Add("picker.radius", new CornerRadius(6), Corners);
    public static readonly ThemeTokenKey<Thickness> PickerPadding = Add("picker.padding", new Thickness(11, 0), Insets);
    public static readonly ThemeTokenKey<double> TimeColumnWidth = Add("time-picker.column-width", 56d, Positive);
    public static readonly ThemeTokenKey<double> TimeColumnHeight = Add("time-picker.column-height", 224d, Positive);
    public static readonly ThemeTokenKey<double> TimeCellHeight = Add("time-picker.cell-height", 28d, Positive);
    public static readonly ThemeTokenKey<double> CalendarCellExtent = Add("calendar.cell-extent", 24d, Positive);
    public static readonly ThemeTokenKey<CornerRadius> CalendarCellRadius = Add("calendar.cell-radius", new CornerRadius(4), Corners);
    public static readonly ThemeTokenKey<double> CalendarFullscreenWidth = Add("calendar.fullscreen-width", 840d, Positive);
    public static readonly ThemeTokenKey<double> CalendarFullscreenHeight = Add("calendar.fullscreen-height", 720d, Positive);
    public static readonly ThemeTokenKey<double> PaginationItemExtent = Add("pagination.item-extent", 32d, Positive);
    public static readonly ThemeTokenKey<double> PaginationSmallItemExtent = Add("pagination.small-item-extent", 24d, Positive);
    public static readonly ThemeTokenKey<Thickness> PaginationItemPadding = Add("pagination.item-padding", new Thickness(6, 0), Insets);
    public static readonly ThemeTokenKey<double> PaginationSpacing = Add("pagination.spacing", 8d, Nonnegative);
    public static readonly ThemeTokenKey<double> TabHeaderHeight = Add("tabs.header-height", 46d, Positive);
    public static readonly ThemeTokenKey<Thickness> TabHeaderPadding = Add("tabs.header-padding", new Thickness(20, 12), Insets);
    public static readonly ThemeTokenKey<Thickness> TabContentPadding = Add("tabs.content-padding", new Thickness(12), Insets);
    public static readonly ThemeTokenKey<double> TabVerticalWidth = Add("tabs.vertical-width", 180d, Positive);
    public static readonly ThemeTokenKey<double> TabIndicatorThickness = Add("tabs.indicator-thickness", 2d, Positive);
    public static readonly ThemeTokenKey<TimeSpan> TabMotionDuration = Add("tabs.motion-duration", TimeSpan.FromMilliseconds(180), Duration);

    public static IReadOnlyList<ThemeTokenKey> All { get; } = Array.AsReadOnly(Keys.ToArray());
    internal static ThemeTokenSnapshot Defaults { get; } = DefaultsBuilder.Build();
}

/// <summary>Immutable component configuration. With validates before creating a replacement.</summary>
public sealed class AntDesignComponentMetrics
{
    public static AntDesignComponentMetrics Default { get; } = new(AntDesignComponentTokens.Defaults);
    private readonly ThemeTokenSnapshot _tokens;
    private AntDesignComponentMetrics(ThemeTokenSnapshot tokens) => _tokens = tokens;
    public T Get<T>(ThemeTokenKey<T> key) => _tokens.Get(key);
    public AntDesignComponentMetrics With<T>(ThemeTokenKey<T> key, T value)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        var registered = AntDesignComponentTokens.All.FirstOrDefault(known => known.Name == key.Name && known.ValueType == key.ValueType) as ThemeTokenKey<T>;
        if (registered is null)
            throw new ArgumentException("Use a registered component metric key.", nameof(key));
        registered.Validate(value);
        return new(new ThemeTokenBuilder().Merge(_tokens).Set(key, value).Build());
    }
    internal ThemeTokenSnapshot Tokens => _tokens;
}
