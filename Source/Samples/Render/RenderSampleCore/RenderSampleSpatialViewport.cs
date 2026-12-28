using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

public sealed class RenderSampleSpatialViewport : DrawingStack
{
    private const int LargeCount = 50_000;
    private readonly DrawingSpatialItemsControl _items = new()
    {
        Layout = DrawingSpatialLayout.UniformGrid,
        Columns = 96,
        ItemWidth = 96,
        ItemHeight = 36,
        ContainerRecycleLimit = 96,
        ItemTemplate = new DrawingRecyclingDataTemplate(
            item => new DrawingButton { Content = item, Height = 28, Margin = new Thickness(3) },
            static (element, item) => ((DrawingButton)element).Content = item,
            static element => ((DrawingButton)element).Content = null)
    };
    private readonly DrawingScrollViewer _viewport;
    private readonly DrawingTextBlock _status = new() { Wrapping = Rendering.TextLayoutWrapping.Wrap };
    private int _fullCount = LargeCount;
    private bool _shortSource;

    public RenderSampleSpatialViewport()
    {
        Spacing = 8;
        Children.Add(new DrawingTextBlock { Text = "空间虚拟布局", FontSize = 20 });
        _viewport = new DrawingScrollViewer
        {
            AutomationName = "空间虚拟视口", Content = _items, Height = 196, MaxWidth = 912,
            Focusable = true, HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Children.Add(_viewport);

        var actions = new DrawingWrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        void Add(string name, Action action) =>
            actions.Children.Add(new DrawingButton { Content = name, Width = 154, Command = new Command(action) });

        Add("切换网格与 Wrap", () =>
        {
            _items.Layout = _items.Layout == DrawingSpatialLayout.Wrap ? DrawingSpatialLayout.UniformGrid : DrawingSpatialLayout.Wrap;
        });
        Add("横向空间布局", () => _items.Layout = DrawingSpatialLayout.Horizontal);
        Add("纵向空间布局", () => _items.Layout = DrawingSpatialLayout.Vertical);
        Add("切换空间数据规模", () =>
        {
            _fullCount = _fullCount == LargeCount ? 10_000 : LargeCount;
            SetSource(false);
        });
        Add("切换空间 RTL", () =>
        {
            _viewport.FlowDirection = _viewport.FlowDirection == DrawingFlowDirection.RightToLeft
                ? DrawingFlowDirection.LeftToRight : DrawingFlowDirection.RightToLeft;
        });
        Add("设置空间滚动位置", () => _viewport.ScrollTo(4200.5, 8300.5));
        Add("定位长程位置", () => _viewport.ScrollTo(749_000.25, 749_800.5));
        Add("定位空间末项", () => _items.FocusItem(_shortSource ? 79 : _fullCount - 1));
        Add("替换空间数据源", () => SetSource(!_shortSource));
        Add("读取空间视口", UpdateStatus);
        Children.Add(actions);
        Children.Add(_status);
        SetSource(false);
    }

    private void SetSource(bool shortSource)
    {
        _shortSource = shortSource;
        var label = shortSource ? "B" : "A";
        _items.ItemsSource = Enumerable.Range(0, shortSource ? 80 : _fullCount)
            .Select(index => label + index).ToArray();
        _status.Text = shortSource ? "数据 B · 80 项" : FormattableString.Invariant($"数据 A · {_fullCount:N0} 项");
    }

    private void UpdateStatus()
    {
        var indexes = _items.RealizationIndexes;
        _status.Text = FormattableString.Invariant(
            $"空间 {_items.Layout} · X={_viewport.HorizontalOffset:0.##} Y={_viewport.VerticalOffset:0.##} · 窗口={_items.Viewport.Width:0.##}×{_items.Viewport.Height:0.##} · 范围={_items.Extent.Width:0.##}×{_items.Extent.Height:0.##} · 当前={_items.CurrentIndex} · 首项={(indexes.Count == 0 ? -1 : indexes[0])} · 实现={indexes.Count}");
    }
}
