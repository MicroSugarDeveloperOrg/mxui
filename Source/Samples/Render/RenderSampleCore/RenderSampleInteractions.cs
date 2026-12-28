using System.Collections;
using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>One shared page, resources and behavior for every native/Skia entry.</summary>
public sealed class RenderSampleInteractions : DrawingUserControl
{
    private DrawingGestureRecognizer? _gestures;
    public RenderSampleInteractions()
    {
        var root = new DrawingStack { Spacing = 12 }; Children.Add(root);
        void Label(string text) => root.Children.Add(new DrawingTextBlock { Text = text, Wrapping = Rendering.TextLayoutWrapping.Wrap });
        DrawingButton Button(string label, Action action)
        { var button = new DrawingButton { Content = label, Height = 38 }; button.Click += (_, _) => action(); return button; }
        Label("密码 / 连续编辑撤销：密码不提供复制、剪切或撤销明文；普通输入开启分组合并。");
        var password = new DrawingTextBox { IsPassword = true, Text = "Mxui-password", Height = 40, AutomationName = "Password" };
        root.Children.Add(password);
        root.Children.Add(new DrawingButton { Content = "切换密码显示（失焦后隐藏）", Height = 38,
            Focusable = false, Command = password.TogglePasswordVisibilityCommand });
        var edit = new DrawingTextBox { UndoGroupingEnabled = true, Placeholder = "连续输入，然后 Undo；触摸选区可拖动手柄", Height = 48 }; root.Children.Add(edit);
        root.Children.Add(Button("Undo / 撤销一组输入", () => edit.Undo()));
        root.Children.Add(Button("Redo / 重做", () => edit.Redo()));
        Label("惯性与嵌套滚动：触摸先滚内部，到边界后交给外部；滚轮遵循相同的未处理冒泡规则。");
        var outerContent = new DrawingStack { Spacing = 12 };
        var innerContent = new DrawingStack { Spacing = 4 };
        for (var i = 0; i < 15; i++)
        {
            var index = i; var button = Button("Inner row " + index, () => { });
            button.Margin = new Thickness(6); innerContent.Children.Add(button);
        }
        var inner = new DrawingScrollViewer { Height = 120, Content = innerContent }; outerContent.Children.Add(inner);
        for (var i = 0; i < 10; i++) outerContent.Children.Add(new DrawingTextBlock { Text = "Outer row " + i, Height = 32 });
        var outer = new DrawingScrollViewer { Height = 220, Content = outerContent }; root.Children.Add(outer);
        root.Children.Add(Button("切换惯性", () => { outer.IsInertiaEnabled = inner.IsInertiaEnabled = !outer.IsInertiaEnabled; }));
        var gestureStatus = new DrawingTextBlock { Text = "多指：拖动 / 捏合 / 旋转（无多指输入的平台不模拟）", Height = 40 }; root.Children.Add(gestureStatus);
        var area = new DrawingPanel { Height = 100, Background = new SolidColorBrush(Color.FromArgb(255, 35, 90, 135)) }; root.Children.Add(area);
        _gestures = new DrawingGestureRecognizer(area); _gestures.Gesture += (_, e) =>
        { e.Handled = true; gestureStatus.Text = $"{e.Phase} · contacts={e.Contacts} · Δ={e.Translation.X:0},{e.Translation.Y:0} · scale={e.Scale:0.00} · rotation={e.Rotation:0.00}"; };
        Label("二维 / 横向 / Wrap 虚拟化：100,000 项，仅实现可见行列；方向键按空间位置导航。");
        var spatialFactories = 0; var estimatedFactories = 0;
        var spatial = new DrawingSpatialItemsControl { ItemsSource = Enumerable.Range(0, 100000).ToArray(), Layout = DrawingSpatialLayout.UniformGrid, Columns = 100, ItemWidth = 120, ItemHeight = 48,
            ContainerRecycleLimit = 128,
            RealizationDiagnostics = new(),
            ItemTemplate = new DrawingRecyclingDataTemplate(item => { spatialFactories++; return new DrawingButton { Content = "Cell " + item, Height = 34, Margin = new Thickness(6) }; },
                static (root, item) => ((DrawingButton)root).Content = "Cell " + item,
                static root => ((DrawingButton)root).Content = "") };
        var viewport = new DrawingScrollViewer { Height = 180, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = spatial }; root.Children.Add(viewport);
        foreach (var layout in new[] { DrawingSpatialLayout.UniformGrid, DrawingSpatialLayout.Horizontal, DrawingSpatialLayout.Wrap })
        { var selected = layout; root.Children.Add(Button("Layout: " + selected, () => {
            spatial.Layout = selected; viewport.ScrollTo(0, 0); })); }
        root.Children.Add(Button("跳到远端单元格 50500", () => { spatial.FocusItem(50500); }));
        var estimated = new DrawingVirtualizingItemsControl { AutoEstimateItemExtent = true, ItemsSource = Enumerable.Range(0, 10000).ToArray(),
            ContainerRecycleLimit = 32, RealizationDiagnostics = new(),
            ItemTemplate = new DrawingRecyclingDataTemplate(item => { estimatedFactories++; return new DrawingTextBlock { Text = "Measured row " + item, Height = (int)item! % 3 == 0 ? 54 : 30 }; },
                static (element, item) => { var text = (DrawingTextBlock)element; text.Text = "Measured row " + item; text.Height = (int)item! % 3 == 0 ? 54 : 30; },
                static element => ((DrawingTextBlock)element).Text = "") };
        root.Children.Add(new DrawingScrollViewer { Height = 120, ItemExtent = 32, Items = estimated });
        var work = new DrawingTextBlock { Text = "滚动后点击读取统计；不在每个滚轮事件中刷新诊断 UI。", Wrapping = Rendering.TextLayoutWrapping.Wrap };
        root.Children.Add(Button("读取虚拟化工作量", () => {
            static string Describe(DrawingItemsControl items) { var d = items.RealizationDiagnostics!;
                return $"live={items.ItemContainers.Count}, pool={items.RecycledContainerCount}, create={d.CreatedContainers}, reuse={d.ReusedContainers}, retain={d.RetainedContainers}, attach/detach={d.AttachedContainers}/{d.DetachedContainers}"; }
            work.Text = $"{spatial.Layout}: {Describe(spatial)}, factory={spatialFactories}; auto-height: {Describe(estimated)}, factory={estimatedFactories}";
        }));
        root.Children.Add(Button("重置虚拟化工作量统计", () => {
            spatial.RealizationDiagnostics!.Reset(); estimated.RealizationDiagnostics!.Reset(); spatialFactories = estimatedFactories = 0;
            work.Text = "计数已重置（不清空复用池）；滚动或切换布局后重新读取。";
        }));
        root.Children.Add(work);
        Label("Tree：Ctrl / Shift 多选；鼠标拖到行中央成为子项，拖到边缘成为同级；Lazy 节点使用公开加载契约，本例立即返回，无人工延时。");
        var a = new DrawingTreeViewItem { Header = "Folder A", IsExpanded = true }; var b = new DrawingTreeViewItem { Header = "Folder B", IsExpanded = true };
        for (var i = 0; i < 4; i++) a.Items.Add(new DrawingTreeViewItem { Header = "Item " + i });
        var lazy = new DrawingTreeViewItem { Header = "Lazy children" };
        var tree = new DrawingTreeView { Height = 240, SelectionMode = SelectionMode.Multiple, IsReorderEnabled = true, HasUnloadedChildren = item => ReferenceEquals(item, lazy),
            LoadChildrenAsync = (item, _) => Task.FromResult<IEnumerable?>(new[] { "Loaded A", "Loaded B" }) };
        tree.Items.Add(a); tree.Items.Add(b); tree.Items.Add(lazy); root.Children.Add(tree);
        var selection = new DrawingTextBlock(); root.Children.Add(selection);
        tree.SelectionChanged += (_, _) => selection.Text = "Selected=" + tree.SelectedItems.Count;
        Label("Tabs：标签头滚轮滚动、× / Ctrl+W 关闭、鼠标拖动重排；关闭后可使用“新增”继续测试。");
        var tabSource = new ObservableCollection<DrawingTabItem>(); var serial = 0;
        void AddTab() { var tab = new DrawingTabItem { Header = "Tab " + ++serial, Content = "Page " + serial }; tabSource.Add(tab); }
        for (var i = 0; i < 12; i++) AddTab();
        var tabs = new DrawingTabControl { Height = 140, IsTabCloseEnabled = true, IsTabReorderEnabled = true, ItemsSource = tabSource }; root.Children.Add(tabs);
        root.Children.Add(Button("新增标签页", AddTab));
        Label("Navigation：页面工厂 + Back / Forward；A 保留实例，B 离开即释放；缓存上限 2。");
        var navigation = new DrawingNavigationView { AutomationName = "路由导航", HasNavigationBar = true, Height = 146, CacheLimit = 2 };
        var created = 0;
        DrawingStack Page(string route, object? parameter)
        {
            var page = new DrawingStack { Spacing = 4 };
            DrawingNavigationView.SetHeader(page, "路由 " + route);
            page.Children.Add(new DrawingTextBlock { Text = $"Page {route} · instance {++created} · parameter={parameter}", FontSize = 18 });
            page.Children.Add(new DrawingTextBox { AutomationName = "路由 " + route + " 内容", Height = 34 });
            return page;
        }
        navigation.Register("A", parameter => Page("A", parameter), DrawingPageCacheMode.Retain);
        navigation.Register("B", parameter => Page("B", parameter));
        root.Children.Add(navigation); navigation.Navigate("A", 0);
        root.Children.Add(Button("Navigate A", () => navigation.Navigate("A", created)));
        root.Children.Add(Button("Navigate B", () => navigation.Navigate("B", created)));
        root.Children.Add(Button("Back", () => navigation.GoBack())); root.Children.Add(Button("Forward", () => navigation.GoForward()));
        root.Children.Add(Button("清空历史", navigation.ClearHistory));
    }
}
