using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleSegmented : DrawingStack
{
    public RenderSampleSegmented()
    {
        Spacing = 16;
        void Label(string text) => Children.Add(new DrawingTextBlock { Text = text, Wrapping = TextLayoutWrapping.Wrap });
        Label("Segmented 分段控制器：点击、方向键、Home / End；选中滑块的过渡动画由 Styles 模板实现。");
        foreach (var size in new[] { SegmentedSize.Small, SegmentedSize.Medium, SegmentedSize.Large })
            Children.Add(new DrawingSegmented { Size = size, ItemsSource = new[] { "Daily", "Weekly", "Monthly", "Quarterly", "Yearly" }, SelectedIndex = 1 });
        Label("Block 等分宽度 / 圆形 / 单项禁用 / RTL");
        Children.Add(new DrawingSegmented { IsBlock = true, Width = 600, ItemsSource = new[] { "列表", "看板", "日历" } });
        Children.Add(new DrawingSegmented { IsRound = true, ItemsSource = new[] { "全部", "待处理", "已完成" } });
        Children.Add(new DrawingSegmented { AutomationName = "地图模式", ItemsSource = new[] {
            new DrawingSegmentedOption { Value = "map", Label = "地图" }, new DrawingSegmentedOption { Value = "transit", Label = "公共交通", IsEnabled = false },
            new DrawingSegmentedOption { Value = "satellite", Label = "卫星" } } });
        Children.Add(new DrawingSegmented { AutomationName = "RTL 分段控制器", FlowDirection = DrawingFlowDirection.RightToLeft, ItemsSource = new[] { "Start", "Center", "End" } });
        var row = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 24 };
        row.Children.Add(new DrawingSegmented { AutomationName = "垂直分段控制器", Orientation = Orientation.Vertical, ItemsSource = new[] { "春季", "夏季", "秋季", "冬季" } });
        row.Children.Add(new DrawingSegmented { AutomationName = "禁用分段控制器", IsEnabled = false, ItemsSource = new[] { "禁用", "不可操作" } }); Children.Add(row);
        var options = new ObservableCollection<DrawingSegmentedOption>
        {
            new() { Label = "选项 1" },
            new() { Label = "选项 2" }
        };
        var model = new SelectionModel { Selected = options[0] };
        var dynamicOptions = new DrawingSegmented { AutomationName = "动态分段控制器", ItemsSource = options };
        dynamicOptions.SetBinding(DrawingListBox.SelectedItemProperty, new TypedBinding<SelectionModel, object?>(model,
            static m => m.Selected, nameof(SelectionModel.Selected), BindingMode.TwoWay, static (m, item) => m.Selected = item));
        Children.Add(dynamicOptions);
        var selected = new DrawingTextBlock();
        selected.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<SelectionModel, string>(model,
            static m => $"模型选中项 {m.Selected}", nameof(SelectionModel.Selected)));
        Children.Add(selected);
        var changes = new DrawingWrapPanel { ItemSpacing = 8 };
        void ActionButton(string label, Action action)
        {
            var button = new DrawingButton { Content = label };
            button.Click += (_, _) => action();
            changes.Children.Add(button);
        }
        var nextOption = 3;
        ActionButton("动态追加选项", () => options.Add(new() { Label = "选项 " + nextOption++ }));
        ActionButton("从模型选择末项", () => { if (options.Count > 0) model.Selected = options[^1]; });
        ActionButton("将首项移到末尾", () => { if (options.Count > 1) options.Move(0, options.Count - 1); });
        ActionButton("删除当前选项", () => { if (model.Selected is DrawingSegmentedOption item) options.Remove(item); });
        Children.Add(changes);
        var motion = new DrawingButton { Content = "切换应用全局动效", HorizontalAlignment = HorizontalAlignment.Left };
        motion.Click += (_, _) =>
        {
            if ((DrawingTree.GetVisualRoot(this) as DrawingScene)?.Application is IDrawingMotionPolicyHost app)
            { app.DrawingAnimationsEnabled = !app.DrawingAnimationsEnabled; motion.Content = app.DrawingAnimationsEnabled ? "应用动效已开启，点击关闭" : "应用动效已关闭，点击开启"; }
            else if (DrawingTree.GetVisualRoot(this) is DrawingScene scene)
            { scene.AnimationsEnabled = !scene.AnimationsEnabled; motion.Content = scene.AnimationsEnabled ? "场景动效已开启，点击关闭" : "场景动效已关闭，点击开启"; }
        };
        Children.Add(motion);
        Label("全局关闭同时作用于已有自绘动画；重新开启遵守系统减少动态效果的偏好。");
    }

    private sealed class SelectionModel : BindableObject
    {
        private object? _selected;
        public object? Selected { get => _selected; set => SetProperty(ref _selected, value); }
    }
}
