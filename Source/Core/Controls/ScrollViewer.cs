using System;

using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>
/// 滚动容器：视口固定、内容可以比视口大，多出来的部分靠滚动看。
///
/// <para>
/// <b>它继承 <see cref="Panel"/> 而不是另起炉灶</b>：于是"一个容器 handler"的既有路由、
/// <c>Children</c> 的父子维护、<c>Padding</c> 的语义全部复用，
/// 框架里不会出现第二种容器范式。
/// </para>
///
/// <para>
/// <b>它打破的唯一一条既有约定是"内容可以超出"</b>：所有普通容器都写着
/// <c>if (w &gt; constraint.Width) w = constraint.Width;</c>（只能收缩）。
/// 本类把两个尺寸拆开存 —— <b>上报给父容器的是视口</b>（仍钳在约束内），
/// <b>另存一份内容尺寸</b>（<see cref="ExtentWidth"/> / <see cref="ExtentHeight"/>，不受约束）。
/// 子视图在 <c>ArrangeOverride</c> 里按<b>内容尺寸</b>落位，于是"内容比视口大"第一次变得可表达。
/// </para>
///
/// <para>
/// <b>子视图的坐标系是「内容坐标」</b>：子视图的 <see cref="IView.LayoutRect"/> 从 (0,0) 起算、
/// 尺寸是内容尺寸，<b>不随偏移变化</b>。平移由平台负责（这正是"用原生滚动容器"的题中之意）。
/// 于是改一次 offset 只需下发一次偏移，不必重跑整棵子树的布局。
/// </para>
/// </summary>
public class ScrollViewer : Panel, IScrollViewer
{
    // 最近一次测量得到的内容尺寸与视口尺寸。二者分开存是本类存在的理由（见类型注释）。
    Size _extent;
    Size _viewport;

    /// <summary>
    /// 平台实测的**有效视口**（见 <see cref="IScrollViewer.EffectiveViewportWidth"/>）。
    /// 宽或高为 <c>0</c> 表示"平台没报过 / 已撤下"，此时退回 <see cref="_viewport"/>。
    ///
    /// <para>
    /// ★★ <b>Core 不主动作废它</b>（2026-10-01 实测教训）：一开始的规则是"布局槽位一变就作废"，
    /// 结果是**报告永久丢失** —— 平台不会为了"槽位变了"再报一次
    /// （当时在 GTK3 的 <c>Viewport.SizeAllocated</c> 上实测：订阅后 2.5 秒内 **0 次**），
    /// 于是 Core 清掉之后再没人报，有效视口恒为 0。
    /// 正确分工是：<b>平台负责在它自己那边变化时重报</b>（WinForms <c>ClientSizeChanged</c> /
    /// Wasm 写完内容尺寸之后再读一次 <c>clientWidth</c>），Core 只负责原样接受与裁决。
    /// </para>
    /// </summary>
    Size _effectiveViewport;

    /// <summary>
    /// 防重入闸门：<c>true</c> 表示"这次赋值是平台回灌进来的，不要再下发给平台"。
    ///
    /// <para>
    /// 没有它就会形成 <c>Core → 平台 → Core</c> 的死循环：
    /// Core 下发偏移 → 平台滚动 → 触发原生滚动事件 → 桥上报 → Core 认为"值变了"又下发一次。
    /// 这个形状与 <see cref="BindableObject"/> 的 <c>IsSetting</c> 是同一件事，
    /// 只是它要跨"属性系统 → 平台 → 回来"这一圈，所以放在本类里。
    /// </para>
    /// </summary>
    bool _applyingFromPlatform;
    int _offsetUpdateDepth;

    // —— 偏移 ——

    /// <summary>
    /// 视口在内容里的横向位置。默认 <c>0</c>。
    ///
    /// <para>
    /// <b>两条写路径，语义不同</b>：
    /// <list type="bullet">
    /// <item><b>用户直接赋值</b> —— 走依赖属性的常规转发，会下发到平台（等价于程序化滚动）。
    /// 但<b>不做钳制</b>，因为此时 Extent / Viewport 可能还没测量出来；
    /// 需要钳制请调 <see cref="ScrollTo"/>。</item>
    /// <item><b>平台回灌</b>（<see cref="OnScrollOffsetChanged"/>）—— 置
    /// <c>_applyingFromPlatform</c>，<b>不再下发回平台</b>（平台已经是这个值了）。</item>
    /// </list>
    /// </para>
    /// </summary>
    public static readonly BindableProperty<ScrollViewer, double> HorizontalOffsetProperty =
        BindableProperty<ScrollViewer, double>.Create(
            nameof(HorizontalOffset),
            defaultValue: 0d);

    /// <inheritdoc cref="HorizontalOffsetProperty" />
    public double HorizontalOffset
    {
        get => GetValue(HorizontalOffsetProperty);
        set => SetValue(HorizontalOffsetProperty, value);
    }

    /// <inheritdoc cref="HorizontalOffsetProperty" />
    public static readonly BindableProperty<ScrollViewer, double> VerticalOffsetProperty =
        BindableProperty<ScrollViewer, double>.Create(
            nameof(VerticalOffset),
            defaultValue: 0d);

    /// <inheritdoc cref="VerticalOffsetProperty" />
    public double VerticalOffset
    {
        get => GetValue(VerticalOffsetProperty);
        set => SetValue(VerticalOffsetProperty, value);
    }

    // —— 滚动条 ——

    /// <summary>
    /// 横向滚动条策略。默认 <see cref="ScrollBarVisibility.Auto"/> ——
    /// 与八个平台的原生默认一致（"不干预"原则：框架不主动改变平台的既有观感）。
    /// </summary>
    public static readonly BindableProperty<ScrollViewer, ScrollBarVisibility> HorizontalScrollBarVisibilityProperty =
        BindableProperty<ScrollViewer, ScrollBarVisibility>.Create(
            nameof(HorizontalScrollBarVisibility),
            defaultValue: ScrollBarVisibility.Auto);

    /// <inheritdoc cref="HorizontalScrollBarVisibilityProperty" />
    public ScrollBarVisibility HorizontalScrollBarVisibility
    {
        get => GetValue(HorizontalScrollBarVisibilityProperty);
        set => SetValue(HorizontalScrollBarVisibilityProperty, value);
    }

    /// <inheritdoc cref="HorizontalScrollBarVisibilityProperty" />
    public static readonly BindableProperty<ScrollViewer, ScrollBarVisibility> VerticalScrollBarVisibilityProperty =
        BindableProperty<ScrollViewer, ScrollBarVisibility>.Create(
            nameof(VerticalScrollBarVisibility),
            defaultValue: ScrollBarVisibility.Auto);

    /// <inheritdoc cref="VerticalScrollBarVisibilityProperty" />
    public ScrollBarVisibility VerticalScrollBarVisibility
    {
        get => GetValue(VerticalScrollBarVisibilityProperty);
        set => SetValue(VerticalScrollBarVisibilityProperty, value);
    }

    // —— 尺寸（只读，由测量得出）——

    /// <inheritdoc cref="IScrollViewer.ExtentWidth" />
    public double ExtentWidth => _extent.Width;

    /// <inheritdoc cref="IScrollViewer.ExtentWidth" />
    public double ExtentHeight => _extent.Height;

    /// <inheritdoc cref="IScrollViewer.ViewportWidth" />
    public double ViewportWidth => _viewport.Width;

    /// <inheritdoc cref="IScrollViewer.ViewportWidth" />
    public double ViewportHeight => _viewport.Height;

    /// <inheritdoc cref="IScrollViewer.EffectiveViewportWidth" />
    public double EffectiveViewportWidth => _effectiveViewport.Width;

    /// <inheritdoc cref="IScrollViewer.EffectiveViewportWidth" />
    public double EffectiveViewportHeight => _effectiveViewport.Height;

    /// <summary>
    /// 裁决"可滚量"与偏移钳制时用的视口：平台报过就用它，否则用布局槽位。
    ///
    /// <para>
    /// <c>0</c> 视为"没报"（<see cref="OnViewportChanged"/> 也允许用它撤下报告），
    /// 于是两个方向各自独立判断 —— 只报了高度也能用。
    /// </para>
    /// </summary>
    double ClampViewportWidth => _effectiveViewport.Width > 0d ? _effectiveViewport.Width : _viewport.Width;

    /// <inheritdoc cref="ClampViewportWidth" />
    double ClampViewportHeight => _effectiveViewport.Height > 0d ? _effectiveViewport.Height : _viewport.Height;

    /// <inheritdoc cref="IScrollViewer.ScrollOffsetChanged" />
    public event EventHandler? ScrollOffsetChanged;

    /// <summary>
    /// 测量：上报<b>视口</b>尺寸（仍钳到约束），同时另存<b>内容</b>尺寸（不钳）。
    ///
    /// <para>
    /// <b>子视图用无穷约束测量</b> —— 这是本方法与 <see cref="Panel"/> 唯一的实质差异。
    /// 若仍按视口约束去量子视图，内容会被压成视口那么大，滚动范围永远是 0。
    /// </para>
    /// </summary>
    protected override Size MeasureOverride(Size constraint)
    {
        var inner = constraint.Deflate(Padding);

        double maxWidth = 0d;
        double maxHeight = 0d;

        foreach (var child in Children)
        {
            if (child is not IView view) continue;

            // 无约束测量：内容尺寸必须与视口无关。
            view.Measure(double.PositiveInfinity, double.PositiveInfinity);
            maxWidth = Math.Max(maxWidth, view.DesiredSize.Width);
            maxHeight = Math.Max(maxHeight, view.DesiredSize.Height);
        }

        var oldExtent = _extent;
        _extent = new Size(maxWidth + Padding.Horizontal, maxHeight + Padding.Vertical);

        // 视口：与其它容器一样，显式设了尺寸就用设定值，否则吃满约束，并钳到约束内。
        double w = Width > 0d ? Width : constraint.Width;
        double h = Height > 0d ? Height : constraint.Height;
        if (w > constraint.Width) w = constraint.Width;
        if (h > constraint.Height) h = constraint.Height;
        if (w < 0d) w = 0d;
        if (h < 0d) h = 0d;

        // "内容尺寸 / 视口"是本控件新增的通道（普通容器没有"内容比自己大"这回事），
        // 变了就得显式通知一次 —— 平台靠它去设原生滚动范围。
        if (oldExtent.Width != _extent.Width || oldExtent.Height != _extent.Height)
        {
            Handler?.UpdateValue(nameof(IScrollViewer.ExtentWidth));
            Handler?.UpdateValue(nameof(IScrollViewer.ExtentHeight));
        }

        UpdateViewport(w, h);

        // Grid's natural-size pass is not a real viewport. Return the content size on
        // unbounded axes, without publishing infinity or erasing the accepted offset.
        return new Size(IsFinite(w) ? w : _extent.Width, IsFinite(h) ? h : _extent.Height);
    }

    /// <summary>
    /// 排布：子视图按<b>内容尺寸</b>落位（内容坐标系，起点在 Padding 处）。
    ///
    /// <para>
    /// 注意传的是 <c>_extent</c> 而不是 <c>finalSize</c> ——
    /// 子视图要拿到"内容有多大"的空间，而不是"视口有多大"，否则内容又被压回视口。
    /// </para>
    /// </summary>
    protected override void ArrangeOverride(Size finalSize)
    {
        // Also support an unconstrained Measure followed directly by a finite Arrange.
        UpdateViewport(finalSize.Width, finalSize.Height);
        var content = new Rect(
            Padding.Left,
            Padding.Top,
            Math.Max(0d, _extent.Width - Padding.Horizontal),
            Math.Max(0d, _extent.Height - Padding.Vertical));

        foreach (var child in Children)
        {
            if (child is not IView view) continue;
            view.Arrange(content);
        }
    }

    static bool IsFinite(double value) => !double.IsInfinity(value) && !double.IsNaN(value);

    void UpdateViewport(double width, double height)
    {
        var finiteWidth = IsFinite(width);
        var finiteHeight = IsFinite(height);
        var oldViewport = _viewport;
        _viewport = new Size(finiteWidth ? width : oldViewport.Width,
            finiteHeight ? height : oldViewport.Height);
        if (oldViewport.Width != _viewport.Width || oldViewport.Height != _viewport.Height)
        {
            Handler?.UpdateValue(nameof(IScrollViewer.ViewportWidth));
            Handler?.UpdateValue(nameof(IScrollViewer.ViewportHeight));
        }
        // Only a resolved axis may clamp offsets. Real content shrink/viewport growth
        // still corrects offsets, even when programmatic scrolling is disabled.
        SetOffsets(
            finiteWidth ? ClampOffset(HorizontalOffset, ExtentWidth, ClampViewportWidth) : HorizontalOffset,
            finiteHeight ? ClampOffset(VerticalOffset, ExtentHeight, ClampViewportHeight) : VerticalOffset,
            fromPlatform: false);
    }

    /// <inheritdoc cref="IScrollViewer.OnScrollOffsetChanged" />
    public void OnScrollOffsetChanged(double horizontalOffset, double verticalOffset)
        => SetOffsets(horizontalOffset, verticalOffset, fromPlatform: true);

    /// <inheritdoc cref="IScrollViewer.ScrollTo" />
    public void ScrollTo(double horizontalOffset, double verticalOffset)
    {
        // Disabled 的一半语义（"连程序化滚动也不行"）在 Wasm 上平台做不到
        // （overflow:hidden 仍可被脚本滚动），所以这一半必须由 Core 拦住。
        if (HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled) horizontalOffset = HorizontalOffset;
        if (VerticalScrollBarVisibility == ScrollBarVisibility.Disabled) verticalOffset = VerticalOffset;

        SetOffsets(
            ClampOffset(horizontalOffset, ExtentWidth, ClampViewportWidth),
            ClampOffset(verticalOffset, ExtentHeight, ClampViewportHeight),
            fromPlatform: false);
    }

    /// <inheritdoc cref="IScrollViewer.BringIntoView" />
    public void BringIntoView(Rect contentBounds)
    {
        ScrollViewport.ValidateBounds(contentBounds);
        ScrollTo(
            ScrollViewport.VisibleOffset(HorizontalOffset, ClampViewportWidth, contentBounds.Left, contentBounds.Right),
            ScrollViewport.VisibleOffset(VerticalOffset, ClampViewportHeight, contentBounds.Top, contentBounds.Bottom));
    }

    /// <inheritdoc cref="IScrollViewer.OnViewportChanged" />
    public void OnViewportChanged(double width, double height)
    {
        // 非法值（NaN / ∞ / ≤0）= "撤下报告"，退回按布局槽位算 —— 见接口注释。
        if (!(width > 0d) || !(height > 0d)
            || double.IsNaN(width) || double.IsNaN(height)
            || double.IsInfinity(width) || double.IsInfinity(height))
        {
            width = 0d;
            height = 0d;
        }

        if (width == _effectiveViewport.Width && height == _effectiveViewport.Height) return;
        _effectiveViewport = new Size(width, height);

        // 视口缩小 ⇒ 旧偏移可能已越界。与"布局收缩"同一处置：
        // 不走 ScrollTo（Disabled 会拦住用户滚动，但不该拦住这次校正）。
        SetOffsets(
            ClampOffset(HorizontalOffset, ExtentWidth, ClampViewportWidth),
            ClampOffset(VerticalOffset, ExtentHeight, ClampViewportHeight),
            fromPlatform: false);
    }

    void SetOffsets(double horizontalOffset, double verticalOffset, bool fromPlatform)
    {
        var oldH = HorizontalOffset;
        var oldV = VerticalOffset;
        var wasApplyingFromPlatform = _applyingFromPlatform;
        _offsetUpdateDepth++;
        _applyingFromPlatform = fromPlatform;
        try
        {
            SetValue(HorizontalOffsetProperty, horizontalOffset);
            SetValue(VerticalOffsetProperty, verticalOffset);
        }
        finally
        {
            _applyingFromPlatform = wasApplyingFromPlatform;
            _offsetUpdateDepth--;
        }

        // 两个方向一起更新时只发一次，订阅方读到的是已经提交的最终状态。
        if (_offsetUpdateDepth == 0 && (HorizontalOffset != oldH || VerticalOffset != oldV))
            ScrollOffsetChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 把偏移夹到 <c>[0, extent − viewport]</c>。<c>NaN</c> 归零 ——
    /// 上游拿到未测量的尺寸时算得出 NaN，让它流到平台会让原生控件进入未定义状态。
    /// </summary>
    static double ClampOffset(double value, double extent, double viewport)
    {
        if (double.IsNaN(value)) return 0d;

        var max = Math.Max(0d, extent - viewport);
        if (value < 0d) return 0d;
        return value > max ? max : value;
    }

    /// <summary>
    /// 偏移的变更闸门：平台回灌进来的那一趟<b>不下发回平台</b>。
    ///
    /// <para>
    /// 与 <c>Button</c> 拦 <c>IsEnabled</c> 是同一手法（"基类你别发，这一趟我来定"），
    /// 差别只是 <c>Button</c> 拦完还要自己补发一次合成值，
    /// 而这里<b>什么都不补</b> —— 平台已经就是这个偏移了。
    /// </para>
    /// </summary>
    protected override void OnBindablePropertyValueChanged(
        BindableProperty property, object? oldValue, object? newValue)
    {
        if (_applyingFromPlatform
            && (property == HorizontalOffsetProperty || property == VerticalOffsetProperty))
        {
            return;
        }

        base.OnBindablePropertyValueChanged(property, oldValue, newValue);

        // 直接设置偏移属性（含绑定写入）也属于程序化滚动，不应依赖原生平台回灌事件。
        if (_offsetUpdateDepth == 0
            && (property == HorizontalOffsetProperty || property == VerticalOffsetProperty))
            ScrollOffsetChanged?.Invoke(this, EventArgs.Empty);
    }
}
