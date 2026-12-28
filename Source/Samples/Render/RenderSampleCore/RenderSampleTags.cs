using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleTags : DrawingStack
{
    public TagSampleModel Model { get; } = new();
    public RenderSampleTags()
    {
        Spacing = 16;
        Label("Tag 标签", 24); Label("分类、状态、可关闭标签与可选择话题；颜色过渡遵循全局动效开关。");
        foreach (var variant in new[] { TagVariant.Filled, TagVariant.Outlined, TagVariant.Solid })
        {
            Label(variant.ToString()); var row = new DrawingSpace { Spacing = 8, Wrap = true, ClipToBounds = false };
            foreach (var tone in new[] { TagTone.Default, TagTone.Success, TagTone.Processing, TagTone.Error, TagTone.Warning, TagTone.Blue, TagTone.Purple })
            { var tag = new DrawingTag { Content = tone.ToString() }; TagAssist.SetTone(tag, tone); TagAssist.SetVariant(tag, variant); row.Children.Add(tag); }
            Children.Add(row);
        }
        Label("预设色 / 图标 / 自定义颜色");
        var colors = new DrawingSpace { Spacing = 8, Wrap = true, ClipToBounds = false };
        foreach (var tone in new[] { TagTone.Magenta, TagTone.Red, TagTone.Volcano, TagTone.Orange, TagTone.Gold, TagTone.Lime, TagTone.Green, TagTone.Cyan, TagTone.GeekBlue })
        { var tag = new DrawingTag { Content = tone.ToString() }; TagAssist.SetTone(tag, tone); colors.Children.Add(tag); } Children.Add(colors);
        var icon = new DrawingTag { Content = "已完成" }; TagAssist.SetTone(icon, TagTone.Success); TagAssist.SetIcon(icon, "✓"); Children.Add(icon);
        var custom = new DrawingTag { Content = "自定义颜色" }; TagAssist.SetTone(custom, TagTone.Blue); TagAssist.SetAccent(custom, new SolidColorBrush(Color.FromHtml("#08979c"))); Children.Add(custom);
        Label("MVVM 关闭 / 恢复；CloseCommand.CanExecute 控制关闭操作");
        var closable = new DrawingTag { Content = "可以关闭并恢复", IsClosable = true, CloseCommand = Model.Close };
        closable.SetBinding(DrawingTag.IsClosedProperty, new TypedBinding<TagSampleModel, bool>(Model, static m => m.Closed, nameof(TagSampleModel.Closed), BindingMode.TwoWay, static (m, value) => m.Closed = value)); Children.Add(closable);
        var actions = new DrawingSpace { Spacing = 12, Wrap = true };
        actions.Children.Add(new DrawingButton { Content = "恢复标签", Command = Model.Restore });
        actions.Children.Add(new DrawingButton { Content = "允许 / 禁止关闭", Command = Model.ToggleClose }); Children.Add(actions);
        Label("Checkable Tag：多个独立话题，双向绑定普通 VM");
        var topics = new DrawingSpace { Spacing = 8, Wrap = true, ClipToBounds = false };
        foreach (var topic in Model.Topics)
        {
            var tag = new DrawingTag { Content = topic.Name, IsCheckable = true, IsClosable = topic.Name == "跨平台" };
            tag.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<TagTopicModel, bool?>(topic, static m => m.Selected, nameof(TagTopicModel.Selected), BindingMode.TwoWay, static (m, value) => m.Selected = value == true));
            topics.Children.Add(tag);
        }
        topics.Children.Add(new DrawingTag { Content = "禁用话题", IsCheckable = true, IsEnabled = false }); Children.Add(topics);
        var boundTopic = Model.Topics[2];
        Children.Add(new DrawingButton { Content = "从模型切换 MVVM", Command = new Command(() => boundTopic.Selected = !boundTopic.Selected) });
        var status = new DrawingTextBlock(); status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<TagSampleModel, string>(Model, static m => m.Status, nameof(TagSampleModel.Status))); Children.Add(status);
    }
    private void Label(string text, double size = 14) => Children.Add(new DrawingTextBlock { Text = text, FontSize = size, Wrapping = MicroSugar.Mxui.Rendering.TextLayoutWrapping.Wrap });
}

public sealed class TagSampleModel : INotifyPropertyChanged
{
    private bool _closed, _allowClose = true;
    public bool Closed { get => _closed; set { if (_closed == value) return; _closed = value; Changed(nameof(Closed)); } }
    public TagTopicModel[] Topics { get; } = [ new("Native", true), new("自绘", true), new("MVVM", false), new("跨平台", false) ];
    public string Status => $"Closed={Closed} · AllowClose={_allowClose} · 话题：{string.Join(", ", Topics.Where(topic => topic.Selected).Select(topic => topic.Name))}";
    public Command Close { get; }
    public Command Restore { get; }
    public Command ToggleClose { get; }
    public TagSampleModel()
    {
        Close = new(() => Changed(nameof(Status)), () => _allowClose); Restore = new(() => Closed = false);
        ToggleClose = new(() => { _allowClose = !_allowClose; Close.RaiseCanExecuteChanged(); Changed(nameof(Status)); });
        foreach (var topic in Topics) topic.PropertyChanged += (_, _) => Changed(nameof(Status));
    }
    private void Changed(string name) { PropertyChanged?.Invoke(this, new(name)); if (name != nameof(Status)) PropertyChanged?.Invoke(this, new(nameof(Status))); }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class TagTopicModel(string name, bool selected) : INotifyPropertyChanged
{
    public string Name { get; } = name;
    private bool _selected = selected;
    public bool Selected { get => _selected; set { if (_selected == value) return; _selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}
