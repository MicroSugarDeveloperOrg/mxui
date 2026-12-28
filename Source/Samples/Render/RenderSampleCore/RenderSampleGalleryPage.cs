using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Component-based examples use the default lookless Ant Design theme.</summary>
public partial class RenderSampleGalleryPage
{
    public static DrawingElement CreateEffectsExample() => new MicroSugar.Mxui.SampleEffects.EffectsSample();
    // Page 39 moved out of RenderSample. Keep existing page IDs stable.
    public static int PageId(int index) => index < 39 ? index : index + 1;
    public static int IndexOfPage(int id) => id < 39 ? id : id - 1;
    public static readonly string[] Categories =
    [
        "组件总览", "通用 / Button 按钮", "通用 / Typography 排版", "数据录入 / Input 输入框",
        "数据录入 / Checkbox 多选框", "数据录入 / Radio 单选框", "数据展示 / ListBox 列表",
        "数据展示 / Image 图片", "布局 / Grid 与 Stack", "扩展 / 主题与内容对齐",
        "扩展 / AccessKey 助记符", "高级 / DataTemplate", "高级 / ItemsPanel",
        "高级 / XAML 与 CSS", "高级 / Transitions", "高级 / 控件主题与资源",
        "数据录入 / Select 选择器", "数据展示 / Collapse 折叠面板", "数据录入 / Slider 滑动输入条",
        "反馈 / Progress 进度条", "数据展示 / Tabs 标签页",
        "布局 / Decorator", "扩展 / Adorner 装饰层", "反馈 / Flyout 弹出内容", "反馈 / ToolTip 提示", "数据展示 / Tree 树", "高级 / Composition 合成", "导航 / Menu 菜单", "命令 / KeyBinding、ToolBar 与 SplitButton",
        "数据录入 / Switch 开关", "交互 / ToggleButton、RepeatButton、Thumb、ScrollBar", "数据录入 / InputNumber 数字输入",
        "数据展示 / Calendar 日历", "数据录入 / DatePicker 日期选择", "数据录入 / TimePicker 时间选择", "布局 / Dock、Wrap、UniformGrid、Viewbox", "数据展示 / DataGrid 表格", "布局 / ScrollViewer 滚动容器", "数据录入 / TreeSelect 与 Cascader", "导航 / Pagination 分页", "图形 / Shape 与 Geometry", "高级 / Composition 页面切换", "导航 / TransitionContentControl"
        , "数据录入 / 表单校验", "高级 / 平台服务", "交互 / 密码、手势与导航", "图形 / 色板与图片导出", "高级 / 独立功能 Presenter", "主题 / 主色算法与第三方扩展", "反馈 / Drawer、Notification 与 Overlay MessageBox", "图形 / Canvas 画布", "数据展示 / Badge 徽标与 Ribbon", "反馈 / Message 全局提示", "数据录入 / Segmented 分段控制器", "装饰 / BorderBeam 边框流光", "导航 / Steps 步骤条", "数据展示 / Timeline 时间轴", "布局 / Divider 分割线与 Space 间距", "容器 / HeaderContentControl 卡片", "数据展示 / Carousel 走马灯", "导航 / Dropdown 下拉菜单与 SplitButton", "数据录入 / ColorPicker 颜色选择"
        , "数据展示 / Tag 标签", "数据录入 / MultiSelect 多选与标签输入"
        , "反馈 / Skeleton 骨架屏", "反馈 / Spin 加载动画"
        , "数据展示 / Avatar 头像框"
        , "图形 / Effect 阴影、模糊与组合效果"
        , "交互 / Cursor 鼠标指针", "窗口 / 异形桌面挂件", "窗口 / 统一标题栏", "业务 / 订单查询与编辑", "数据录入 / SoftKeyboard 自绘中文软键盘", "数据录入 / Mobile Form 移动端表单"
    ];
    public double PageHeight { get; private set; } = 760;
    public double MinimumPageWidth { get; private set; }
    public RenderSampleGalleryPage(string heading, IDrawingElement example)
        => InitializePage(heading).Children.Add(example);

    private DrawingStack InitializePage(string heading)
    {
        InitializeModule();
        PageHeading.Text = heading;
        PageDescription.Text = "按 Ant Design 组件总览的分组组织；只展示 Mxui 已实现的能力。";
        var examples = new DrawingStack { Spacing = 12 };
        Examples.Child = examples;
        return examples;
    }

    public RenderSampleGalleryPage(int category, Action<int> navigate) : this(category, navigate, null) { }
    public RenderSampleGalleryPage(int category, Action<int> navigate, BusinessWorkflowModel? workflow)
        : this(category, navigate, workflow, null) { }

    public RenderSampleGalleryPage(int category, Action<int> navigate, BusinessWorkflowModel? workflow, MobileFormModel? mobileForm)
    {
        var examples = InitializePage(Categories[IndexOfPage(category)]);
        void Add(IDrawingElement element) => examples.Children.Add(element);
        DrawingButton Button(string caption, string? style = null)
        {
            var button = new DrawingButton { Content = caption, Height = 44 };
            if (style is not null) button.StyleClasses.Add(style);
            button.Click += (_, _) => PageStatus.Text = "Clicked: " + caption;
            return button;
        }
        switch (category)
        {
            case 74:
                Add(mobileForm is null ? new RenderSampleMobileForm() : new RenderSampleMobileForm(mobileForm));
                PageDescription.Text = "调整可用宽度，检查输入值、焦点与提交状态。";
                PageStatus.IsVisible = false;
                break;
            case 73: Add(new RenderSampleSoftKeyboard()); PageHeight = 1100; break;
            case 72: Add(new RenderSampleBusinessWorkflow(workflow)); break;
            case 71: Add(new Views.Pages.RenderSampleTitleBars()); break;
            case 69: Add(new Views.Pages.RenderSampleCursors()); PageHeight = 1100; break;
            case 70: Add(new Views.Pages.RenderSampleWidgets()); PageHeight = 900; break;
            case 68: Add(new MicroSugar.Mxui.SampleEffects.EffectsSample()); PageHeight = 3000; break;
            case 67: Add(new RenderSampleAvatars()); PageHeight = 1100; break;
            case 66: Add(new RenderSampleSpins()); PageHeight = 1250; break;
            case 65: Add(new RenderSampleSkeletons()); PageHeight = 1800; break;
            case 64: Add(new RenderSampleMultiSelects()); PageHeight = 1900; break;
            case 63: Add(new RenderSampleTags()); PageHeight = 1100; break;
            case 62: Add(new RenderSampleColorPickers()); PageHeight = 1400; break;
            case 61: Add(new RenderSampleAntDropdowns()); PageHeight = 1100; break;
            case 59: Add(new RenderSampleHeaderContent()); PageHeight = 1400; break;
            case 60: Add(new RenderSampleCarousel()); PageHeight = 1400; break;
            case 58: Add(new RenderSampleDividerSpace()); PageHeight = 1500; break;
            case 57: Add(new RenderSampleTimeline()); PageHeight = 1400; break;
            case 56: Add(new RenderSampleSteps()); PageHeight = 1200; break;
            case 55: Add(new RenderSampleBorderBeam()); PageHeight = 1000; MinimumPageWidth = 980; break;
            case 54: Add(new RenderSampleSegmented()); PageHeight = 1000; break;
            case 53: Add(new RenderSampleMessages()); break;
            case 52: Add(new RenderSampleBadges()); PageHeight = 1050; break;
            case 51: Add(new RenderSampleCanvases()); PageHeight = 1280; break;
            case 50: Add(new RenderSampleOverlays()); break;
            case 49: Add(new RenderSampleAlgorithmThemes()); PageHeight = 950; break;
            case 48: Add(new RenderSampleFunctionalParts()); PageHeight = 1100; break;
            case 47: Add(new RenderSampleImageExport()); PageHeight = 1250; break;
            case 46: Add(new RenderSampleInteractions()); PageHeight = 3600; break;
            case 44: Add(new RenderSampleValidation()); PageDescription.Text = "所有平台共用同一表单；校验与绑定生命周期统一，不依赖运行时反射。"; break;
            case 45: Add(new RenderSamplePlatformServices()); PageHeight = 1000; break;
            case 43: Add(new RenderSampleTransitionContent()); PageHeight = 900;
                PageDescription.Text = "替换 Content 即可平滑切页；所有平台复用同一个共享控件与页面。"; break;
            case 42: Add(new RenderSamplePageTransitions()); PageHeight = 1120;
                PageDescription.Text = "仿照 WinUI Page transitions，使用所有平台共用的交互 Composition；不是原生矩阵卸载或 ConnectedAnimation。"; break;
            case 41: Add(new RenderSampleShapes()); PageHeight = 1150; break;
            case 40: Add(new RenderSamplePagination()); break;
            case 38: Add(new RenderSampleTreeSelection()); break;
            case 37: Add(new RenderSampleHorizontalVirtualLists()); Add(new RenderSampleScrollViewer()); PageHeight = 1580; break;
            case 36: Add(new RenderSampleDataGrid()); PageHeight = 900; break;
            case 29: Add(new RenderSampleSwitch()); break;
            case 30: Add(new RenderSampleButtonStates()); Add(new RenderSampleInputPrimitives()); PageHeight = 1100; break;
            case 31: Add(new RenderSampleNumericInput()); PageHeight = 2000; break;
            case >= 32 and <= 34: Add(new RenderSampleAntDateTime(category - 32)); break;
            case 35: Add(new RenderSampleLayoutPanels()); PageHeight = 1500; break;
            case 28:
                Add(new RenderSampleCommands());
                break;
            case 0:
                PageDescription.Text = "点击控件进入示例。桌面显示左侧目录；窄屏使用目录、上一项、下一项。未实现的控件不列为可用。";
                var directory = new DrawingVirtualizingItemsControl
                {
                    ItemsPanel = new DrawingItemsPanelTemplate(() => new DrawingVirtualizingStackPanel()),
                    ItemsSource = Enumerable.Range(1, Categories.Length - 1).ToArray(),
                    ItemTemplate = new DrawingDataTemplate(item =>
                    {
                        var selected = (int)item!;
                        var entry = Button(Categories[selected]);
                        // Keep the theme's outer focus/wave ink inside the clipped 56-DIP row.
                        entry.Margin = new Thickness(6);
                        entry.Click += (_, _) => navigate(PageId(selected));
                        return entry;
                    })
                };
                // The directory can grow with the library without constructing every lookless
                // button/template during startup or retaining them for the whole overview page.
                Add(new DrawingScrollViewer { Height = 420, ItemExtent = 56, Overscan = 1, Items = directory });
                break;
            case 1:
                PageDescription.Text = "五类按钮、危险/禁用/加载、尺寸与形状、图标、Ghost 和 Block；加载状态由普通 ViewModel 绑定。";
                Add(new RenderSampleButtons()); PageHeight = 1200;
                break;
            case 2:
                PageDescription.Text = "只读排版支持鼠标拖选、Shift + 方向键和 Ctrl/Cmd + A/C；触屏长按选词，拖动两端手柄调整选区，通过工具栏全选或复制。";
                Add(new RenderSampleRichText(editable: false));
                Add(new DrawingTextBlock { IsSelectable = true, Text = "标题 / Heading", FontSize = 28 });
                Add(new DrawingTextBlock { IsSelectable = true, Text = "正文支持字体入口、自动换行和平台文本布局。窄屏时此段文字会按当前内容宽度重新换行。Hello 中文 café Ω", Wrapping = TextLayoutWrapping.Wrap });
                Add(new DrawingTextBlock { IsSelectable = true, Text = "Centered text", Height = 36, TextAlignment = TextLayoutAlignment.Center });
                Add(new DrawingTextBlock { IsSelectable = true, Text = "שלום 123 (abc)\nمرحبا سلام\nDevanagari: क्षि हिन्दी", Wrapping = TextLayoutWrapping.Wrap });
                Add(new DrawingTextBlock { IsSelectable = true, Text = "Single line with ellipsis when the viewport is too narrow", Trimming = TextLayoutTrimming.CharacterEllipsis, MaxLines = 1 });
                Add(new DrawingTextBox { Text = "只读输入框：选中后复制；矩形 Presenter／18px 手柄／四向 18px 命中间距。", IsReadOnly = true, Height = 44,
                    SelectionHandleSize = 18, SelectionHandleHitTestPadding = new Thickness(18), SelectionHandlePresenter = new RenderSampleSelectionHandlePresenter() });
                Add(new DrawingTextBlock { Text = "鼠标拖选或触屏长按后拖动手柄；只读文字与输入框拖动手柄均显示放大镜，滚动后的取样跟随光标。", Wrapping = TextLayoutWrapping.Wrap });
                Add(new DrawingScrollViewer { Height = 180, Content = new DrawingTextBlock {
                    IsSelectable = true, Wrapping = TextLayoutWrapping.Wrap,
                    Text = string.Join("\n", Enumerable.Range(1, 24).Select(line => $"{line:00} · 只读选区自动滚动 / hello 😀 e\u0301 / שלום مرحبا")) } });
                break;
            case 3:
                PageDescription.Text = "Ant Design Input：尺寸、四种外观、状态、前后缀、清除、计数与密码显隐；下面保留原有富文本和编辑功能演示。";
                Add(new RenderSampleInputs());
                Add(new RenderSampleRichText(editable: true)); PageHeight = 2700;
                var input = new DrawingTextBox { Placeholder = "请输入文字 / Unicode / IME", Height = 44 };
                Add(input);
                Add(new DrawingTextBox
                {
                    AcceptsReturn = true, Wrapping = TextLayoutWrapping.Wrap, Height = 160,
                    Text = "多行编辑：Enter 换行，Shift + 方向键选择。\n上下键保留视觉横坐标；Home / End 按视觉行导航。\nUnicode: 😀 e\u0301 中文\nשלום 123 (abc)\nمرحبا سلام\nक्षि हिन्दी\n\n滚轮和拖选支持垂直滚动。"
                });
                Add(new DrawingTextBox { Text = "只读文本可以选择和复制 / Read-only text", IsReadOnly = true, Height = 44 });
                Add(new DrawingTextBox { Text = "Disabled input", IsEnabled = false, Height = 44 });
                var unicode = Button("载入 Unicode 文字", "primary");
                unicode.Click += (_, _) => { input.Text = "中文 😀 e\u0301 café Ω"; PageStatus.Text = input.Text; }; Add(unicode);
                var undo = Button("Undo"); undo.Click += (_, _) => input.Undo(); Add(undo);
                var redo = Button("Redo"); redo.Click += (_, _) => input.Redo(); Add(redo);
                break;
            case 4:
                var check = new DrawingCheckBox { Content = "Checkbox", Height = 44 };
                check.IsCheckedChanged += (_, _) => PageStatus.Text = "Checked: " + check.IsChecked; Add(check);
                Add(new DrawingCheckBox { Content = "Initially checked", IsChecked = true, Height = 44 });
                Add(new DrawingCheckBox { Content = "Indeterminate", IsThreeState = true, IsChecked = null, Height = 44 });
                Add(new DrawingCheckBox { Content = "Disabled", IsEnabled = false, Height = 44 });
                break;
            case 5:
                Add(new RenderSampleAntRanges(0)); PageHeight = 1250;
                break;
            case 6:
                var list = new DrawingListBox { Height = 280, ItemExtent = 40, AutomationName = "虚拟列表",
                    ItemsSource = Enumerable.Range(1, 2000).Select(index => "Item " + index).ToArray(),
                    ItemEnabledSelector = static item => !Equals(item, "Item 2") };
                list.SelectionChanged += (_, _) => PageStatus.Text = "Selected index: " + list.SelectedIndex; Add(list);
                var last = Button("Select / scroll to last", "primary");
                last.Click += (_, _) => { list.SelectedIndex = 1999; list.ScrollIntoView(1999); }; Add(last);
                Add(new RenderSampleEditableRows(hierarchical: false));
                PageHeight = 980;
                PageDescription.Text = "2,000 条数据按视口虚拟化；点击选择，键盘导航和滚动使用同一控件。";
                break;
            case 7:
                Add(new RenderSampleImages()); PageHeight = 2450;
                Add(new DrawingImageView
                {
                    Source = RenderSampleImageResource.Source,
                    SourceLoader = RenderSampleImageResource.Loader,
                    AlternativeText = "Sample icon",
                    Height = 100,
                    Stretch = ImageStretch.Uniform,
                });
                Add(new DrawingImageView
                {
                    Source = RenderSampleImageResource.Source,
                    SourceLoader = RenderSampleImageResource.Loader,
                    Height = 100,
                    Stretch = ImageStretch.Fill,
                });
                PageDescription.Text = "统一图片源、解码缓存，以及 Uniform / Fill 拉伸。";
                break;
            case 8:
                var grid = new DrawingGrid { ColumnSpacing = 8, Height = 80 };
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1)));
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(2)));
                var left = Button("1*"); var right = Button("2*", "primary"); DrawingGrid.SetColumn(right, 1);
                grid.Children.Add(left); grid.Children.Add(right); Add(grid);
                Add(new DrawingTextBlock { Text = "Grid: 1* + 2*。下方垂直 Stack，间距 12。", Wrapping = TextLayoutWrapping.Wrap });
                Add(Button("Stack item 1")); Add(Button("Stack item 2"));
                break;
            case 9:
                var theme = Button("切换本页 Light / Dark", "primary");
                theme.Click += (_, _) => RequestedThemeVariant = RequestedThemeVariant.Equals(MicroSugar.Mxui.ThemeVariant.Dark)
                    ? MicroSugar.Mxui.ThemeVariant.Light : MicroSugar.Mxui.ThemeVariant.Dark; Add(theme);
                Add(new DrawingButton { Content = "Content: left / top", HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top, Height = 64 });
                Add(new DrawingButton { Content = "Content: center / center", Height = 64 });
                Add(new DrawingButton { Content = "Content: right / bottom", HorizontalContentAlignment = HorizontalAlignment.Right, VerticalContentAlignment = VerticalAlignment.Bottom, Height = 64 });
                break;
            case 27:
                Add(new RenderSampleMenus()); PageHeight = 1400;
                PageDescription.Text = "菜单栏 / 层级数据菜单 / ContextMenu，共享命令快捷键、勾选、键盘与触摸滚动；Native/Skia 共用。";
                break;
            case 26:
                Add(new RenderSampleComposition()); PageHeight = 900;
                PageDescription.Text = "保留绘制、显示动画、坐标跟随与可选 GPU 表面；后端能力按实际报告。";
                break;
            case 25:
                Add(new RenderSampleTreeNodes());
                Add(new RenderSampleEditableRows(hierarchical: true));
                PageHeight = 1270;
                PageDescription.Text = "普通模型与类型化层级模板；展开、选择、键盘和虚拟化复用共享 TreeView。";
                break;
            case >= 21:
                Add(new RenderSampleOverlayTree(category - 21)); PageHeight = category == 25 ? 1000 : 760;
                PageDescription.Text = "场景内装饰 / 浮层 / 虚拟化树；Native 与 Skia 共用同一份 XAML。";
                break;
            case 17:
                Add(new RenderSampleExpanders()); PageHeight = 1040;
                PageDescription.Text = "普通 MVVM 展开状态、键盘和正文焦点交接；标题与正文使用独立交互区域。";
                break;
            case >= 16:
                Add(new RenderSampleValueControls(category - 16));
                PageHeight = category == 18 ? 900 : 760;
                PageDescription.Text = "Lookless 控件、XAML 默认主题与可选 CSS；Native/Skia 共用，页面随宽度调整。";
                break;
            default:
                MinimumPageWidth = 680; PageHeight = 980;
                if (category == 11)
                {
                    Add(new RenderSampleSpatialViewport());
                    PageHeight += 420;
                }
                PageDescription.Text = "保留原有高级示例。宽内容在移动端可横向滚动，纵向滚动查看完整页面；只创建当前示例。";
                Add(category switch
                {
                    10 => new RenderSampleAccessKeys(), 11 => new RenderSampleDataTemplates(),
                    12 => new RenderSampleItemsPanels(), 13 => new RenderSampleStyleCompatibility(),
                    15 => new RenderSampleControlLibrary(),
                    _ => new RenderSampleTransitions()
                });
                break;
        }
    }
}
