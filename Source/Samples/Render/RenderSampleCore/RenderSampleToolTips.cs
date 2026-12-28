using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Tooltip placement, trigger and MVVM examples shared by all drawing backends.</summary>
public sealed class RenderSampleToolTips : DrawingStack
{
    private readonly List<DrawingToolTip> _ownedTips = new();
    public ToolTipExampleModel Model { get; } = new();
    public DrawingToolTip ControlledTip { get; }
    public DrawingButton ControlledAnchor { get; }
    public RenderSampleToolTips()
    {
        Spacing = 18; ClipToBounds = false;
        Label("Tooltip · 100ms 显示 / 100ms 离开；快速缩放与淡入淡出服从全局动效开关");
        var placements = new DrawingSpace { Spacing = 18, Wrap = true, ClipToBounds = false, Margin = new Thickness(0, 32, 0, 0) };
        foreach (var placement in Enum.GetValues<ToolTipPlacement>())
        {
            var button = new DrawingButton { Content = placement.ToString(), Width = 130 };
            OwnTip(button, new DrawingToolTip { Content = "中文提示 / " + placement, TipPlacement = placement });
            placements.Children.Add(button);
        }
        Children.Add(placements);
        Label("Hover / Focus / Click / ContextMenu · 支持组合；焦点示例可使用 Tab");
        var triggers = new DrawingSpace { Spacing = 18, Wrap = true, ClipToBounds = false };
        foreach (var trigger in new[] { ToolTipTrigger.Hover, ToolTipTrigger.Focus, ToolTipTrigger.Click, ToolTipTrigger.ContextMenu, ToolTipTrigger.Hover | ToolTipTrigger.Focus })
        {
            var button = new DrawingButton { Content = trigger.ToString(), Width = 180 };
            DrawingToolTip.SetTip(button, "触发方式：" + trigger); DrawingToolTip.SetTrigger(button, trigger); triggers.Children.Add(button);
        }
        Children.Add(triggers);
        var colors = new DrawingSpace { Spacing = 18, Wrap = true, ClipToBounds = false };
        foreach (var color in new[] { "#1677ff", "#52c41a", "#faad14", "#ff4d4f", "#722ed1" })
        {
            var button = new DrawingButton { Content = color, Width = 160 };
            OwnTip(button, new DrawingToolTip { Content = "自定义颜色 " + color, Background = new SolidColorBrush(Color.FromHtml(color)) }); colors.Children.Add(button);
        }
        Children.Add(colors);
        var noArrow = new DrawingButton { Content = "无箭头", Width = 160 }; var noArrowTip = new DrawingToolTip { Content = "不显示箭头时缩小间距" }; ToolTipAssist.SetShowArrow(noArrowTip, false); OwnTip(noArrow, noArrowTip);
        var centered = new DrawingButton { Content = "边缘方位，箭头指向中心", Width = 300 }; OwnTip(centered, new DrawingToolTip { Content = "PointAtCenter", TipPlacement = ToolTipPlacement.TopLeft, PointAtCenter = true });
        var longText = new DrawingButton { Content = "长文本自动换行", Width = 200 }; DrawingToolTip.SetTip(longText, string.Concat(Enumerable.Repeat("长文本与中文 / Unicode 自动换行，最大宽度 250。", 5)));
        var options = new DrawingSpace { Spacing = 18, Wrap = true, ClipToBounds = false }; options.Children.Add(noArrow); options.Children.Add(centered); options.Children.Add(longText); Children.Add(options);
        Label("MVVM · IsOpen 双向绑定；内容实时更新，空内容隐藏，恢复内容后按受控状态显示");
        ControlledAnchor = new DrawingButton { Content = "受控提示锚点", Width = 240 };
        ControlledTip = new DrawingToolTip { PlacementTarget = ControlledAnchor };
        ControlledAnchor.LogicalOnlyChildren.Add(ControlledTip);
        ControlledTip.SetBinding(DrawingToolTip.ContentProperty, new TypedBinding<ToolTipExampleModel, object?>(Model, static m => m.Text, nameof(ToolTipExampleModel.Text)));
        ControlledTip.SetBinding(DrawingPopup.IsOpenProperty, new TypedBinding<ToolTipExampleModel, bool>(Model, static m => m.IsOpen, nameof(ToolTipExampleModel.IsOpen), BindingMode.TwoWay, static (m, v) => m.IsOpen = v));
        Children.Add(ControlledAnchor);
        var actions = new DrawingSpace { Spacing = 18, Wrap = true, ClipToBounds = false };
        actions.Children.Add(new DrawingButton { Content = "切换开关", Width = 160, Command = Model.Toggle }); actions.Children.Add(new DrawingButton { Content = "更新文字", Width = 160, Command = Model.Update }); actions.Children.Add(new DrawingButton { Content = "清空内容", Width = 160, Command = Model.Clear }); Children.Add(actions);
        Disposed += (_, _) => { _ownedTips.Clear(); };
    }
    private void OwnTip(DrawingElement anchor, DrawingToolTip tip) { _ownedTips.Add(tip); DrawingToolTip.SetTip(anchor, tip); }
    private void Label(string text) => Children.Add(new DrawingTextBlock { Text = text, Wrapping = MicroSugar.Mxui.Rendering.TextLayoutWrapping.Wrap });
}

public sealed class ToolTipExampleModel : INotifyPropertyChanged
{
    private bool _open; private string _text = "普通 ViewModel 的受控提示"; private int _revision;
    public bool IsOpen { get => _open; set { if (_open == value) return; _open = value; PropertyChanged?.Invoke(this, new(nameof(IsOpen))); } }
    public string Text { get => _text; set { if (_text == value) return; _text = value; PropertyChanged?.Invoke(this, new(nameof(Text))); } }
    public Command Toggle { get; }
    public Command Update { get; }
    public Command Clear { get; }
    public ToolTipExampleModel() { Toggle = new Command(() => IsOpen = !IsOpen); Update = new Command(() => Text = "内容更新 " + ++_revision); Clear = new Command(() => Text = string.Empty); }
    public event PropertyChangedEventHandler? PropertyChanged;
}



