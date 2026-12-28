using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.SampleDesignVerification;

/// <summary>Ordinary declarations shared by Gallery and raster verification.</summary>
public sealed class ComponentVerificationView : DrawingCanvas
{
    public DrawingMenu Menu { get; } = new() { Mode = DrawingMenuMode.Inline, IsNavigationEnabled = true, SelectedKey = "leaf" };
    public DrawingMenuItem Branch { get; } = new() { Header = "子菜单 / Submenu", Icon = "B", IsExpanded = true };
    public DrawingComboBox Select { get; } = new() { ItemsSource = new[] { "上海 Shanghai", "北京 Beijing", "杭州 Hangzhou", "深圳 Shenzhen" }, SelectedIndex = 1, PlaceholderText = "请选择" };
    public DrawingMultiSelect Multiple { get; } = new() { ItemsSource = new[] { "上海", "北京", "杭州", "深圳" }, SelectedValues = ["上海", "北京"], PlaceholderText = "请选择多个城市" };
    public DrawingDatePicker Date { get; } = new() { SelectedDate = new DateTime(2024, 6, 15), CultureName = "zh-CN" };
    public DrawingNumericUpDown Number { get; } = new() { Value = 25, Minimum = 0, Maximum = 100 };
    public DrawingSwitch Toggle { get; } = new() { CheckedContent = "开", UncheckedContent = "关" };
    public DrawingSlider Slider { get; } = new() { Value = 35 };
    public DrawingButton TipAnchor { get; } = new() { Content = "边缘 Tooltip", AutomationName = "边缘提示" };
    public DrawingToolTip Tip { get; } = new() { Content = "提示 / Tooltip：边缘翻转、箭头、圆角与裁剪。", TipPlacement = ToolTipPlacement.Top };
    public DrawingDrawer Drawer { get; } = new() { Title = "Drawer 抽屉", Content = "正文：检查标题、内边距、遮罩、边缘和阴影。", Extent = 378 };
    public DrawingOverlayMessageBox Modal { get; } = new() { Title = "Modal 对话框", Content = "正文 / Content：检查圆角、按钮间距与主题继承。", Buttons = MessageBoxButtons.OkCancel, Width = 520, Height = 240 };
    public Dictionary<string, DrawingElement> Regions { get; } = new(StringComparer.Ordinal);
    public ComponentVerificationView()
    {
        Width = 740; Height = 880; ClipToBounds = false;
        // An absolute board: keep it at the top-left of the page (layout centres size-limited Stretch elements).
        HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Top;
        Place(Text("组件令牌 / Components", 22), 16, 12, 700);
        var group = new DrawingMenuItem { Header = "导航分组 / Navigation", IsGroupHeader = true };
        group.Items.Add(new DrawingMenuItem { Header = "概览 / Overview", Icon = "A", Key = "overview" });
        Branch.Items.Add(new DrawingMenuItem { Header = "已选择 / Selected", Key = "leaf", Icon = "+" });
        Branch.Items.Add(new DrawingMenuItem { Header = "禁用 / Disabled", IsEnabled = false }); group.Items.Add(Branch); Menu.Items.Add(group);
        Place(Menu, 16, 70); Regions["menu"] = Menu;
        Place(Text("Select / 单选与搜索"), 320, 60, 350); Place(Select, 320, 90, 340); Regions["select"] = Select;
        Place(Text("Multiple / 多选标签"), 320, 145, 350); Place(Multiple, 320, 175, 340); Regions["multiple"] = Multiple;
        Place(Text("DatePicker / 固定日期"), 320, 230, 350); Place(Date, 320, 260, 340); Regions["date"] = Date;
        Place(Text("InputNumber / 数字输入"), 320, 315, 350); Place(Number, 320, 345, 240); Regions["number"] = Number;
        Place(Toggle, 320, 410); Regions["switch"] = Toggle; Place(Slider, 320, 460, 340); Regions["slider"] = Slider;
        Place(new DrawingRadioButton { Content = "已选 Radio", GroupName = "component-preview", IsChecked = true }, 320, 520, 180);
        Place(new DrawingRadioButton { Content = "禁用 Radio", IsEnabled = false, IsChecked = true }, 520, 520, 180);
        Place(new DrawingButton { Content = "打开 Drawer", Command = new Command(() => Drawer.Show(TipAnchor)) }, 16, 590, 150);
        Place(new DrawingButton { Content = "打开 Modal", Command = new Command(() => Modal.Show(TipAnchor)) }, 180, 590, 150);
        Place(TipAnchor, 520, 690, 180); Regions["anchor"] = TipAnchor; DrawingToolTip.SetTip(TipAnchor, Tip);
        Place(Text("切换页面上方的宽松令牌，观察组件尺寸、内边距、圆角、手柄和动效变化。"), 16, 780, 700);
    }
    private void Place(DrawingElement control, double left, double top, double width = 0)
    { if (width > 0) control.Width = width; DrawingCanvas.SetLeft(control, left); DrawingCanvas.SetTop(control, top); Children.Add(control); }
    private static DrawingTextBlock Text(string value, double? size = null)
    {
        var text = new DrawingTextBlock { Text = value, Wrapping = TextLayoutWrapping.Wrap }; if (size is { } font) text.FontSize = font;
        text.SetDynamicResource(DrawingTextBlock.ForegroundProperty, "antd.text"); return text;
    }
}
