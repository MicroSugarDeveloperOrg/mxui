using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.SampleDesignVerification;

public sealed class DesignVerificationModel : INotifyPropertyChanged
{
    private bool _spacious;
    public AntDesignTheme Theme { get; } = new();
    public bool? Spacious
    {
        get => _spacious;
        set
        {
            if (_spacious == (value == true)) return;
            _spacious = value == true;
            Theme.Seed = Theme.Seed.WithMetrics(_spacious ? new AntDesignMetrics(fontSize: 18, spacing: 12, radius: 10,
                controlHeight: 40, controlPadding: new Thickness(20, 2), motionDuration: TimeSpan.FromMilliseconds(300)).WithComponents(SpaciousComponents()) : AntDesignMetrics.Default);
            PropertyChanged?.Invoke(this, new(nameof(Spacious)));
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    private static AntDesignComponentMetrics SpaciousComponents() => AntDesignComponentMetrics.Default
        .With(AntDesignComponentTokens.MenuItemHeight, 48d).With(AntDesignComponentTokens.SelectHeight, 40d)
        .With(AntDesignComponentTokens.SelectFontSize, 18d).With(AntDesignComponentTokens.SelectRadius, new CornerRadius(10))
        .With(AntDesignComponentTokens.SelectOptionPadding, new Thickness(16, 8))
        .With(AntDesignComponentTokens.SwitchHeight, 28d).With(AntDesignComponentTokens.SwitchWidth, 56d).With(AntDesignComponentTokens.SwitchRadius, new CornerRadius(14))
        .With(AntDesignComponentTokens.SliderHandleDiameter, 14d).With(AntDesignComponentTokens.SliderTrackThickness, 6d)
        .With(AntDesignComponentTokens.MenuMotionDuration, TimeSpan.FromMilliseconds(400)).With(AntDesignComponentTokens.SwitchMotionDuration, TimeSpan.FromMilliseconds(400))
        .With(AntDesignComponentTokens.OverlayShadow, new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 6, 18, color: Color.FromArgb(60, 0, 0, 0))))
        .With(AntDesignComponentTokens.OverlayPadding, new Thickness(32)).With(AntDesignComponentTokens.ModalFooterSpacing, 16d)
        .With(AntDesignComponentTokens.InputNumberHeight, 40d).With(AntDesignComponentTokens.InputNumberFontSize, 18d)
        .With(AntDesignComponentTokens.PickerHeight, 40d).With(AntDesignComponentTokens.PickerPadding, new Thickness(16, 2))
        .With(AntDesignComponentTokens.TimeColumnWidth, 64d).With(AntDesignComponentTokens.TimeCellHeight, 32d)
        .With(AntDesignComponentTokens.PaginationItemExtent, 40d).With(AntDesignComponentTokens.PaginationSpacing, 12d)
        .With(AntDesignComponentTokens.TabHeaderHeight, 54d).With(AntDesignComponentTokens.TabHeaderPadding, new Thickness(24, 16))
        .With(AntDesignComponentTokens.TabContentPadding, new Thickness(20));
}

/// <summary>Ordinary controls shared by Gallery and screenshot tests. No host/lifecycle work.</summary>
public sealed class DesignVerificationView : DrawingStack
{
    public Dictionary<string, DrawingElement> Regions { get; } = new(StringComparer.Ordinal);
    public DesignVerificationModel Model { get; }
    public DrawingButton NormalButton { get; }
    public DrawingButton DisabledButton { get; }
    public DrawingButton LoadingButton { get; }
    public new DrawingTextBox TextInput { get; }
    public DesignVerificationView(DesignVerificationModel? model = null, bool includeComponents = false)
    {
        Model = model ?? new(); Styles.Add(Model.Theme); Spacing = 18; Margin = new(24);
        Children.Add(Text("设计校验 / Theme tokens", 24));
        Children.Add(Text("同一组真实控件用于明暗主题与 DPI 视觉基线。切换下方开关可观察字体、间距、圆角、尺寸和过渡时长的动态令牌。"));
        var density = new DrawingSwitch { CheckedContent = "宽松", UncheckedContent = "默认" };
        density[!DrawingToggleButton.IsCheckedProperty] = TypedBinding.Create(Model, static state => state.Spacious, nameof(DesignVerificationModel.Spacious), static (state, value) => state.Spacious = value);
        Children.Add(density);
        var buttons = new DrawingStack { Orientation = Orientation.Horizontal };
        NormalButton = new DrawingButton { Content = "居中 ABC 0123", Margin = new(6) }; NormalButton.StyleClasses.Add("primary");
        DisabledButton = new DrawingButton { Content = "禁用 Disabled", IsEnabled = false, Margin = new(6) };
        LoadingButton = new DrawingButton { Content = "加载 Loading", IsLoading = true, Margin = new(6) }; LoadingButton.StyleClasses.Add("primary");
        buttons.Children.Add(NormalButton); buttons.Children.Add(DisabledButton); buttons.Children.Add(LoadingButton);
        Children.Add(buttons); Regions["button"] = NormalButton; Regions["disabled"] = DisabledButton; Regions["loading"] = LoadingButton;
        var inputs = new DrawingWrapPanel();
        TextInput = new DrawingTextBox { Text = "居中 ABC 0123", Width = 300, Margin = new(6) };
        inputs.Children.Add(TextInput); inputs.Children.Add(new DrawingTextBox { Text = "禁用输入", IsEnabled = false, Width = 300, Margin = new(6) });
        Children.Add(inputs); Regions["input"] = TextInput;
        var toggles = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new(6) };
        toggles.Children.Add(new DrawingRadioButton { Content = "未选中", GroupName = "baseline", IsChecked = false });
        toggles.Children.Add(new DrawingRadioButton { Content = "已选中", GroupName = "baseline", IsChecked = true });
        toggles.Children.Add(new DrawingRadioButton { Content = "禁用", IsEnabled = false, IsChecked = true });
        toggles.Children.Add(new DrawingSwitch { IsChecked = true }); toggles.Children.Add(new DrawingSwitch { IsChecked = true, IsLoading = true });
        Children.Add(toggles); Regions["toggles"] = toggles;
        var expander = new DrawingExpander { Header = "展开后的圆角与接缝", IsExpanded = true, Content = Text("正文 / expanded content：检查下方圆角、分隔边框和文字对齐。"), Width = 720, HorizontalAlignment = HorizontalAlignment.Left };
        Children.Add(expander); Regions["expander"] = expander;
        var shadow = new DrawingBorder { Width = 440, Height = 108, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new(12), Padding = new(16), Margin = new(12), ClipToBounds = false,
            BorderThickness = 1, BoxShadow = new DrawingBoxShadowCollection(new DrawingBoxShadow(0, 4, 12, color: Color.FromArgb(45, 0, 0, 0))), Child = Text("圆角 / shadow：边框必须连续，阴影完整呈现。") };
        shadow.SetDynamicResource(DrawingElement.BackgroundProperty, AntDesignTokens.SurfaceElevated.Name);
        shadow.SetDynamicResource(DrawingBorder.BorderBrushProperty, AntDesignTokens.Border.Name);
        Children.Add(shadow); Regions["shadow"] = shadow;
        var clipped = new DrawingBorder { Width = 360, Height = 64, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new(12), ClipToBounds = true, Padding = new(12),
            Child = Text("裁剪检查 ABCDEFGHIJKLMNOPQRSTUVWXYZ 0123456789 中文文字到达右边界", 20) };
        clipped.SetDynamicResource(DrawingElement.BackgroundProperty, AntDesignTokens.SurfaceDisabled.Name);
        Children.Add(clipped); Regions["clip"] = clipped;
        var local = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 16 };
        local.Resources.SetToken(AntDesignTokens.FontSize, 16d); local.Resources.SetToken(AntDesignTokens.CornerRadius, new CornerRadius(2));
        local.Children.Add(new DrawingButton { Content = "局部资源字体 16 / 圆角 2" });
        local.Children.Add(new DrawingButton { Content = "本地 Height=48", Height = 48 });
        Children.Add(local); Regions["local"] = local;
        Children.Add(new DrawingProgressBar { Value = 45, Width = 460, Height = 24, HorizontalAlignment = HorizontalAlignment.Left });
        if (includeComponents)
        {
            Children.Add(new ComponentVerificationView());
            Children.Add(Text("扩展组件令牌 / 数字、日期时间、分页与页签", 20));
            Children.Add(new DrawingNumericUpDown { Value = 42, Width = 220, HorizontalAlignment = HorizontalAlignment.Left });
            Children.Add(new DrawingDatePicker { SelectedDate = new DateTime(2024, 6, 15), Width = 220, HorizontalAlignment = HorizontalAlignment.Left });
            Children.Add(new DrawingTimePicker { SelectedTime = new TimeSpan(12, 30, 0), Width = 220, HorizontalAlignment = HorizontalAlignment.Left });
            Children.Add(new DrawingPagination { TotalItems = 500, PageSize = 10 });
            Children.Add(new DrawingTabControl { Height = 180, ItemsSource = new[] { new DrawingTabItem { Header = "组件尺寸", Content = "切换顶部的密度开关，观察这些组件的令牌更新。" }, new DrawingTabItem { Header = "局部覆盖", Content = "局部资源和本地属性继续保持各自优先级。" } }, SelectedIndex = 0 });
        }
    }
    private static DrawingTextBlock Text(string value, double? size = null)
    {
        var text = new DrawingTextBlock { Text = value, Wrapping = TextLayoutWrapping.Wrap };
        if (size is { } font) text.FontSize = font;
        text.SetDynamicResource(DrawingTextBlock.ForegroundProperty, AntDesignTokens.Text.Name); return text;
    }
}
