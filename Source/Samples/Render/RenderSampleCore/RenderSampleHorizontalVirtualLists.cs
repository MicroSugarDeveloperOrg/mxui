using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleHorizontalVirtualLists : DrawingStack
{
    private const int LargeCount = 10_000;
    private readonly DrawingVirtualizingItemsControl _items = new()
    {
        ContainerRecycleLimit = 24,
        ItemTemplate = new DrawingRecyclingDataTemplate(
            item => new DrawingButton { Content = "卡片 " + item, Width = 64, Height = 38 },
            static (root, item) => ((DrawingButton)root).Content = "卡片 " + item,
            static root => ((DrawingButton)root).Content = null)
    };
    private readonly DrawingListBox _list = new()
    {
        AutomationName = "横向选项列表",
        Width = 560,
        Height = 68,
        HorizontalAlignment = HorizontalAlignment.Left,
        ItemExtent = 80,
        ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel { Orientation = Orientation.Horizontal }),
        ItemTemplate = new DrawingDataTemplate(item => new DrawingTextBlock { Text = item?.ToString() ?? "", Width = 72, Height = 28 })
    };
    private readonly DrawingScrollViewer _viewport;
    private readonly DrawingTextBlock _status = new() { Wrapping = Rendering.TextLayoutWrapping.Wrap };
    private DrawingVirtualizingStackPanel? _panel;
    private string _source = "A";

    public RenderSampleHorizontalVirtualLists()
    {
        Spacing = 8;
        Children.Add(new DrawingTextBlock { Text = "横向虚拟列表", FontSize = 20 });
        _items.ItemsPanel = new DrawingItemsPanelTemplate(() =>
            _panel = new DrawingVirtualizingStackPanel { Orientation = Orientation.Horizontal });
        _viewport = new DrawingScrollViewer
        {
            AutomationName = "横向虚拟卡片视口", Width = 560, Height = 60, Focusable = true,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            ItemExtent = 64, Items = _items
        };
        _viewport.ScrollChanged += (_, _) => UpdateStatus();
        DrawingScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Auto);
        _list.SelectionChanged += (_, _) => UpdateStatus();
        SetSource("A", LargeCount);
        Children.Add(_viewport);
        Children.Add(_list);
        Children.Add(_status);
        var actions = new DrawingSpace { Spacing = 8, Wrap = true };
        void Add(string name, Action action) =>
            actions.Children.Add(new DrawingButton { Content = name, Command = new Command(action) });
        Add("定位虚拟卡片", () => _viewport.ScrollTo(200000.5, 0));
        Add("定位横向长程", () =>
        {
            _viewport.ScrollTo(749_500.25, 0);
            (_list.Scroll as DrawingScrollViewer)?.ScrollTo(749_500.25, 0);
        });
        Add("切换虚拟列表 RTL", () =>
        {
            var direction = _viewport.FlowDirection == DrawingFlowDirection.RightToLeft
                ? DrawingFlowDirection.LeftToRight : DrawingFlowDirection.RightToLeft;
            _viewport.FlowDirection = _list.FlowDirection = direction;
        });
        Add("切换虚拟栈方向", () =>
        {
            if (_panel is not { } panel) return;
            var horizontal = panel.Orientation == Orientation.Horizontal;
            _viewport.VerticalScrollBarVisibility = horizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            panel.Orientation = horizontal ? Orientation.Vertical : Orientation.Horizontal;
        });
        Add("缩短虚拟数据", () => SetSource("B", 80));
        Add("载入超大横向数据", () => SetSource("C", 20_000));
        Add("恢复横向数据", () => SetSource("D", LargeCount));
        Add("读取横向实现窗口", UpdateStatus);
        Children.Add(actions);
        UpdateStatus();
    }

    private void SetSource(string label, int count)
    {
        _source = label;
        _items.ItemsSource = Enumerable.Range(0, count).Select(index => label + index).ToArray();
        _list.ItemsSource = Enumerable.Range(0, count).Select(index => "选项 " + label + index).ToArray();
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        if (IsDisposed) return;
        var listScroll = _list.Scroll as DrawingScrollViewer;
        var listItems = listScroll?.Items;
        _status.Text = FormattableString.Invariant(
            $"数据={_source}，卡片 X={_viewport.HorizontalOffset:0.##}，卡片索引={_items.RealizationStart}，卡片数={_items.ItemContainers.Count}，选中={_list.SelectedIndex}，选项数={listItems?.ItemContainers.Count ?? 0}，选项 X={listScroll?.HorizontalOffset ?? 0:0.##}");
    }
}
