using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>The native and Skia entries share these drawing-only scroll/focus examples.</summary>
public partial class RenderSampleScrollViewer
{
    private bool _synchronizing;
    private readonly DrawingStack _content = new() { MinWidth = 900, Spacing = 8 };
    private readonly DrawingVirtualizingItemsControl _items = new();
    private readonly DrawingScrollViewer _nested = new()
    {
        AutomationName = "嵌套滚动视口", Width = 330, Height = 120, HorizontalAlignment = HorizontalAlignment.Left,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Content = new DrawingTextBlock { Text = "嵌套内容", Height = 640 }
    };
    private readonly DrawingTextBox _editor = new() { AutomationName = "滚动内容编辑器", Text = "可编辑内容", Height = 40 };
    private int _contentCase;
    public DrawingButton LastButton { get; }

    public RenderSampleScrollViewer()
    {
        InitializeModule();
        DrawingButton? last = null;
        for (var i = 0; i < 12; i++)
        {
            var button = new DrawingButton { Content = "Scrollable button " + (i + 1), Height = 40, Margin = new Thickness(6) };
            button.Click += (_, _) => UpdateStatus();
            _content.Children.Add(button); last = button;
        }
        LastButton = last!; Ordinary.Content = _content;
        const int horizontalButtonCount = 8, horizontalButtonWidth = 130, horizontalSpacing = 8;
        var horizontalContent = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = horizontalSpacing,
            MinWidth = horizontalButtonCount * horizontalButtonWidth + (horizontalButtonCount - 1) * horizontalSpacing };
        for (var index = 1; index <= horizontalButtonCount; index++)
            horizontalContent.Children.Add(new DrawingButton { Content = "横向按钮 " + index, Width = horizontalButtonWidth, Height = 40 });
        HorizontalOnly.Content = horizontalContent;
        HorizontalOnly.ScrollChanged += (_, _) => UpdateStatus();
        _items.ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel());
        _items.ItemTemplate = new DrawingDataTemplate(item => new DrawingButton { Content = "Item " + item, Height = 36, Margin = new Thickness(6) });
        Virtual.ItemExtent = 48; Virtual.Overscan = 1; Virtual.Items = _items;
        _items.ItemsSource = Enumerable.Range(1, 20_000).ToArray();
        VirtualList.ItemsSource = VerticalOptions(80);
        LoadLongVertical.Click += (_, _) => SetVerticalData(40_000);
        var wrap = false;
        var grouped = false;
        var cardTemplate = _items.ItemTemplate;
        var groupedTemplate = new DrawingDataTemplate(item => item is int index && index % 16 == 1
            ? new DrawingTextBlock { Text = $"虚拟分组 {(index - 1) / 16 + 1}", FontSize = 18 }
            : new DrawingButton { Content = "Item " + item, Height = 36, Margin = new Thickness(6) });
        void SetVirtualLayout(bool useWrap, bool useGroups)
        {
            wrap = useWrap;
            grouped = useGroups;
            Virtual.Width = wrap ? 560 : double.NaN;
            _items.ItemsPanel = wrap
                ? new DrawingItemsPanelTemplate(() => new DrawingVirtualizingWrapPanel { ItemWidth = 105, ItemHeight = 140, Spacing = 5 })
                : new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel());
            Virtual.ItemExtentProvider = grouped ? static index => index % 16 == 0 ? 64 : 48 : null;
            _items.ItemTemplate = grouped ? groupedTemplate : cardTemplate;
            Virtual.ScrollTo(0);
        }
        ToggleVirtualWrap.Click += (_, _) => SetVirtualLayout(!wrap, false);
        ToggleVirtualGroups.Click += (_, _) => SetVirtualLayout(false, !grouped);
        ToggleVirtualSnap.Click += (_, _) => Virtual.SnapInterval = Virtual.SnapInterval.Y == 0 ? new Point(0, 145) : default;
        ShrinkVertical.Click += (_, _) => SetVerticalData(80);
        JumpLongVertical.Click += (_, _) =>
        {
            Virtual.ScrollTo(749_780.25);
            (VirtualList.Scroll as DrawingScrollViewer)?.ScrollTo(749_780.25);
        };
        ToggleVerticalFlow.Click += (_, _) =>
        {
            var direction = Virtual.FlowDirection == DrawingFlowDirection.RightToLeft
                ? DrawingFlowDirection.LeftToRight : DrawingFlowDirection.RightToLeft;
            Virtual.FlowDirection = VirtualList.FlowDirection = direction;
        };
        ReadLongVertical.Click += (_, _) =>
        {
            if (VirtualList.Scroll is not DrawingScrollViewer { Items: { } listItems } listScroll) return;
            LongVerticalStatus.Text = FormattableString.Invariant(
                $"按钮 Y={Virtual.VerticalOffset:0.##}，按钮数={_items.ItemContainers.Count}，选项 Y={listScroll.VerticalOffset:0.##}，选项数={listItems.ItemContainers.Count}，选中={VirtualList.SelectedIndex}");
            LongVerticalStatus.IsVisible = true;
        };
        Ordinary.ScrollChanged += (_, _) => Synchronize();
        _nested.ScrollChanged += (_, _) => UpdateStatus();
        ToggleContent.Click += (_, _) =>
        {
            if (_contentCase == 1) _content.Children.Remove(_nested);
            if (_contentCase == 2) _content.Children.Remove(_editor);
            _contentCase = (_contentCase + 1) % 3;
            if (_contentCase == 1) { _nested.ScrollTo(0); _content.Children.Insert(0, _nested); }
            if (_contentCase == 2) _content.Children.Insert(0, _editor);
            Ordinary.ScrollTo(0, 0);
            UpdateStatus();
        };
        Ordinary.SizeChanged += (_, _) => Synchronize();
        Virtual.ScrollChanged += (_, _) => UpdateStatus();
        HorizontalBar.ValueChanged += (_, _) => { if (!_synchronizing) Ordinary.ScrollTo(HorizontalBar.Value, Ordinary.VerticalOffset); };
        VerticalBar.ValueChanged += (_, _) => { if (!_synchronizing) Ordinary.ScrollTo(Ordinary.HorizontalOffset, VerticalBar.Value); };
        RevealLast.Click += (_, _) => { LastButton.Focus(); Ordinary.BringIntoView(LastButton); UpdateStatus(); };
        Home.Click += (_, _) => Ordinary.ScrollTo(0, 0);
        MoveToOffsets.Click += (_, _) => Ordinary.ScrollTo(170.5, 120.5);
        ToggleDirection.Click += (_, _) =>
        {
            var direction = Ordinary.FlowDirection == DrawingFlowDirection.LeftToRight
                ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight;
            Ordinary.FlowDirection = HorizontalOnly.FlowDirection = direction;
        };
        VirtualLast.Click += (_, _) => Virtual.ScrollTo(Virtual.VerticalOffset > 0 ? 0 : Math.Max(0, Virtual.ExtentHeight - Virtual.ViewportHeight));
    }

    private void SetVerticalData(int count)
    {
        _items.ItemsSource = Enumerable.Range(1, count).ToArray();
        VirtualList.ItemsSource = VerticalOptions(count);
        UpdateStatus();
    }

    private static string[] VerticalOptions(int count) =>
        Enumerable.Range(1, count).Select(index => "纵向选项 " + index).ToArray();

    private void Synchronize()
    {
        if (_synchronizing || IsDisposed) return;
        _synchronizing = true;
        try
        {
            HorizontalBar.Maximum = Math.Max(0, Ordinary.ExtentWidth - Ordinary.ViewportWidth);
            HorizontalBar.ViewportSize = Ordinary.ViewportWidth; HorizontalBar.Value = Ordinary.HorizontalOffset;
            VerticalBar.Maximum = Math.Max(0, Ordinary.ExtentHeight - Ordinary.ViewportHeight);
            VerticalBar.ViewportSize = Ordinary.ViewportHeight; VerticalBar.Value = Ordinary.VerticalOffset;
            UpdateStatus();
        }
        finally { _synchronizing = false; }
    }
    private void UpdateStatus()
    {
        if (IsDisposed) return;
        OrdinaryStatus.Text = $"普通偏移 X={Ordinary.HorizontalOffset:0.#}, Y={Ordinary.VerticalOffset:0.#}；横向偏移 X={HorizontalOnly.HorizontalOffset:0.#}；嵌套偏移 Y={_nested.VerticalOffset:0.#}";
        Status.Text = $"虚拟偏移={Virtual.VerticalOffset:0}；已实现项={_items.ItemContainers.Count}";
    }
}
