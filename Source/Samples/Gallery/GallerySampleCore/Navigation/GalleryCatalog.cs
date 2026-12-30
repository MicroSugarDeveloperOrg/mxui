using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;

namespace MicroSugar.Mxui.GallerySample.Navigation;

/// <summary>组件页的稳定路由键。与控件类型名一致，方便搜索与埋点。</summary>
public static class GalleryPageKeys
{
    /// <summary>总览页的路由键。分组容器才用 <c>#</c> 前缀，页面键不带前缀。</summary>
    public const string Overview = "overview";
    public const string Button = "button";
    public const string Effects = "effects";
    public const string Shaders = "shader-effects";
    public const string Composition = "composition";
    public const string SoundWave = "sound-wave";
    public const string ThinkingOrbs = "thinking-orbs";
    public const string Scanning = "scanning";
    public const string CameraScanning = "camera-scanning";
    public const string CssColors = "css-colors";
    public const string FrozenTable = "frozen-table";
    public const string BindingPaths = "binding-paths";
    public const string DesignVerification = "design-verification";
}

/// <summary>
/// 目录：控件清单（纯数据）+ 导航树 + 页面工厂。
/// antd 的分组方式与卡片标题格式都集中在这里，视图层不再出现任何控件名。
/// 新增一个组件页 = 清单里条目的 <c>isImplemented</c> 打开 + 工厂里加一个 case。
/// </summary>
public static class GalleryCatalog
{
    private static readonly List<GalleryComponentGroup> s_groups = CreateGroups();
    private static readonly Dictionary<string, Func<PageViewModelBase>> s_pages = new(StringComparer.Ordinal);

    public static void Register(string groupKey, GalleryComponent item, Func<PageViewModelBase> createPage,
        Func<PageViewModelBase, DrawingElement> createView)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(createPage);
        ArgumentNullException.ThrowIfNull(createView);
        var index = s_groups.FindIndex(group => group.Key == groupKey);
        if (index < 0) throw new ArgumentException("Unknown gallery group.", nameof(groupKey));
        if (string.IsNullOrEmpty(item.Key) || item.Key.StartsWith('#') || item.Key == GalleryPageKeys.Overview || Find(item.Key) is not null)
            throw new ArgumentException($"Invalid or duplicate gallery key: {item.Key}", nameof(item));

        s_pages.Add(item.Key, () =>
        {
            var page = createPage();
            page.ViewFactory = createView;
            return page;
        });
        var group = s_groups[index];
        s_groups[index] = new GalleryComponentGroup(group.Key, group.Title, [.. group.Items, item]);
    }

    /// <summary>按 antd 的七大分组组织的控件清单。</summary>
    public static IReadOnlyList<GalleryComponentGroup> Groups => s_groups;

    /// <summary>
    /// 导航树：总览固定在最前，其后按分组展开。
    /// <paramref name="filter"/> 非空时按中英文名与说明过滤，空分组自动隐藏。
    /// </summary>
    public static IReadOnlyList<GalleryNavNode> CreateNavigation(string? filter = null)
    {
        var nodes = new List<GalleryNavNode> { new(GalleryPageKeys.Overview, "组件总览") };

        foreach (var group in s_groups)
        {
            var matches = Match(group, filter);
            if (matches.Count == 0) continue;

            var node = new GalleryNavNode(group.Key, group.Title, isGroup: true);
            foreach (var item in matches)
                node.Add(new GalleryNavNode(item.Key, item.Chinese));
            nodes.Add(node);
        }

        return nodes;
    }

    /// <summary>按分组与关键字过滤，供总览页与导航共用。</summary>
    public static IReadOnlyList<GalleryComponentGroup> FilterGroups(string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return s_groups;

        var result = new List<GalleryComponentGroup>();
        foreach (var group in s_groups)
        {
            var matches = Match(group, filter);
            if (matches.Count > 0)
                result.Add(new GalleryComponentGroup(group.Key, group.Title, matches));
        }
        return result;
    }

    /// <summary>页面工厂：Key 命中时返回新的页面 VM（每次导航都新建，避免状态串页）。</summary>
    public static PageViewModelBase? CreatePage(string? key)
    {
        if (string.IsNullOrEmpty(key) || key.StartsWith('#')) return null;

        if (s_pages.TryGetValue(key, out var createPage)) return createPage();
        switch (key)
        {
            case GalleryPageKeys.Overview:
                return new OverviewPageViewModel();
            case GalleryPageKeys.Button:
                return new ButtonPageViewModel();
            case GalleryPageKeys.Shaders:
                return new ShaderEffectsPageViewModel();
            case GalleryPageKeys.Effects:
                return new EffectsPageViewModel();
            case GalleryPageKeys.Composition:
                return new CompositionPageViewModel();
            case GalleryPageKeys.SoundWave:
                return new SoundWavePageViewModel();
            case GalleryPageKeys.ThinkingOrbs:
                return new ThinkingOrbsPageViewModel();
            case GalleryPageKeys.CssColors:
                return new CssColorPageViewModel();
            case GalleryPageKeys.FrozenTable:
                return new FrozenTablePageViewModel();
            case GalleryPageKeys.BindingPaths:
                return new BindingPathsPageViewModel();
            case GalleryPageKeys.DesignVerification: return new DesignVerificationPageViewModel();
            case "popup": return new PopupPageViewModel();
            case "native-host": return new NativeHostPageViewModel();
            case "empty": return new FeedbackPageViewModel(false);
            case "alert": return new FeedbackPageViewModel(true);
            case "result": return new FeedbackPageViewModel("result");
            case "breadcrumb": return new FeedbackPageViewModel("breadcrumb");
            case "drag-preview": return new FeedbackPageViewModel("drag-preview");
            case "business-workflow": return new BusinessWorkflowPageViewModel();
        }

        var component = Find(key);
        return component is null ? null : GallerySamplePages.Category(key) is { } category
            ? new ComponentSamplePageViewModel(component, category) : new PlaceholderPageViewModel(component);
    }

    /// <summary>按路由键查一条控件描述。</summary>
    public static GalleryComponent? Find(string key)
    {
        foreach (var group in s_groups)
            foreach (var item in group.Items)
                if (item.Key == key) return item;
        return null;
    }

    private static List<GalleryComponent> Match(GalleryComponentGroup group, string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return new List<GalleryComponent>(group.Items);

        var text = filter.Trim();
        var matches = new List<GalleryComponent>();
        foreach (var item in group.Items)
        {
            if (item.English.Contains(text, StringComparison.OrdinalIgnoreCase)
                || item.Chinese.Contains(text, StringComparison.OrdinalIgnoreCase)
                || item.Key.Contains(text, StringComparison.OrdinalIgnoreCase)
                || item.Summary.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(item);
            }
        }
        return matches;
    }

    private static List<GalleryComponentGroup> CreateGroups() => new List<GalleryComponentGroup>
    {
        new("#group-general", "通用", new List<GalleryComponent>
        {
            new(GalleryPageKeys.Button, "Button", "按钮", "主按钮、默认、虚线、文字、链接与危险按钮，含尺寸与禁用态", "primary · default · dashed · text · link · danger", isImplemented: true),
            new("split-button", "SplitButton", "分裂按钮", "主操作与下拉菜单绑定，常用于导出、批量操作", "primary · default · dropdown"),
            new("toggle-button", "ToggleButton", "切换按钮", "可保持选中态的双态按钮，支持三态", "checked · unchecked · indeterminate"),
            new("repeat-button", "RepeatButton", "重复按钮", "按住后按固定间隔连续触发，适合加减与翻页", "click · press-and-hold"),
            new("tag", "Tag", "标签", "分类标记；可关闭、可选中、可按状态着色", "default · checked · closable"),
            new("avatar", "Avatar", "头像", "圆形或方形头像，承载文字、图标或图片", "circle · square · group"),
            new("badge", "Badge", "徽标数", "数字或小红点提醒，超出上限显示 99+", "count · dot · overflow"),
            new("badge-ribbon", "BadgeRibbon", "缎带徽标", "附着在容器角上的缎带，用于卡片状态", "start · end"),
            new("text", "TextBlock", "文本", "换行、截断、行高、最大行数与富文本", "wrap · ellipsis · rich-text"),
            new("access-text", "AccessText", "快捷键文本", "下划线助记符，配合 Alt 快捷键使用", "mnemonic"),
        }),
        new("#group-layout", "布局", new List<GalleryComponent>
        {
            new("stack", "Stack", "堆叠布局", "水平或垂直堆叠并统一间距，最常用的布局容器", "horizontal · vertical"),
            new("grid", "Grid", "栅格", "行列定义、跨行跨列、行列间距", "row-span · column-span · spacing"),
            new("wrap-panel", "WrapPanel", "流式布局", "按可用宽度自动换行，适合卡片墙与标签云", "horizontal · vertical"),
            new("dock-panel", "DockPanel", "停靠布局", "四向停靠加填充区，经典工具窗口布局", "left · top · right · bottom"),
            new("uniform-grid", "UniformGrid", "均分网格", "等分单元格，适合键盘、调色板与属性面板", "rows · columns"),
            new("relative-panel", "RelativePanel", "相对布局", "相对于面板边缘或兄弟节点定位", "alignment · sibling constraints"),
            new("panel", "Panel", "面板", "可滚动、可裁剪的基础面板", "clip · scroll"),
            new("canvas", "Canvas", "画布", "绝对定位与自由拖放", "left · top · z-index"),
            new("viewbox", "Viewbox", "缩放容器", "等比缩放内容，适配不同分辨率", "uniform · fill"),
            new("divider", "Divider", "分割线", "水平或垂直分隔，可带文字", "horizontal · vertical · with-text"),
            new("separator", "Separator", "分隔符", "菜单与工具条内的细线分隔", "horizontal · vertical"),
        }),
        new("#group-navigation", "导航", new List<GalleryComponent>
        {
            new("menu", "Menu", "导航菜单", "横向、纵向、内联三种模式，含分组与折叠", "horizontal · vertical · inline"),
            new("dropdown", "Dropdown", "下拉菜单", "点击、悬停、右键及分裂按钮菜单", "click · hover · context"),
            new("breadcrumb", "Breadcrumb", "面包屑", "层级导航、当前路径与自定义分隔符", "items-source · command · separator", isImplemented: true),
            new("context-menu", "ContextMenu", "右键菜单", "上下文操作，支持子菜单与快捷键提示", "submenu · hotkey"),
            new("tab-control", "TabControl", "标签页", "多页切换，可关闭、可滚动标签", "top · closable"),
            new("navigation-view", "NavigationView", "导航视图", "侧栏加内容的两级导航，带过渡动画", "inline · compact"),
            new("tree-view", "TreeView", "树形控件", "层级数据展开、懒加载与多选", "expand · lazy · multi-select"),
            new("pagination", "Pagination", "分页", "页码、每页条数与快速跳页", "pages · size-changer · jumper"),
            new("steps", "Steps", "步骤条", "多步骤流程的进度与状态", "horizontal · vertical · status"),
            new("disclosure-panel", "DisclosurePanel", "折叠面板", "可折叠区域，含标题与方向箭头", "expanded · collapsed"),
            new("toolbar", "ToolBar", "工具栏", "命令集合，溢出项自动收纳", "overflow · toggle"),
        }),
        new("#group-data-entry", "数据录入", new List<GalleryComponent>
        {
            new("text-box", "TextBox", "输入框", "单行多行、占位符、校验与文本选择", "single-line · multiline · validation"),
            new("soft-keyboard", "SoftKeyboard", "自绘软键盘", "native 与自绘选区输入、动作键，可接入中文输入法", "input-method · next · search", isImplemented: true),
            new("numeric-up-down", "NumericUpDown", "数字输入框", "步进、范围与格式化", "step · range · format"),
            new("combo-box", "ComboBox", "组合框", "下拉选择，可编辑输入", "select · editable"),
            new("multi-select", "MultiSelect", "多选", "多值选择与标签化输入", "tags · check-list"),
            new("check-box", "CheckBox", "多选框", "布尔与三态选择", "checked · indeterminate"),
            new("radio-group", "RadioGroup", "单选框", "互斥选项，支持横向纵向", "horizontal · vertical"),
            new("switch", "Switch", "开关", "即时生效的二元状态", "on · off · disabled"),
            new("slider", "Slider", "滑动条", "单值、双值范围与刻度", "single · range · ticks"),
            new("color-picker", "ColorPicker", "颜色选择器", "取色、预设与透明度", "preset · spectrum · alpha"),
            new("date-picker", "DatePicker", "日期选择", "单日选择与日历面板", "day · month"),
            new("date-range-picker", "DateRangePicker", "日期范围", "区间选择与快捷范围", "range · presets"),
            new("time-picker", "TimePicker", "时间选择", "时/分/秒列选择", "hour · minute · second"),
            new("calendar", "Calendar", "日历", "月视图、选中与今日标记", "month · selected · today"),
            new("cascader", "Cascader", "级联选择", "多级联动的路径选择", "single · multi"),
            new("tree-select", "TreeSelect", "树选择", "树形结构的单值或多值选择", "single · multiple"),
        }),
        new("#group-data-display", "数据展示", new List<GalleryComponent>
        {
            new("data-grid", "DataGrid", "数据表格", "排序、筛选、分组、编辑、合并与导出", "sort · filter · group · edit"),
            new("list-box", "ListBox", "列表", "单选与多选列表，支持虚拟化", "single · multiple · virtualization"),
            new("items-control", "ItemsControl", "条目容器", "数据驱动生成条目，可替换面板与模板", "template · items-panel"),
            new("carousel", "Carousel", "走马灯", "轮播内容，自动播放与指示器", "autoplay · dots"),
            new("timeline", "Timeline", "时间轴", "按时间排列的事件流", "vertical · status"),
            new("segmented", "Segmented", "分段控制器", "少量互斥选项的紧凑切换", "single · selected"),
            new("image-view", "ImageView", "图片", "拉伸模式、缩放与预览", "uniform · zoom · preview"),
            new("scroll-viewer", "ScrollViewer", "滚动视图", "滚动、惯性、滚动条与帧调度", "vertical · horizontal · inertia"),
            new("expander", "Expander", "展开器", "展开或收起内容区", "expanded · collapsed"),
            new("border", "Border", "容器", "背景、边框、圆角与裁剪", "radius · border · clip"),
            new("header-content", "HeaderContentControl", "卡片", "标题、内容、封面、操作区与加载状态", "header · cover · actions"),
            new("space", "Space", "间距", "水平、垂直布局和统一间距", "horizontal · vertical · wrap"),
        }),
        new("#group-feedback", "反馈", new List<GalleryComponent>
        {
            new("message", "Message", "全局提示", "轻量浮层提示，自动消失", "info · success · warning · error"),
            new("alert", "Alert", "页面内提示", "状态、描述、图标、操作区与关闭过渡", "info · success · warning · error", isImplemented: true),
            new("empty", "Empty", "空状态", "无数据、无搜索结果与自定义操作", "default · simple · custom", isImplemented: true),
            new("result", "Result", "结果页", "成功、失败、警告及 403／404／500 结果", "status · illustration · actions", isImplemented: true),
            new("notification", "Notification", "通知提醒", "带上限的堆叠通知卡片", "stack · limit · action"),
            new("message-box", "MessageBox", "消息框", "确认、警告与输入对话框", "confirm · warning · input"),
            new("popup", "Popup", "弹出层", "锚定定位的浮层容器", "anchor · placement"),
            new("flyout", "Flyout", "浮出面板", "附着在控件旁的轻量面板", "light · auto-close"),
            new("drawer", "Drawer", "抽屉", "从边缘滑出的面板", "left · right · top · bottom"),
            new("progress-bar", "ProgressBar", "进度条", "确定与不确定进度、状态色", "determinate · indeterminate · status"),
            new("skeleton", "Skeleton", "骨架屏", "内容占位与加载过渡", "text · avatar · animation"),
            new("spin", "Spin", "加载中", "局部加载指示", "inline · overlay"),
            new("validation-message", "ValidationMessage", "校验提示", "表单错误的行内提示", "error · pending"),
            new("tool-tip", "ToolTip", "文字提示", "悬停或长按显示说明", "top · bottom · left · right"),
        }),
        new("#group-other", "其他", new List<GalleryComponent>
        {
            new("title-bar", "TitleBar", "统一标题栏", "自定义应用标题内容、显隐与正文布局", "window · title · overlay · safe area", isImplemented: true),
            new("native-host", "NativeViewHost", "原生嵌入", "自绘布局中承载原生控件：滚动同步、裁剪与弹层覆盖", "native · airspace · overlay", isImplemented: true),
            new(GalleryPageKeys.Composition, "Composition Motion", "合成动画", "共享与独立执行、透明度、位移与缩放边界", "animation · independent · shared · compositor", isImplemented: true),
            new(GalleryPageKeys.SoundWave, "SoundWave", "声波动画", "多层波形、脉冲线与环形装饰动画", "wave · pulse · ring · animation", isImplemented: true),
            new(GalleryPageKeys.ThinkingOrbs, "ThinkingOrbs", "思考粒子", "九种粒子状态动画，支持行内尺寸和暂停", "thinking · particles · loading · animation", isImplemented: true),
            new(GalleryPageKeys.Effects, "Effect", "阴影与效果", "圆角边框、投影、模糊、透明度、裁剪与多卡片性能观察", "shadow · blur · opacity · clip", isImplemented: true),
            new(GalleryPageKeys.Shaders, "ShaderEffect", "着色器效果", "调色、波纹、溶解与两图过渡", "mxshader · GPU · shader", isImplemented: true),
            new(GalleryPageKeys.DesignVerification, "Design Verification", "设计校验与令牌", "视觉回归样本与动态主题度量，包含禁用及加载状态", "DPI · visual · tokens · metrics", isImplemented: true),
            new(GalleryPageKeys.CssColors, "CSS Color / Gradient", "CSS 颜色与渐变", "多层背景、calc 与 em/rem、色相插值和 currentColor 动态示例", "linear-gradient · radial-gradient · conic-gradient · repeating · color-mix · hsl · oklch · calc · em · rem · currentColor", isImplemented: true),
            new("mobile-form", "Mobile Form", "移动端表单", "同一表单随视口切换单双列，保留输入和操作状态", "adaptive · touch · keyboard", isImplemented: true),
            new("business-workflow", "Business Workflow", "订单查询与编辑", "查询、分页、编辑抽屉、校验、异步保存与失败重试", "MVVM · cancel · retry", isImplemented: true),
            new(GalleryPageKeys.FrozenTable, "Frozen Table", "冻结表格", "冻结首行和首列，点按单元格编辑", "inline · editor · frozen-table", isImplemented: true),
            new(GalleryPageKeys.BindingPaths, "Binding Paths", "集合索引与绑定写法", "集合索引、字典键、当前 DataContext 与布尔取反", "Items[0] · dictionary · ! · binding", isImplemented: true),
            new("style-binding", "Style / Binding", "样式与绑定", "父级、命名控件、索引器与普通 MVVM 数据绑定", "$parent · #name · typed-binding"),
            new("color-view", "ColorView", "颜色视图", "色板与自定义颜色输入", "palette · custom"),
            new("color-spectrum", "ColorSpectrum", "颜色光谱", "二维色域取色", "hsv · rgb"),
            new("color-slider", "ColorSlider", "颜色滑块", "单通道色带", "hue · alpha"),
            new("color-gradient-bar", "ColorGradientBar", "渐变条", "渐变预览与拖动", "gradient · drag"),
            new("adorner", "Adorner", "装饰层", "覆盖在控件之上的视觉层", "adorned · focus"),
            new("border-beam", "BorderBeam", "边框流光", "旋转光带的强调效果", "beam · speed"),
            new("drag-preview", "DragPreview", "拖拽预览", "拖放过程中的跟随图层", "follow · overlay", isImplemented: true),
            new("page-transition", "PageTransitionMotion", "页面过渡", "页面切换的位移与淡入", "slide · fade"),
        }),
    };
}
