using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.DrawControls.Styles.Assists;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Button appearance matrix and ordinary ViewModel-driven loading, without UI timers.</summary>
public sealed class RenderSampleButtons : DrawingStack
{
    public ButtonExampleModel Model { get; } = new();
    public DrawingButton Submit { get; }
    public RenderSampleButtons()
    {
        Width = 1000; Spacing = 16; VerticalAlignment = VerticalAlignment.Top; ClipToBounds = false;
        Children.Add(new DrawingTextBlock { Text = "Button 按钮 · 外观、状态与 MVVM", FontSize = 24 });
        Label("五种基础外观 · 按内容宽度排列");
        Row(Create("Default"), Create("Primary", "primary"), Create("Dashed", "dashed"), Create("Text", "text"), Create("Link", "link"));
        Label("危险操作 · 相同外观下的颜色与交互状态");
        Row(Create("删除", "error"), Create("删除", "primary error"), Create("删除", "dashed error"), Create("删除", "text error"), Create("删除", "link error"));
        Label("禁用 · 文字与链接保持透明背景");
        var disabled = new[] { Create("Default"), Create("Primary", "primary"), Create("Dashed", "dashed"), Create("Text", "text"), Create("Link", "link") };
        foreach (var button in disabled) button.IsEnabled = false;
        Row(disabled);
        Label("Small 24 / Medium 32 / Large 40 · 圆形、胶囊与图标按钮");
        var small = Create("Small", "primary"); ButtonAssist.SetSize(small, ButtonSize.Small);
        var medium = Create("Medium", "primary");
        var large = Create("Large", "primary"); ButtonAssist.SetSize(large, ButtonSize.Large);
        var round = Create("Round", "primary"); ButtonAssist.SetShape(round, ButtonShape.Round);
        var circle = Create("+", "primary"); circle.AutomationName = "新增"; ButtonAssist.SetShape(circle, ButtonShape.Circle);
        var icon = Create("+", "dashed"); icon.AutomationName = "添加条目"; ButtonAssist.SetIsIconOnly(icon, true);
        Row(small, medium, large, round, circle, icon);
        Label("图标插槽 · 自动间距，加载时替换前置图标");
        var start = Create("新增", "primary"); ControlAssist.SetInnerLeftContent(start, "+");
        var end = Create("下一步"); ControlAssist.SetInnerRightContent(end, "→");
        Row(start, end, Create("无图标时没有额外留白"));
        Label("Ghost · 用于有色背景");
        var ghostRow = new DrawingSpace { Spacing = 12, ClipToBounds = false };
        foreach (var button in new[] { Create("Default", "ghost"), Create("Primary", "primary ghost"), Create("Dashed", "dashed ghost"), Create("Danger", "error ghost") }) ghostRow.Children.Add(button);
        Children.Add(new DrawingBorder { Background = new SolidColorBrush(Color.FromRgb(48, 62, 77)), Padding = new Thickness(16), CornerRadius = new CornerRadius(8), Child = ghostRow });
        Label("MVVM 加载态 · 提交后阻止重复激活，完成后恢复；动效开关不影响业务状态");
        Submit = Create("提交", "primary"); Submit.Command = Model.Submit;
        ControlAssist.SetInnerLeftContent(Submit, "↑");
        Submit.SetBinding(DrawingButton.IsLoadingProperty, new TypedBinding<ButtonExampleModel, bool>(Model, static m => m.IsLoading, nameof(ButtonExampleModel.IsLoading)));
        Row(Submit, new DrawingButton { Content = "完成请求", Command = Model.Complete });
        var status = new DrawingTextBlock();
        status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<ButtonExampleModel, string>(Model, static m => m.Status, nameof(ButtonExampleModel.Status)));
        Children.Add(status);
        var loading = new[] { Create("Default"), Create("Primary", "primary"), Create("Danger", "primary error"), Create("Text", "text"), Create("Link", "link") };
        foreach (var button in loading) button.IsLoading = true;
        Row(loading);
        Label("Block · 显式占满可用宽度；Tab 查看独立焦点轮廓");
        var block = Create("Block button", "primary"); ButtonAssist.SetIsBlock(block, true); Children.Add(block);
        Children.Add(new DrawingTextBlock { Text = "动效跟随框架统一设置；关闭或减少动效时保留静态加载图标。" });
    }
    private static DrawingButton Create(string content, string classes = "")
    {
        var button = new DrawingButton { Content = content };
        foreach (var name in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) button.StyleClasses.Add(name);
        return button;
    }
    private void Label(string text) => Children.Add(new DrawingTextBlock { Text = text, FontSize = 16 });
    private void Row(params DrawingButton[] buttons)
    { var row = new DrawingSpace { Spacing = 12, Alignment = SpaceAlignment.Center, ClipToBounds = false }; foreach (var button in buttons) row.Children.Add(button); Children.Add(row); }
}

public sealed class ButtonExampleModel : INotifyPropertyChanged
{
    private bool _loading; private int _submissions;
    public bool IsLoading { get => _loading; set { if (_loading == value) return; _loading = value; PropertyChanged?.Invoke(this, new(nameof(IsLoading))); PropertyChanged?.Invoke(this, new(nameof(Status))); } }
    public int Submissions => _submissions;
    public string Status => $"提交次数：{_submissions}；状态：{(IsLoading ? "请求处理中" : "可提交")}";
    public Command Submit { get; }
    public Command Complete { get; }
    public ButtonExampleModel()
    {
        Submit = new Command(() => { _submissions++; IsLoading = true; });
        Complete = new Command(() => IsLoading = false);
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
