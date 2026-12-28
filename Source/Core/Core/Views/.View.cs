using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

public abstract partial class View : MxObject, IView, IHitTest, IInputBindingHost, System.ComponentModel.ISupportInitialize
{
    /// <summary>Published after native-layout geometry changes. No forced layout is performed by observers.</summary>
    public event EventHandler? LayoutChanged;
    private readonly MicroSugar.Mxui.DrawControls.DrawingStyleScope _drawingStyleScope = new();
    public MicroSugar.Mxui.DrawControls.DrawingStyleScope DrawingStyleScope
    {
        get { _drawingStyleScope.Owner ??= this; return _drawingStyleScope; }
    }
    public MicroSugar.Mxui.DrawControls.DrawingResourceDictionary Resources => DrawingStyleScope.Resources;
    public MicroSugar.Mxui.DrawControls.DrawingStyleCollection Styles => DrawingStyleScope.Styles;
    /// <summary>Declarations for drawing descendants only; native appearance is not data-templated.</summary>
    public MicroSugar.Mxui.DrawControls.DrawingDataTemplateCollection DataTemplates => DrawingStyleScope.DataTemplates;
    public ThemeVariant RequestedThemeVariant
    {
        get => DrawingStyleScope.RequestedThemeVariant;
        set => DrawingStyleScope.RequestedThemeVariant = value;
    }
    internal void RefreshNativeThemeScope()
    {
        NativeThemeScope.Set(this, RequestedThemeVariant);
        // Asking for the variant that is already in effect changes no value, but this view now starts an area.
        if (GetValue(NativeThemeScope.VariantProperty) is not null) NativeThemeScope.Apply(this);
    }
    private Size _desiredSize;
    private Rect _layoutRect;

    /// <summary>
    /// 上一次 <see cref="Arrange"/> 收到的"槽位"—— 父容器分给本视图的整块区域，
    /// 对齐前的原始值。早退判断必须拿它比较：对齐会把槽位收缩成实际占位，
    /// 拿 <see cref="LayoutRect"/> 比就永远对不上。
    /// </summary>
    private Rect _arrangeSlot;

    // 初始视为"没有待处理的失效"。第一次 InvalidateMeasure 才真正生效，
    // 这样构造期间不会触发无意义的布局趟。
    private bool _isMeasureValid = true;
    private bool _isArrangeValid = true;
    private bool _measuring, _arranging, _layoutRunning, _layoutRequested, _hasMeasureConstraint;
    private Size _measureConstraint;
    private object? _measureHandler;
    private ulong _measuredEpoch;
    private uint _measureRevision, _arrangeRevision;
    private int _initializationDepth;

    // Popup.Parent supplies ownership/resources and the native anchor chain.
    // IPopup has no layout slot in that parent; its content settles independently.
    private IView? LayoutParent => this is IPopup ? null : Parent as IView;

    /// <summary>Batch native layout during initialization; property/handler notifications remain synchronous.</summary>
    public void BeginInit() => _initializationDepth++;
    public void EndInit()
    {
        if (_initializationDepth == 0) throw new InvalidOperationException("EndInit requires a matching BeginInit.");
        if (--_initializationDepth != 0 || !_layoutRequested) return;
        _layoutRequested = false;
        if (LayoutParent is { } parent)
        {
            if (!_isMeasureValid) parent.InvalidateMeasure(); else parent.InvalidateArrange();
        }
        else PerformLayout();
    }

    /// <summary>
    /// 布局纪元。只在"显示密度（DPI / 屏幕缩放）变了"时推进一格，见
    /// <see cref="InvalidateLayoutForDensityChange"/>。
    ///
    /// <para>
    /// <b>为什么需要它</b>：<see cref="Arrange"/> 的早退判据是「槽位没变就跳过」，
    /// 而密度变化恰恰<b>不改变任何槽位</b> —— OS 给的窗口建议矩形会精确保持逻辑客户区，
    /// 于是 Core 收到的逻辑尺寸与上一趟逐位相同。但槽位的"平台编码"变了：
    /// 逻辑 120 在 150% 上是 180 物理像素、在 225% 上是 270。跳过就等于<b>没换编码</b>，
    /// 子控件会留着旧密度的物理帧。
    /// </para>
    ///
    /// <para>
    /// <b>为什么是静态的</b>：纪元要在<b>整棵树的每个 View</b> 上可见，而 View 没有
    /// 到根的链（Parent 是向上的，但要 O(depth) 才能拿到根，且 Arrange 是热路径）。
    /// 代价是：多窗口时，一个窗口的密度变化会让所有窗口各多跑一趟 Arrange ——
    /// 那一趟里槽位都没变，只是把同样的 <c>SetFrame</c> 重发一遍（幂等），
    /// 属于可接受的浪费。桌面框架里多窗口共存本就少见。
    /// </para>
    /// </summary>
    private static ulong s_layoutEpoch;

    /// <summary>本视图上一次真正执行 <see cref="Arrange"/> 时所处的布局纪元。</summary>
    private ulong _arrangedEpoch;

    /// <summary>
    /// 自本视图上一次真正执行 <see cref="Arrange"/> 以来，**测量结果变过**（自己或任一后代）。
    ///
    /// <para>
    /// <b>为什么需要它</b>：<see cref="Arrange"/> 原来的早退判据只有"槽位没变 + 密度没变"，
    /// 而 <see cref="ArrangeOverride"/> 的输入<b>不只是槽位</b> —— 还有子视图的
    /// <see cref="DesiredSize"/>（<c>StackPanel.ArrangeOverride</c> 给子项的槽位就是它）。
    /// 于是有个洞：某一趟 Measure 把某处的 <see cref="DesiredSize"/> 从 0 改成了真实值，
    /// 而某个祖先的槽位碰巧没变，那个祖先就会早退 ⇒ <b>后代永远拿不到重新排布的机会</b>。
    /// 症状是"<see cref="DesiredSize"/> 是新的、<see cref="LayoutRect"/> 停在旧的"，
    /// 表现为控件被摆成 0 宽（只剩一条细线）。
    /// </para>
    ///
    /// <para>
    /// <b>[实测] 不是假想</b>（2026-09-30，GTK3）：按钮在 <c>realize</c> 之前问
    /// <c>gtk_widget_get_preferred_size</c> 答不出来，于是首趟 Measure 得 0；
    /// realize 后第二趟 Measure 报到 46.67×22.67，但窗口客户区尺寸没变 ⇒ 根 <c>StackPanel</c>
    /// 早退 ⇒ <c>①a</c> 的 <c>DesiredSize</c> = 46.67×22.67 而 <c>LayoutRect</c> = 0×0。
    /// 在叶子上手动 <c>InvalidateMeasure()</c> 即可恢复（因为那条路会把整条祖先链置脏），
    /// 这一对照正是把它定性为"Arrange 早退判据不完整"的判据。
    /// </para>
    ///
    /// <para>
    /// <b>为什么要在所有祖先上置位，而不只在自己身上</b>：后代变了而中间某层的
    /// <see cref="DesiredSize"/> 没变是完全可能的（那一层被约束裁剪、尺寸钉在上限上），
    /// 而"给子项算槽位"的正是那一层。只在自己身上置位挡不住这种情况。
    /// </para>
    ///
    /// <para>
    /// <b>只在"真的变了"时置位</b>：没变时早退照旧生效 —— 这个字段是把早退判据补完整，
    /// 不是取消早退。判据收紧只影响省下的那次平台 <c>SetFrame</c>，不改变布局语义。
    /// </para>
    /// </summary>
    private bool _arrangeStale;

    /// <summary>
    /// 用户显式设定的宽度。<b>不是布局结果</b> —— 布局结果在 <see cref="LayoutRect"/>。
    ///
    /// <para>
    /// <b>为什么是 <see cref="BindableProperty"/></b>：本框架把"所有可设属性"统一成依赖属性，
    /// 于是绑定 / 值继承 / 元数据重写 / <c>PropertyChanged</c> 通知这四件事对每个属性都成立，
    /// 不需要每个属性各写一遍。转换前它是 C# <c>field</c> 关键字手写的字段属性，
    /// 行为与现在一致的部分是：<b>赋相同值不会重复通知</b> ——
    /// 这一点由 <see cref="BindableObject.SetValue(BindableProperty, object?)"/> 里的相等比较接管
    /// （以前是属性 setter 里手写 <c>if (field == value) return;</c>）。
    /// </para>
    ///
    /// <para>
    /// <b>本属性<u>不</u>在 <c>propertyChanged</c> 里挂失效</b> —— 失效由
    /// <see cref="OnBindablePropertyValueChanged"/> 在 <c>base</c> <b>之后</b>统一施加。
    /// 这不是风格选择而是<b>顺序契约</b>，见该覆写处的说明（与 <c>Button.Content</c> 那条同源先例）。
    /// </para>
    ///
    /// <para>
    /// 这里也不调 <c>UpdateValue</c>：<see cref="MxObject.OnBindablePropertyValueChanged"/>
    /// 已经在每次值变更后自动转发了 Handler 通知，再写一遍平台会收到两次。
    /// 通知的键名仍是 <c>nameof(IView.Width)</c>（见该基类方法的实现），
    /// 与八个平台 <c>PanelHandler</c> 里注册的 <c>[nameof(IView.Width)]</c> 逐字一致。
    /// </para>
    /// </summary>
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.Zero)]
    public static readonly BindableProperty<View, double> WidthProperty =
        BindableProperty<View, double>.Create(
            nameof(Width),
            defaultValue: 0d);

    /// <inheritdoc cref="WidthProperty" />
    public double Width
    {
        get => GetValue(WidthProperty);
        set => SetValue(WidthProperty, value);
    }

    /// <summary>
    /// 用户显式设定的高度。语义与失效行为同 <see cref="WidthProperty"/>。
    /// </summary>
    [Data.XamlKeywords(Auto = Data.XamlKeywordValue.Zero)]
    public static readonly BindableProperty<View, double> HeightProperty =
        BindableProperty<View, double>.Create(
            nameof(Height),
            defaultValue: 0d);

    /// <inheritdoc cref="HeightProperty" />
    public double Height
    {
        get => GetValue(HeightProperty);
        set => SetValue(HeightProperty, value);
    }

    // —— 尺寸下限 / 上限 ——
    // 四个属性语义见 IView.MinWidth 那一族文档；这里只说落点：
    // 它们**不进任何平台的 mapper** —— 布局 100% 在 Core 完成，平台侧照旧只收一个 SetFrame。
    // （窗口上的 Min* 是例外：WindowMapper 把同名键映射到各桥的 MapMinSize，那是"用户拖不小"
    //   这条平台能力，与布局无关，两条通道互不干扰。见 Window.cs 的说明。）

    /// <inheritdoc cref="IView.MinWidth" />
    public static readonly BindableProperty<View, double> MinWidthProperty =
        BindableProperty<View, double>.Create(
            nameof(MinWidth),
            defaultValue: 0d,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="MinWidthProperty" />
    public double MinWidth
    {
        get => GetValue(MinWidthProperty);
        set => SetValue(MinWidthProperty, value);
    }

    /// <inheritdoc cref="IView.MinHeight" />
    public static readonly BindableProperty<View, double> MinHeightProperty =
        BindableProperty<View, double>.Create(
            nameof(MinHeight),
            defaultValue: 0d,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="MinHeightProperty" />
    public double MinHeight
    {
        get => GetValue(MinHeightProperty);
        set => SetValue(MinHeightProperty, value);
    }

    /// <inheritdoc cref="IView.MaxWidth" />
    [Data.XamlKeywords(Unlimited = Data.XamlKeywordValue.Zero)]
    public static readonly BindableProperty<View, double> MaxWidthProperty =
        BindableProperty<View, double>.Create(
            nameof(MaxWidth),
            defaultValue: 0d,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="MaxWidthProperty" />
    public double MaxWidth
    {
        get => GetValue(MaxWidthProperty);
        set => SetValue(MaxWidthProperty, value);
    }

    /// <inheritdoc cref="IView.MaxHeight" />
    [Data.XamlKeywords(Unlimited = Data.XamlKeywordValue.Zero)]
    public static readonly BindableProperty<View, double> MaxHeightProperty =
        BindableProperty<View, double>.Create(
            nameof(MaxHeight),
            defaultValue: 0d,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="MaxHeightProperty" />
    public double MaxHeight
    {
        get => GetValue(MaxHeightProperty);
        set => SetValue(MaxHeightProperty, value);
    }

    /// <summary>
    /// <b>宽/高的"改了就重新测量"，必须排在 <c>base</c>（= Handler 下发）之后。</b>
    ///
    /// <para>
    /// ★ 这是本类唯一一处"顺序有讲究"的地方，写法与理由都与
    /// <c>Button.OnBindablePropertyValueChanged</c> 里 <c>Content</c> 那一段<b>同源</b>：
    /// <see cref="BindableObject.SetValue(BindableProperty, object?)"/> 里
    /// <c>metadata.PropertyChanged</c>（= 属性自己的 <c>propertyChanged</c> 回调）
    /// <b>先于</b> Handler 下发 —— 而 <see cref="InvalidateMeasure"/> 会
    /// <b>当场同步跑完整趟布局</b>（一路冒泡到根，根上调 <c>PerformLayout</c>）。
    /// </para>
    ///
    /// <para>
    /// 关键在于两个通道写的是<b>同一个原生属性</b>：属性通道（各桥的 <c>MapWidth</c>）写
    /// <see cref="Width"/> 这个"用户期望值"，布局通道（<c>LayoutCommands.SetFrame</c>）写
    /// <see cref="LayoutRect"/> 这个"布局结果值" —— 而 <see cref="Arrange"/> 的注释写明了
    /// "布局结果单独放在 <see cref="LayoutRect"/>，<b>平台只认这个</b>"。于是：
    /// <list type="bullet">
    /// <item>
    /// 写成 <c>propertyChanged</c> ⇒ <b>先跑布局、把结果值写进平台，紧接着下发又用期望值把它覆盖</b> ——
    /// 平台尺寸停在"期望值"上，与 <see cref="LayoutRect"/> <b>长期不一致</b>（不是转瞬即逝）。
    /// 实测（WinUI，2026-09-30，含真页面）：<c>Width = 0</c>（框架语义 = 未设置）让按钮塌成 0 宽、直接消失；
    /// <c>Width = 40</c> 而 <c>MinWidth = 120</c> 时平台停在 40，把 <c>Min*</c> 兜底整个绕过。
    /// </item>
    /// <item>
    /// 写成这里（<c>base</c> 之后）⇒ <b>下发先写期望值，随后那趟布局用结果值覆盖回去</b> ——
    /// 结果值恒赢，两通道一致。
    /// </item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么只有 <see cref="Width"/> / <see cref="Height"/> 挪过来</b>：这条顺序只有在
    /// "另有写入者会跟布局抢同一个原生属性"时才起作用。<c>Min*</c> / <c>Max*</c> / <c>Margin</c>
    /// <b>没有任何桥注册映射键</b>（它们只影响 Core 的 <see cref="Measure"/>），没有竞争的写入者，
    /// 留在 <c>propertyChanged</c> 里不受影响，也就不动它们 —— 不为了"看起来一致"扩大改动面。
    /// </para>
    ///
    /// <para>
    /// <b>别把它"统一"回 <c>propertyChanged</c></b>：那正是 <c>Button.Content</c> 注释里点名的坏法
    /// （"写成 <c>propertyChanged</c> 就必然是旧值"）。反面的代价为零 ——
    /// <see cref="InvalidateMeasure"/> 自带"已经失效就直接返回"的短路，
    /// 而值没变时 <c>SetValue</c> 的相等比较根本不会走到这里。
    /// 契约护栏：<c>Core.ContractTests</c> 的 <c>宽度变化先下发给平台再重新测量</c>。
    /// </para>
    /// </summary>
    protected override void OnBindablePropertyValueChanged(
        BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);

        if (property == WidthProperty || property == HeightProperty) InvalidateMeasure();
    }

    // 焦点语义见 IView.Focusable 的注释。落在全局 ViewMapper（八平台含义一致的全局键），
    // 平台侧由 IFocusSetter 能力接口接住；变化不需要任何布局失效 —— 这不是布局属性。
    /// <inheritdoc cref="IView.Focusable" />
    public static readonly BindableProperty<View, bool> FocusableProperty =
        BindableProperty<View, bool>.Create(
            nameof(Focusable),
            defaultValue: false);

    /// <inheritdoc cref="IView.Focusable" />
    public bool Focusable
    {
        get => GetValue(FocusableProperty);
        set => SetValue(FocusableProperty, value);
    }

    /// <summary>
    /// 在父容器给的槽位里怎么横向放。默认 <see cref="HorizontalAlignment.Stretch"/>（填满槽位）。
    ///
    /// 显式设定的 <see cref="Width"/> 优先于它 —— 与 WPF / MAUI 一致。
    /// 只影响排布、不影响测量，所以失效走 <see cref="InvalidateArrange"/> 就够了。
    /// </summary>
    public static readonly BindableProperty<View, HorizontalAlignment> HorizontalAlignmentProperty =
        BindableProperty<View, HorizontalAlignment>.Create(
            nameof(HorizontalAlignment),
            defaultValue: HorizontalAlignment.Stretch,
            propertyChanged: (v, _, _) => v.InvalidateArrange());

    /// <inheritdoc cref="HorizontalAlignmentProperty" />
    public HorizontalAlignment HorizontalAlignment
    {
        get => GetValue(HorizontalAlignmentProperty);
        set => SetValue(HorizontalAlignmentProperty, value);
    }

    /// <summary>
    /// 在父容器给的槽位里怎么纵向放。默认 <see cref="VerticalAlignment.Stretch"/>（填满槽位）。
    /// 显式设定的 <see cref="Height"/> 优先于它。
    /// </summary>
    public static readonly BindableProperty<View, VerticalAlignment> VerticalAlignmentProperty =
        BindableProperty<View, VerticalAlignment>.Create(
            nameof(VerticalAlignment),
            defaultValue: VerticalAlignment.Stretch,
            propertyChanged: (v, _, _) => v.InvalidateArrange());

    /// <inheritdoc cref="VerticalAlignmentProperty" />
    public VerticalAlignment VerticalAlignment
    {
        get => GetValue(VerticalAlignmentProperty);
        set => SetValue(VerticalAlignmentProperty, value);
    }

    /// <summary>
    /// 视图外部、与父容器之间的间隙。默认 <see cref="Thickness.Zero"/>（无边距）。
    ///
    /// 与对齐一样，Margin 在<b>子视图自己身上</b>统一施加 —— Measure 时把约束先扣掉 Margin 再传给
    /// <see cref="MeasureOverride"/>，并把 Margin 加回 <see cref="DesiredSize"/>；Arrange 时先把父容器给的
    /// 槽位扣掉 Margin 得到 inner slot，再在 inner slot 内做对齐。于是 Grid / StackPanel / Panel / Window
    /// 以及任意嵌套全部自动获得 margin，八个平台桥接层零改动（照旧只收一个 SetFrame）。
    ///
    /// 允许负值（与 MAUI 一致，用来做重叠布局）；越界的正边距在 <see cref="Rect.Deflate"/> 里被钳到 0。
    /// 同时影响测量（DesiredSize 变）和排布（占位变），所以失效走 <see cref="InvalidateMeasure"/>。
    /// </summary>
    public static readonly BindableProperty<View, Thickness> MarginProperty =
        BindableProperty<View, Thickness>.Create(
            nameof(Margin),
            defaultValue: Thickness.Zero,
            propertyChanged: (v, _, _) => v.InvalidateMeasure());

    /// <inheritdoc cref="MarginProperty" />
    public Thickness Margin
    {
        get => GetValue(MarginProperty);
        set => SetValue(MarginProperty, value);
    }

    /// <summary>
    /// 视图的背景填充。默认 <c>null</c> = 不干预（保留平台自身外观）。
    ///
    /// <para>
    /// 与 <see cref="Width"/> / <see cref="Height"/> 走同一条通道：值变了就通知 Handler。
    /// 但这里<b>不要</b>调 <see cref="InvalidateMeasure"/> —— 背景画在视图自己的区域内，
    /// 不改变任何尺寸，重算布局是白费。平台侧收到 UpdateValue 后直接重绘即可。
    /// </para>
    ///
    /// <para>
    /// <b>依赖属性形态下的两个注意点</b>：
    /// <list type="number">
    /// <item>它<b>没有</b> <c>propertyChanged</c> 回调 —— 背景画在视图自己的区域内，
    /// 不参与 Measure / Arrange，变更只需重绘、不需要重算布局。
    /// 通知 Handler 那一步由 <see cref="MxObject.OnBindablePropertyValueChanged"/> 自动完成，
    /// 与 <c>Border.BorderBrush</c> 的写法一致，本属性自身零代码。</item>
    /// <item>默认值是 <c>null</c>，且 <b>不能</b>用"值不为 null 才通知"的写法 ——
    /// 从有到无同样要通知平台把背景撤下来。<see cref="BindableObject.SetValue(BindableProperty, object?)"/>
    /// 的相等比较对 <c>null → null</c> 短路，对 <c>null → 有值</c> / <c>有值 → null</c>
    /// 都正常放行，正好是这里需要的语义。</item>
    /// </list>
    /// </para>
    /// </summary>
    public static readonly BindableProperty<View, Brush?> BackgroundProperty =
        BindableProperty<View, Brush?>.Create(
            nameof(Background),
            defaultValue: null);

    /// <inheritdoc cref="BackgroundProperty" />
    public Brush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>
    /// 是否把内容裁剪到自己的边界内。默认 <c>true</c>。
    ///
    /// <para>
    /// <b>与 <see cref="BackgroundProperty"/> 的关键差别：本属性的默认值是一个"主张"，
    /// 不是"不干预"。</b>
    /// 背景没有默认值是<b>刻意</b>的 —— 框架不写平台背景，平台的原生观感就保住了。
    /// 但"越界要不要裁"如果也交给平台默认，八个平台会给出<b>两种相反</b>的答案
    /// （WinForms / Android / GTK3 / Wasm 裁，GTK4 / WinUI / iOS / macOS 不裁），
    /// 同一个页面在不同平台上长得不一样 —— 那正是本属性要消灭的分裂。
    /// 所以这里必须有一个明确的默认值，而且只能是 <c>true</c>：
    /// <c>false</c> 在 WinForms 上<b>物理上做不到</b>（子控件是真 HWND，
    /// Win32 直接把它裁到父客户区），在 GTK3 上也没有已验证的路径。
    /// </para>
    ///
    /// <para>
    /// <b>推论：平台装配时会收到一次 <c>true</c></b>。
    /// 默认值不是 <c>null</c>，所以 <see cref="ViewHandler.ViewMapper"/> 上游这条映射
    /// 在 handler 装配时必然被走到一次（<c>SetVirtualView</c> 会执行全部注册的映射动作）。
    /// 对 GTK4 / WinUI / iOS / macOS 来说，<b>这一次调用就是"打开裁剪"本身</b> ——
    /// 不是"用户设了什么"，而是框架如实声明自己的主张。别把它当成多余的一次调用省掉。
    /// </para>
    ///
    /// <para>
    /// <b>不参与布局，也没有 <c>propertyChanged</c> 回调</b>：裁剪不改变任何尺寸，
    /// 变更只需重绘。通知 Handler 那一步由 <c>MxObject.OnBindablePropertyValueChanged</c>
    /// 自动完成（与 <see cref="BackgroundProperty"/> 的写法一致），本属性自身零代码。
    /// </para>
    ///
    /// <para>
    /// 语义、默认值的取舍依据、以及"要故意画到外面该怎么办"见 <see cref="IView.ClipToBounds"/>；
    /// 各平台能不能真的关掉见 <see cref="IClipBoundsSetter"/> 的支持矩阵。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<View, bool> ClipToBoundsProperty =
        BindableProperty<View, bool>.Create(
            nameof(ClipToBounds),
            defaultValue: true);

    /// <inheritdoc cref="ClipToBoundsProperty" />
    public bool ClipToBounds
    {
        get => GetValue(ClipToBoundsProperty);
        set => SetValue(ClipToBoundsProperty, value);
    }

    /// <summary>
    /// 鼠标光标形状。语义、默认值取舍、平台能力差异见 <see cref="IView.Cursor"/>；
    /// 框架侧处理（null 收敛到 Default 再下发）见 <see cref="ViewHandler.MapCursor"/>。
    ///
    /// <para>
    /// <b>不需要 propertyChanged 回调</b>：光标不改变任何布局尺寸，
    /// 通知 Handler 那一步由 <see cref="MxObject.OnBindablePropertyValueChanged"/> 自动完成
    /// （与 <see cref="ClipToBounds"/> 同一写法）。
    /// </para>
    /// </summary>
    public static readonly BindableProperty<View, CursorShape?> CursorProperty =
        BindableProperty<View, CursorShape?>.Create(
            nameof(Cursor),
            defaultValue: null);

    /// <inheritdoc cref="CursorProperty" />
    public CursorShape? Cursor
    {
        get => GetValue(CursorProperty);
        set => SetValue(CursorProperty, value);
    }

    public Size DesiredSize => _desiredSize;
    public Rect LayoutRect => _layoutRect;

    /// <summary>
    /// 布局根视角的可用空间。普通视图用自身宽高；<c>Window</c> 会覆盖成客户区尺寸。
    /// </summary>
    protected virtual Size GetAvailableSize() => new Size(Width, Height);

    /// <summary>
    /// 叶子控件的默认测量：期望尺寸就是用户显式设定的宽高。
    ///
    /// 未显式设定时由 <see cref="GetNaturalSize"/> 上报内容固有尺寸；
    /// 默认实现按 0 处理（与文本阶段之前的行为一致），
    /// 文本、图片这类"大小由内容决定"的控件各自覆写。
    /// </summary>
    public virtual void Measure(double widthConstraint, double heightConstraint)
    {
        var constraint = new Size(widthConstraint, heightConstraint);
        if (_measuring) return;
        if (_isMeasureValid && _hasMeasureConstraint && _measureConstraint.Equals(constraint) &&
            _measuredEpoch == s_layoutEpoch && ReferenceEquals(_measureHandler, Handler)) return;
        var revision = _measureRevision;
        var epoch = s_layoutEpoch;
        var handler = Handler;
        _measuring = true;
        _isMeasureValid = false;
        _hasMeasureConstraint = false;
        MarkArrangeStale();
        try
        {
            // 先记下旧值：本方法末尾要判断"这趟测量有没有改变结果"（见 _arrangeStale）。
            var previousDesired = _desiredSize;

            // 先扣掉 Margin 再测内容；DesiredSize 再把 Margin 加回去（各维 Math.Max(0, …) 防止上报负值）。
            // 这样父容器拿到的 DesiredSize 已含本视图的 margin，自身布局（StackPanel 求和、Grid 分格）无需感知 margin。
            var inner = constraint.Deflate(Margin);
            var content = MeasureOverride(inner);
            _desiredSize = new Size(
                Math.Max(0d, content.Width + Margin.Left + Margin.Right),
                Math.Max(0d, content.Height + Margin.Top + Margin.Bottom));

            // 下限/上限必须**同时**作用在期望尺寸上，不能只管 Arrange：
            // StackPanel 的求和、Grid 的 Auto 行都拿子视图上报的 DesiredSize 当输入，
            // 只改 Arrange 会让"我至少要 48"这句话在父容器结算尺寸时压根不存在。
            // 注意这里**不**把结果再夹回约束 —— 下限的意义正是"上报得比约束还大"。
            _desiredSize = new Size(
                ClampAxis(_desiredSize.Width, MinWidth, MaxWidth),
                ClampAxis(_desiredSize.Height, MinHeight, MaxHeight));

            _measureConstraint = constraint;
            _hasMeasureConstraint = true;
            _measuredEpoch = epoch;
            _measureHandler = handler;
            _isMeasureValid = revision == _measureRevision && epoch == s_layoutEpoch && ReferenceEquals(handler, Handler);

            // 测量结果变了 ⇒ 自己与所有祖先的排列结果都作废（理由与实测证据见 _arrangeStale）。
            // 少了这一句，"测量已经是新的、摆放还停在旧的"就是可复现的稳定状态。
            if (_desiredSize != previousDesired) MarkArrangeStale();
        }
        finally { _measuring = false; }
    }

    /// <summary>
    /// 把"测量结果变了"这件事告诉自己与<b>所有祖先</b>，让它们下一次
    /// <see cref="Arrange"/> 不再早退。完整理由见 <see cref="_arrangeStale"/>。
    ///
    /// <para>
    /// 向上冒泡是 O(depth)，与 <see cref="InvalidateMeasure"/> 的既有做法同构。
    /// 触发条件是"<see cref="DesiredSize"/> 真的变了"，不是每次测量 —— 首帧之后
    /// 这几乎只在内容 / 字体 / 尺寸属性变化时才发生。
    /// </para>
    /// </summary>
    private void MarkArrangeStale()
    {
        _arrangeStale = true;

        for (var parent = Parent as View; parent is not null; parent = parent.Parent as View)
            parent._arrangeStale = true;
    }

    /// <summary>
    /// 子类在这里实现自己的测量逻辑（相当于 WPF 的 MeasureOverride）。
    /// 默认实现转交 <see cref="GetNaturalSize"/> —— 叶子控件的期望尺寸就是内容固有尺寸。
    /// </summary>
    protected virtual Size MeasureOverride(Size constraint) => GetNaturalSize(constraint);

    /// <summary>
    /// 内容固有尺寸通道：叶子控件在这里上报"平台自然尺寸"（文本排出来的实际大小、
    /// 图片的原始尺寸）。未显式设定 Width/Height 时，父容器的布局输入就来自这里。
    ///
    /// <para>
    /// 默认实现保留文本阶段之前的行为：期望尺寸就是用户设定的宽高，超出约束则裁剪，
    /// 未设即 0。文本类控件覆写本方法，经 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c> 用平台文本引擎测量；
    /// 图片类控件经 <c>IMeasureCapability&lt;ImageSource&gt;</c> 上报解码后的原始尺寸。
    /// </para>
    ///
    /// <para>
    /// 为什么自然尺寸从 Core 侧走而不是平台自报（AutoSize / intrinsicContentSize）：
    /// 布局 100% 在 Core 完成，平台侧照旧只收一个 SetFrame（见 <c>Min*</c> 属性的注释）；
    /// 若平台自报尺寸，八种宿主有八种异步时序（Wasm 的 DOM 尤其如此），Measure 这条
    /// 同步链会全部破掉。所以测量做成<b>桥接层注册的同步能力</b>（<c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>，
    /// 各平台用自家文本引擎实现），Core 在 MeasureOverride 里同步调用 —— 平台参与测量，
    /// 但时序仍归 Core。
    /// </para>
    ///
    /// <para>
    /// 约束语义与 <see cref="Measure"/> 一致：<see cref="Size.Infinite"/> 表示该维无约束
    /// （StackPanel/Grid-Auto/ScrollViewer 的无约束预测量都走这条）。
    /// Min*/Max* 不在这里处理 —— <see cref="Measure"/> 的 ClampAxis 会统一夹。
    /// </para>
    /// </summary>
    protected virtual Size GetNaturalSize(Size constraint)
    {
        double w = Width;
        double h = Height;
        if (w > constraint.Width) w = constraint.Width;
        if (h > constraint.Height) h = constraint.Height;
        return new Size(w, h);
    }

    /// <summary>
    /// 记录布局结果并通知平台摆放。
    ///
    /// 注意这里刻意不回写 <c>Width</c> / <c>Height</c>：那两个是"用户期望值"，
    /// 布局算出来的是"结果值"，二者混用会让用户在 XAML 里设的尺寸被布局悄悄改掉，
    /// 下一次 InvalidateMeasure 又会拿到被改过的值 —— 典型的越调越歪。
    /// 布局结果单独放在 <see cref="LayoutRect"/>，平台只认这个。
    /// </summary>
    public virtual void Arrange(Rect rect)
    {
        if (_arranging) return;
        // 四道早退闸门：排列结果仍然有效、测量结果没变、槽位没变、并且密度没变。
        // 第三道是后加的（2026-09-15）—— 前两道合起来有个洞：密度变化时槽位逐位不变，
        // 于是"槽位没变"被误读成了"摆放没变"。详见 s_layoutEpoch 的注释。
        // 第二道同样是为了补洞（2026-09-30）：ArrangeOverride 的输入不只是槽位，
        // 还有子视图的 DesiredSize；"测量变了但这个节点槽位没变"时早退，
        // 会让后代停在旧摆放上。详见 _arrangeStale 的注释与实测记录。
        if (_isArrangeValid && !_arrangeStale && _arrangeSlot == rect && _arrangedEpoch == s_layoutEpoch) return;

        _arranging = true;
        _isArrangeValid = false;
        var revision = _arrangeRevision;
        var epoch = s_layoutEpoch;
        try
        {
            _arrangeSlot = rect;
            _arrangedEpoch = s_layoutEpoch;

            // 本节点这一趟真的重排了：把"测量变过"的标记清掉。后代的标记各自清 ——
            // 它们的槽位若也因此而变，会照常重排；若没变，则靠自己的标记重排。
            _arrangeStale = false;
            // 先把父容器给的槽位扣掉 Margin 得到 inner slot，再在 inner slot 内做对齐。
            var aligned = ApplyAlignment(rect.Deflate(Margin));

            var geometryChanged = !_layoutRect.Equals(aligned);
            _layoutRect = aligned;

            // 先把自己摆好，再安排子视图 —— 顺序反了会让子视图拿到未初始化的父容器。
            Handler?.Invoke(LayoutCommands.SetFrame, aligned);
            ArrangeOverride(new Size(aligned.Width, aligned.Height));
            _isArrangeValid = _isMeasureValid && revision == _arrangeRevision && epoch == s_layoutEpoch;
            _arrangeStale |= !_isArrangeValid;
            if (geometryChanged) LayoutChanged?.Invoke(this, EventArgs.Empty);
        }
        finally { _arranging = false; }
    }

    /// <summary>
    /// 子类在这里安排自己的子视图（相当于 WPF 的 ArrangeOverride）。
    /// 默认实现为空 —— 叶子控件没有子视图可安排。
    /// </summary>
    protected virtual void ArrangeOverride(Size finalSize)
    {
    }

    /// <summary>
    /// 把父容器给的"槽位"按自己的对齐属性结算成实际占位：先定尺寸，再定偏移。
    ///
    /// 关键设计：对齐在<b>子视图自己身上</b>统一施加，而不是散在每个容器的
    /// <c>ArrangeOverride</c> 里。父容器的语义完全不变 —— 它只管算出槽位
    ///（Grid 的单元格、Panel 的整块、Window 的客户区）；子视图在槽位内决定
    /// 自己占多少、往哪边靠。于是 Grid / StackPanel / Panel / Window 以及任意嵌套
    /// 全部自动获得对齐能力，八个平台桥接层零改动（照旧只收一个 SetFrame）。
    ///
    /// 这一处也顺带统一了"子视图显式设了尺寸"的处理：<c>StackPanel</c> 的
    /// "尊重 DesiredSize"、<c>Grid</c> 的"单元格只作上限"，本质都是
    /// 下面这条优先级规则的特例。
    /// </summary>
    private Rect ApplyAlignment(Rect slot)
    {
        double w = ResolveAxis(slot.Width, DesiredSize.Width, Width,
                               HorizontalAlignment == HorizontalAlignment.Stretch, MinWidth, MaxWidth);
        double h = ResolveAxis(slot.Height, DesiredSize.Height, Height,
                               VerticalAlignment == VerticalAlignment.Stretch, MinHeight, MaxHeight);

        // WPF ArrangeCore (also applies to drawing elements): a Stretch view held smaller than its slot by
        // an explicit or maximum size is centred; one larger than the slot (a minimum size) starts at the leading edge.
        double x = slot.X + HorizontalAlignment switch
        {
            HorizontalAlignment.Center => (slot.Width - w) * 0.5d,
            HorizontalAlignment.Right => slot.Width - w,
            HorizontalAlignment.Stretch when w < slot.Width => (slot.Width - w) * 0.5d,
            _ => 0d,
        };

        double y = slot.Y + VerticalAlignment switch
        {
            VerticalAlignment.Center => (slot.Height - h) * 0.5d,
            VerticalAlignment.Bottom => slot.Height - h,
            VerticalAlignment.Stretch when h < slot.Height => (slot.Height - h) * 0.5d,
            _ => 0d,
        };

        return new Rect(x, y, w, h);
    }

    /// <summary>
    /// 单轴结算：<b>显式尺寸 &gt; Stretch 填满槽位 &gt; 取自身期望值</b>（槽位始终作为上限），
    /// 最后再套上下限 / 上限。
    ///
    /// 显式尺寸排在最前，是为了与 WPF / MAUI 一致 —— "我明确要 100 宽"应当压过"默认拉伸"。
    ///
    /// <para>
    /// <b>上限先收、下限后放</b>（顺序不能反）：上限只会把视图变小、永远收在槽位内；
    /// 下限是框架里<b>唯一能突破槽位</b>的规则，它的语义就是"别把我压得比这更小"。
    /// 两者冲突时按 WPF 的 <c>Max(min, Min(max, value))</c> 让下限赢。
    /// </para>
    /// </summary>
    private static double ResolveAxis(double slotLength, double desiredLength, double explicitLength,
                                      bool stretch, double minLength, double maxLength)
    {
        double resolved;
        if (explicitLength > 0d) resolved = Math.Min(explicitLength, slotLength);
        else if (stretch) resolved = slotLength;
        else resolved = Math.Min(slotLength, desiredLength);

        return ClampAxis(resolved, minLength, maxLength);
    }

    /// <summary>
    /// 把单轴尺寸钳进 <c>[min, max]</c>（任一侧为 0 表示该侧不设）。
    /// <see cref="Measure"/> 与 <see cref="ApplyAlignment"/> 共用这一份 ——
    /// 两处的顺序必须一致，否则"期望尺寸"与"最终占位"会打架。
    /// </summary>
    private static double ClampAxis(double value, double minLength, double maxLength)
    {
        // 上限先收（不允许它把值撑大），下限后放（可以突破槽位）。
        if (maxLength > 0d && maxLength < value) value = maxLength;
        if (minLength > 0d && minLength > value) value = minLength;
        return value;
    }

    // ---- 命中测试（入口契约见 IHitTest；算法只有一个家，在 PointerHitTest）----
    //
    // 落在这里而不是各自落在 Panel / Window 上：所有真实视图都继承 View，
    // 于是一次实现覆盖全部（Panel 一族、Button、Window…），不会出现"某个容器忘了接"。
    //
    // ⚠️ **必须是显式实现**，不能写成 public 实例方法。IHitTest.HitTest 与
    //    PointerHitTest 上的扩展方法同名，若这里公开一个 HitTest 实例方法，则
    //    `view.HitTest(x, y)` 的解析结果会随 view 的**静态类型**而变 ——
    //    静态类型是 View 时命中实例方法、是 IVirtualView 时命中扩展方法。
    //    两者行为一致（都委托到 PointerHitTest），但"同一次调用两种解释"是隐患：
    //    将来谁改了其中一条路径，就会得到"换个变量声明类型结果就变了"的现象。
    //    显式实现让调用侧永远只有一条路（扩展方法），而桥的 `is IHitTest` 判定照常成立。

    /// <inheritdoc />
    IPointerTarget? IHitTest.HitTest(double x, double y) => PointerHitTest.HitTest(this, x, y);

    public void InvalidateMeasure()
    {
        _measureRevision++; _arrangeRevision++;

        _isMeasureValid = false;
        _isArrangeValid = false;

        if (_initializationDepth != 0) { _layoutRequested = true; return; }

        if (LayoutParent is { } parentView)
            parentView.InvalidateMeasure();
        else
            PerformLayout();
    }

    public void InvalidateArrange()
    {
        _arrangeRevision++;

        _isArrangeValid = false;

        if (_initializationDepth != 0) { _layoutRequested = true; return; }

        if (LayoutParent is { } parentView)
            parentView.InvalidateArrange();
        else
            PerformLayout();
    }

    /// <summary>
    /// 显示密度（DPI / 屏幕缩放）变了 —— 把整棵树的 Arrange 结果<b>重新下发一遍</b>。
    ///
    /// <para>
    /// <b>为什么 Core 必须提供这个入口</b>：Core 的布局是<b>逻辑像素</b>，密度变化<b>不改变</b>
    /// 逻辑布局——所以"布局本身没问题"；但平台侧要把它<b>编码成各自的单位</b>：
    /// WinForms 编成物理像素、Android 编成 dp、GTK/Wasm 本身即逻辑单位。
    /// 编码方式变了而逻辑结果没变，Core 是<b>感知不到</b>的（它的输入一个字节都没变），
    /// 只有平台知道。所以由平台在观察到密度变化后调用本方法，Core 负责重放。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不能靠 <see cref="InvalidateMeasure"/> 自己发现</b>：平台把新客户区回写成
    /// <c>ClientWidth</c> 时，值常与上一趟<b>逐位相同</b>（OS 的建议矩形就是为"逻辑尺寸不变"
    /// 而算的），<c>SetValue</c> 的相等短路会吃掉这次失效 —— 一切看起来都"没变"。
    /// 而 <see cref="Arrange"/> 又会因为槽位没变而早退。两道闸门叠在一起，
    /// 结果就是子控件停在旧密度的物理帧上：升缩放时窗口变大而内容偏小，
    /// 降缩放时窗口变小而内容溢出被裁（"按钮绘制不全"）。
    /// </para>
    ///
    /// <para>
    /// <b>调用时机</b>：平台必须<b>在它自己把新的尺寸/字体都落定之后</b>再调。
    /// 例如 WinForms 桥上 WinForms 会在 <c>DpiChanged</c> 事件<b>之后</b>才应用建议矩形
    /// 并换算字体（<c>ContainerControl.ScaleContainerForDpi</c>），同步重排会拿旧尺寸、
    /// 旧字体算一遍。
    /// </para>
    ///
    /// <para>
    /// <b>只在布局根上调用有意义</b>（<see cref="IWindow"/>）：非根视图上调用会向上冒泡，
    /// 由根触发那一趟完整布局。整棵树的重放是靠 <see cref="Arrange"/> 里的纪元比较
    /// 自然发生的，<b>不做树遍历</b>。
    /// </para>
    /// </summary>
    public void InvalidateLayoutForDensityChange()
    {
        s_layoutEpoch++;
        _measureRevision++; _arrangeRevision++;

        // 本节点的两道有效性也要就地清掉：若平台直接调在根上，PerformLayout 必须真的跑一趟。
        _isMeasureValid = false;
        _isArrangeValid = false;

        if (_initializationDepth != 0) { _layoutRequested = true; return; }

        if (LayoutParent is { } parentView)
            parentView.InvalidateMeasure();
        else
            PerformLayout();
    }

    /// <summary>
    /// 布局根上执行完整一趟：先 Measure 再 Arrange。
    ///
    /// Outside BeginInit/EndInit, layout remains synchronous. Callback invalidations are coalesced
    /// without recursive layout; at most one additional stabilization pass runs in the same call.
    /// </summary>
    private void PerformLayout()
    {
        _layoutRequested = true;
        if (_initializationDepth != 0 || _layoutRunning || _measuring || _arranging) return;
        _layoutRunning = true;
        try
        {
            for (var pass = 0; pass < 2 && _layoutRequested; pass++)
            {
                _layoutRequested = false;
                var available = GetAvailableSize();
                Measure(available.Width, available.Height);
                Arrange(new Rect(0d, 0d, DesiredSize.Width, DesiredSize.Height));
            }
        }
        finally { _layoutRunning = false; }
    }

    public event EventHandler? SizeChanged;
    public event EventHandler? Loaded;
    public event EventHandler? Unloaded;

    public void OnLoaded()
    {
        Loaded?.Invoke(this, EventArgs.Empty);  
    }

    public void OnSizeChanged()
    {
        SizeChanged?.Invoke(this, EventArgs.Empty);
    }

    public void OnUnloaded()
    {
        Unloaded?.Invoke(this, EventArgs.Empty);
    }

    // 「平台已就绪」（PlatformInitialized / IsPlatformInitialized / OnPlatformInitialized）
    // **不在这里**：它只对原生窗口成立 —— 八个桥的上报点全部是窗口视图，没有例外
    //（`ViewHandler<IWindow, …>` 与 `mainView is IWindow windowView`）。所以它由 Window
    // 实现，契约见 IPlatformInitialized。
    //
    // 这里曾挂过一份"由 View 实现 + 顺虚拟树级联给全部控件"的方案（2026-09-30 移除）：
    // 级联能让控件也收到事件，但那是 Core 单方面推销下去的 —— 平台侧从来没有"这个控件
    // 活了"这个信号，于是"谁实现谁就有"这句话对 View 族是不成立的。收窄到 Window 之后，
    // 契约描述的就是平台真实存在的那一个时刻。完整取舍见接口注释。

    // ---- 原生平台元素绑定变化（契约见 PlatformChanged 的注释）----

    /// <summary>
    /// 原生平台元素<b>已经产生并绑好</b>（绑定被摘掉时再报一次）。
    ///
    /// <para>
    /// <b>它不是 <c>Window.PlatformInitialized</c></b>，两者是"元素存在"与"元素活了"的区别：
    /// 本事件在视图<b>构造期</b>就会触发（原生元素由 <c>MxObject</c> 构造函数里的
    /// <c>SetVirtualView</c> 创建），所以<b>首次触发时必然还没有订阅者</b> —— 这也是它
    /// 与就绪事件最大的不同：就绪可以被"事后查询"（<c>Window.IsPlatformInitialized</c>），
    /// 而绑定这件事的可查状态是 <c>Handler</c> / <c>Handler.PlatformView</c>（已是公共面）。
    /// </para>
    ///
    /// <para>
    /// <b>触发时机是"属性映射之后"</b>：处理器里读到的原生元素已经按当前属性配好了，
    /// 可以安全地拿它做平台专属的事（改原生属性、挂原生事件）。若把时机放在映射之前，
    /// 调用方的改动会被紧随其后的映射覆盖掉。
    /// </para>
    ///
    /// <para>
    /// <b>谁能等到它</b>：正常构造路径下一次都等不到（见上）。能等到的是<b>重新绑定</b>：
    /// 换 handler、以及将来的重建路径。<b>它可重复、无新值</b>（与
    /// <c>SizeChanged</c> / <c>ParentChanged</c> 同一族约定）：回调里读
    /// <c>Handler?.PlatformView</c> 拿当前状态，为 <c>null</c> 即表示绑定被摘掉。
    /// </para>
    /// </summary>
    public event EventHandler? PlatformChanged;

    /// <summary>
    /// 由装配原生元素的那一侧调用（Core 的 handler 装配 / 拆卸路径）。
    /// <b>不幂等、不去重</b> —— 它报的是"发生了变化"，每次变化都该报。
    /// </summary>
    public void OnPlatformChanged()
    {
        if (Handler is not null && GetValue(NativeThemeScope.VariantProperty) is not null) NativeThemeScope.Apply(this);
        PlatformChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---- 焦点（状态机与迁移逻辑；契约见 IView.Focus / OnGotFocus 的注释）----

    // 焦点是进程级唯一事实（同一时刻只有一把键盘），所以静态存放，与 WPF 的
    // Keyboard.FocusedElement 同构。只在 Core 程序集内部可见 —— Controls 侧
    // 通过受保护的只读入口读取，并验证祖先是否属于自己的窗口。
    internal static View? CurrentlyFocusedView;
    // Explicit focus intent differs from native fallback when a focused child is
    // hidden/destroyed. Popup handoff may restore past the latter, never the former.
    internal static long FocusRequestVersion;

    /// <summary>Current native focus record; callers must verify membership in their own window.</summary>
    protected static View? CurrentFocusedView => CurrentlyFocusedView;

    // internal 级别：FocusHelper（本程序集）迁移状态时要直接写，不让子类重写语义。
    internal bool IsFocusedState;

    /// <inheritdoc />
    public bool IsFocused => IsFocusedState;

    /// <inheritdoc />
    public bool Focus()
    {
        // 不可聚焦的视图不接焦点请求 —— 返回 false，不抛（与 WPF 同语义）。
        // 不做"是否已在树上"的守卫：视图还没连 handler 时 Core 侧迁移照常完成，
        // 平台同步（Invoke）是静默 no-op；等 handler 连上后原生焦点由平台回执收敛。
        if (!Focusable || IsDisposed) return false;

        unchecked { FocusRequestVersion++; }
        FocusState.Apply(this, notifyPlatform: true);
        return true;
    }

    /// <inheritdoc />
    public void OnGotFocus(EventArgs e)
    {
        if (IsDisposed) return;
        // 平台是焦点事实的来源：这里不做 Focusable 校验（原生控件被点了就是被点了，
        // Core 再拒绝只会造成两边状态打架），只做幂等收敛 + 状态迁移。
        FocusState.Apply(this, notifyPlatform: false);
    }

    /// <inheritdoc />
    public void OnLostFocus(EventArgs e)
    {
        if (!IsFocusedState) return; // 幂等：本来就不持有焦点，无事可做。

        IsFocusedState = false;
        if (ReferenceEquals(CurrentlyFocusedView, this)) CurrentlyFocusedView = null;
        LostFocus?.Invoke(this, e);
    }

    /// <inheritdoc />
    public event EventHandler? GotFocus;

    /// <inheritdoc />
    public event EventHandler? LostFocus;

    // ---- 键盘事件（路由由 Window.OnKeyDown 驱动；本类只负责触发）----
    //
    // 这两个方法是 virtual 的：Window 要覆写它们来做"焦点视图 → 冒泡 → 窗口级"的路由，
    // 而窗口级事件本身仍是**下面这两个事件字段**（继承来的那一份）。
    // ⚠️ 别在 Window 里另起 KeyDown / KeyUp 事件字段 —— 那会让"经 IView 订阅的处理器
    // 永远不触发"（基类字段与派生字段各存一份订阅），编译器只给一条 CS0108 隐藏警告。

    /// <inheritdoc />
    /// <remarks>Called directly (not through the window's routing), the view first offers the key to its own
    /// <see cref="InputBindings"/>, once per key, as the window does before each view's handling.</remarks>
    public virtual void OnKeyDown(KeyEventArgs e) { if (!PreprocessKey(e, own: true)) KeyDown?.Invoke(this, e); }
    /// <summary>Raises <see cref="KeyDown"/> without offering the key to the bindings (the window orders those itself).</summary>
    internal void RaiseKeyDown(KeyEventArgs e) => KeyDown?.Invoke(this, e);

    /// <inheritdoc />
    public virtual void OnKeyUp(KeyEventArgs e) => KeyUp?.Invoke(this, e);

    /// <inheritdoc />
    public event EventHandler<KeyEventArgs>? KeyDown;

    /// <inheritdoc />
    public event EventHandler<KeyEventArgs>? KeyUp;

    // ---- 隧道阶段（Avalonia 式）：窗口先从自身向焦点视图逐层调用隧道处理器，再做窗口级行为与冒泡 ----
    private List<(EventHandler<KeyEventArgs> Handler, bool Down, bool HandledEventsToo)>? _tunnelKeyHandlers;

    /// <summary>Adds a key-down handler for the given phases (Avalonia-style): <see cref="DrawControls.DrawingRoutingStrategy.Tunnel"/>
    /// runs from the window down to the focused view before the window's own defaults (Tab traversal, full-screen Escape)
    /// and before any view's handling; <see cref="DrawControls.DrawingRoutingStrategy.Bubble"/> is the <see cref="KeyDown"/> event.</summary>
    public IDisposable AddKeyDownHandler(EventHandler<KeyEventArgs> handler, DrawControls.DrawingRoutingStrategy routes, bool handledEventsToo = false)
        => AddKeyHandler(handler, routes, true, handledEventsToo);
    public IDisposable AddKeyUpHandler(EventHandler<KeyEventArgs> handler, DrawControls.DrawingRoutingStrategy routes, bool handledEventsToo = false)
        => AddKeyHandler(handler, routes, false, handledEventsToo);

    private IDisposable AddKeyHandler(EventHandler<KeyEventArgs> handler, DrawControls.DrawingRoutingStrategy routes, bool down, bool handledEventsToo)
    {
        if (handler is null) throw new ArgumentNullException(nameof(handler));
        if ((routes & (DrawControls.DrawingRoutingStrategy.Tunnel | DrawControls.DrawingRoutingStrategy.Bubble)) == 0 || (routes & DrawControls.DrawingRoutingStrategy.Direct) != 0)
            throw new ArgumentOutOfRangeException(nameof(routes));
        var tunnel = (routes & DrawControls.DrawingRoutingStrategy.Tunnel) != 0; var bubble = (routes & DrawControls.DrawingRoutingStrategy.Bubble) != 0;
        var entry = (handler, down, handledEventsToo);
        if (tunnel) (_tunnelKeyHandlers ??= new()).Add(entry);
        if (bubble) { if (down) KeyDown += handler; else KeyUp += handler; }
        return new KeyHandlerLease(() =>
        {
            if (tunnel) _tunnelKeyHandlers?.Remove(entry);
            if (bubble) { if (down) KeyDown -= handler; else KeyUp -= handler; }
        });
    }
    private sealed class KeyHandlerLease(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;
        public void Dispose() { var action = _dispose; _dispose = null; action?.Invoke(); }
    }
    /// <summary>Runs this view's tunnel-phase key handlers.</summary>
    internal void RaiseTunnelKey(KeyEventArgs e, bool down)
    {
        if (_tunnelKeyHandlers is not { Count: > 0 } || IsDisposed) return;
        foreach (var (handler, isDown, handledToo) in _tunnelKeyHandlers.ToArray())
            if (isDown == down && (!e.Handled || handledToo)) handler(this, e);
    }

    // Core 内部的焦点迁移器：把"清旧 + 置新 + 触发事件 + （可选）通知平台"收敛到一处。
    // internal 是因为 View.Focus / OnGotFocus 都在本程序集里调用它；
    // Controls 侧（Tab 遍历）走公共 Focus()，不需要它。
    internal static class FocusState
    {
        /// <summary>
        /// 把焦点迁到 <paramref name="target"/>。已在目标上时是幂等无操作。
        /// 返回是否发生了实际迁移。
        /// </summary>
        internal static bool Apply(View target, bool notifyPlatform)
        {
            if (ReferenceEquals(CurrentlyFocusedView, target))
            {
                // 已是焦点：状态层无事；但平台侧可能还没跟上（如程序化 Focus()
                // 早于 handler 连接），所以通知照发 —— 平台侧自己的幂等兜底。
                if (notifyPlatform) target.Handler?.Invoke(nameof(IView.Focus));
                if (ReferenceEquals(CurrentlyFocusedView, target)) Input.WindowTextInputFocus.NativeFocusChanged(target);
                return false;
            }

            View? previous = CurrentlyFocusedView;

            // 先清旧再置新：订阅方看到的事件顺序与 WPF 一致（旧 LostFocus 先于新 GotFocus）。
            if (previous is not null)
            {
                previous.IsFocusedState = false;
                CurrentlyFocusedView = null;
                previous.LostFocus?.Invoke(previous, EventArgs.Empty);
            }

            target.IsFocusedState = true;
            CurrentlyFocusedView = target;
            target.GotFocus?.Invoke(target, EventArgs.Empty);
            if (ReferenceEquals(CurrentlyFocusedView, target)) Input.WindowTextInputFocus.NativeFocusChanged(target);

            // Core 侧迁移完成后才让平台挪原生焦点（顺序不可反：平台回执经 OnGotFocus
            // 进来时状态已就位，天然幂等）。
            if (notifyPlatform) target.Handler?.Invoke(nameof(IView.Focus));

            return true;
        }
    }

    protected override void OnDispose(bool disposing)
    {
        if (disposing)
        {
            try { OnLostFocus(EventArgs.Empty); }
            finally { ReleaseInputBindings(); }
        }
        _measureHandler = null;
        _hasMeasureConstraint = false;
        _layoutRequested = false;
    }
}
