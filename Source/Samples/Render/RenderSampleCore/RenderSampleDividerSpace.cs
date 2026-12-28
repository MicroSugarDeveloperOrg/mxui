using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleDividerSpace : DrawingStack
{
    public DividerSpaceExampleModel Model { get; } = new();
    public DrawingDivider BoundDivider { get; }
    public DrawingSpace BoundSpace { get; }
    public RenderSampleDividerSpace()
    {
        Spacing = 12; DataContext = Model;
        void Text(string value) => Children.Add(new DrawingTextBlock { Text = value, Wrapping = TextLayoutWrapping.Wrap });
        Text("Divider 分割线与 Space 间距：使用 ViewModel 的属性、集合和命令组织内容。");
        var actions = new DrawingSpace { Wrap = true };
        actions.Children.Add(new DrawingButton { Content = "修改标题", Command = Model.Rename, Height = 32, Width = 110 });
        actions.Children.Add(new DrawingButton { Content = "切换间距", Command = Model.CycleSize, Height = 32, Width = 110 });
        actions.Children.Add(new DrawingButton { Content = "追加操作", Command = Model.Add, Height = 32, Width = 110 });
        actions.Children.Add(new DrawingButton { Content = "移除操作", Command = Model.Remove, Height = 32, Width = 110 });
        Children.Add(actions);
        BoundDivider = new DrawingDivider { Size = DrawingSpacingSize.Small };
        BoundDivider.SetBinding(DrawingDivider.ContentProperty, new TypedBinding<DividerSpaceExampleModel, object?>(Model, static model => model.Title, nameof(DividerSpaceExampleModel.Title)));
        Children.Add(BoundDivider);
        Text("实线、虚线、点线；标题可居中或按逻辑方向放在起始、末端。");
        Children.Add(new DrawingDivider { Content = "起始标题", TitlePlacement = DividerTitlePlacement.Start, Size = DrawingSpacingSize.Small });
        Children.Add(new DrawingDivider { Content = "普通文字 / 虚线", IsPlain = true, Variant = DividerVariant.Dashed, Size = DrawingSpacingSize.Small });
        Children.Add(new DrawingDivider { Content = "末端标题 / 点线", TitlePlacement = DividerTitlePlacement.End, Variant = DividerVariant.Dotted, Size = DrawingSpacingSize.Small });
        Children.Add(new DrawingDivider { Size = DrawingSpacingSize.Small });
        var inline = new DrawingSpace { Spacing = 0 };
        inline.Children.Add(new DrawingTextBlock { Text = "查看" });
        inline.Children.Add(new DrawingDivider { Orientation = Orientation.Vertical });
        inline.Children.Add(new DrawingTextBlock { Text = "编辑" });
        inline.Children.Add(new DrawingDivider { Orientation = Orientation.Vertical, Variant = DividerVariant.Dotted });
        inline.Children.Add(new DrawingTextBlock { Text = "更多" });
        Children.Add(inline);
        Children.Add(new DrawingDivider { Content = "Space 大小预设：8 / 16 / 24", Size = DrawingSpacingSize.Small });
        foreach (var size in new[] { DrawingSpacingSize.Small, DrawingSpacingSize.Medium, DrawingSpacingSize.Large })
        {
            var row = new DrawingSpace { Size = size };
            row.Children.Add(new DrawingTextBlock { Text = size.ToString(), Width = 80 });
            for (var i = 0; i < 3; i++) row.Children.Add(new DrawingButton { Content = "操作 " + (i + 1), Width = 100, Height = 32 });
            Children.Add(row);
        }
        Children.Add(new DrawingDivider { Content = "横向换行 / 自定义行列间距", Size = DrawingSpacingSize.Small });
        var wrapped = new DrawingSpace { Wrap = true, ColumnSpacing = 12, RowSpacing = 16 };
        for (var i = 0; i < 12; i++) wrapped.Children.Add(new DrawingButton { Content = "条目 " + (i + 1), Width = 120, Height = 32 });
        Children.Add(wrapped);
        Children.Add(new DrawingDivider { Content = "对齐：Start / Center / End / Baseline", Size = DrawingSpacingSize.Small });
        var alignments = new DrawingSpace { ColumnSpacing = 30, Wrap = true };
        foreach (var alignment in new[] { SpaceAlignment.Start, SpaceAlignment.Center, SpaceAlignment.End, SpaceAlignment.Baseline })
        {
            var row = new DrawingSpace { Alignment = alignment };
            row.Children.Add(new DrawingTextBlock { Text = "Aa", FontSize = 28 });
            row.Children.Add(new DrawingTextBlock { Text = alignment.ToString(), FontSize = 14 });
            alignments.Children.Add(row);
        }
        Children.Add(alignments);
        Children.Add(new DrawingDivider { Content = "ItemsSource / 分隔符 / MVVM 命令模板", Size = DrawingSpacingSize.Small });
        BoundSpace = new DrawingSpace { Wrap = true, SeparatorTemplate = new DrawingDataTemplate(_ => new DrawingDivider { Orientation = Orientation.Vertical, Margin = Thickness.Zero }),
            ItemTemplate = new DrawingDataTemplate(data =>
            {
                var item = (DividerSpaceExampleItem)data!;
                var button = new DrawingButton { Command = item.Open, Height = 32, Width = 150 };
                button.SetBinding(DrawingButton.ContentProperty, new TypedBinding<DividerSpaceExampleItem, object?>(item, static value => value.Title, nameof(DividerSpaceExampleItem.Title)));
                return button;
            }) };
        BoundSpace.SetBinding(DrawingItemsControl.ItemsSourceProperty, new TypedBinding<DividerSpaceExampleModel, IEnumerable?>(Model, static model => model.Items, nameof(DividerSpaceExampleModel.Items)));
        BoundSpace.SetBinding(DrawingSpace.SizeProperty, new TypedBinding<DividerSpaceExampleModel, DrawingSpacingSize>(Model, static model => model.Size, nameof(DividerSpaceExampleModel.Size)));
        Children.Add(BoundSpace);
        Children.Add(new DrawingDivider { Content = "纵向排列 / 拉伸", Size = DrawingSpacingSize.Small });
        var vertical = new DrawingSpace { Orientation = Orientation.Vertical, Alignment = SpaceAlignment.Stretch, RowSpacing = 8, HorizontalAlignment = HorizontalAlignment.Stretch };
        vertical.Children.Add(new DrawingButton { Content = "纵向内容 A", Height = 32 });
        vertical.Children.Add(new DrawingButton { Content = "纵向内容 B", Height = 32 });
        Children.Add(vertical);
    }
}

public sealed class DividerSpaceExampleItem : INotifyPropertyChanged
{
    private string _title;
    public DividerSpaceExampleItem(string title) { _title = title; Open = new(() => Title = Title.StartsWith("已查看", StringComparison.Ordinal) ? "操作已恢复" : "已查看 " + Title); }
    public string Title { get => _title; set { if (_title == value) return; _title = value; PropertyChanged?.Invoke(this, new(nameof(Title))); } }
    public Command Open { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class DividerSpaceExampleModel : INotifyPropertyChanged
{
    public ObservableCollection<DividerSpaceExampleItem> Items { get; } = new() { new("查看记录"), new("编辑资料"), new("更多操作") };
    private string _title = "绑定的分割线标题";
    private DrawingSpacingSize _size;
    public string Title { get => _title; set { if (_title == value) return; _title = value; PropertyChanged?.Invoke(this, new(nameof(Title))); } }
    public DrawingSpacingSize Size { get => _size; set { if (_size == value) return; _size = value; PropertyChanged?.Invoke(this, new(nameof(Size))); } }
    public Command Rename { get; }
    public Command CycleSize { get; }
    public Command Add { get; }
    public Command Remove { get; }
    public DividerSpaceExampleModel()
    {
        Rename = new(() => Title = Title == "绑定的分割线标题" ? "标题已通过 ViewModel 更新" : "绑定的分割线标题");
        CycleSize = new(() => Size = (DrawingSpacingSize)(((int)Size + 1) % 3));
        Add = new(() => Items.Add(new("新增操作 " + (Items.Count + 1))));
        Remove = new(() => Items.RemoveAt(Items.Count - 1), () => Items.Count > 0);
        Items.CollectionChanged += (_, _) => Remove.RaiseCanExecuteChanged();
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
