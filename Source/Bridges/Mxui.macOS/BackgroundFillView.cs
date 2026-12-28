using AppKit;
using CoreAnimation;
using MicroSugar.Mxui.Apple;
using CoreGraphics;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// 承载窗口背景的填充视图：铺满整个窗口客户区、内部挂一个"背景子层"，
/// 子层的具体类型随 <see cref="Brush"/> 的形态而定。
///
/// <para>
/// <b>为什么不直接把子图层插进 <c>NSWindow.ContentView.Layer</c></b>：
/// AppKit 在 10.8 之后会把 <c>view.Layer.GeometryFlipped</c> <b>自动设成与
/// <c>view.IsFlipped</c> 一致</b>。容器的宿主 <c>MxuiContainerView</c> 把
/// <c>IsFlipped</c> 覆写成了 <c>true</c>，所以那条路的前提成立；
/// 而 <c>NSWindow.ContentView</c> 是普通的 <c>NSView</c>（<c>IsFlipped = false</c>，Y 向上），
/// 渐变会上下颠倒 —— 而本机跑不了 macOS，"到底颠没颠"只有实机能证。
/// 所以这里<b>自带一个翻转宿主</b>，让窗口与容器两条路的坐标前提完全一致，
/// 把未验证的假设压到最少。
/// </para>
///
/// <para>
/// <b>尺寸同步</b>：视图这一层用 <c>AutoresizingMask</c> 跟着窗口客户区伸缩；
/// 子图层这一层用 <c>CAAutoresizingMask</c> 跟着视图的图层伸缩 ——
/// macOS 的绑定里<b>有</b> <c>CALayer.AutoresizingMask</c>（iOS 那边没有）。
/// 但<b>不止于此</b>：<see cref="SetFrameSize"/> 里还会显式再对齐一次，
/// 与容器侧 <c>PanelHandler</c> 的做法完全一致（那里也是 <c>SetFrame</c> + <c>AutoresizingMask</c> 两道）。
/// 本机跑不了 macOS，"自动伸缩到底有没有生效"只有实机能证，多一道显式同步的代价只是一次赋值。
/// </para>
///
/// <para>
/// <b>为什么两种形态要换子层而不是共用一个</b>：<c>CAGradientLayer</c> 虽然也是
/// <c>CALayer</c> 的子类，但它的绘制由 <c>Colors</c>/<c>Locations</c>/<c>StartPoint</c>/<c>EndPoint</c>
/// 驱动，与继承来的 <c>Contents</c> 是两套互斥的内容来源，同时设上行为无定义。
/// 所以渐变用 <c>CAGradientLayer</c>、贴图用普通 <c>CALayer</c>，
/// 形态切换时把不匹配的那个换掉 —— 与容器侧 <c>PanelHandler.EnsureFillLayer</c> 同一套判据。
/// </para>
///
/// <para>
/// <b>类名从 <c>GradientFillView</c> 改成 <c>BackgroundFillView</c></b>（2026-09-16，随贴图落地）：
/// 它现在同时服务渐变与贴图两种填充，旧名字会让人以为贴图走的是另一条路。
/// </para>
/// </summary>
internal sealed class BackgroundFillView : NSView
{
    // 当前的背景子层。类型是 CALayer 而不是 CAGradientLayer ——
    // 但它可能是 CAGradientLayer（渐变）或普通 CALayer（贴图），由 EnsureFillLayer 保证匹配。
    CALayer? _fill;
    LinearGradientBrush? _linearGradient;

    public BackgroundFillView()
    {
        WantsLayer = true;

        // 跟着窗口客户区（ContentView）尺寸伸缩。
        // 注意 .NET 的 macOS 绑定里这个枚举叫 NSViewResizingMask（不是 NSAutoresizingMaskOptions，
        // 也不是 iOS 的 UIViewAutoresizing），且与管图层的 CAAutoresizingMask 是两套。
        AutoresizingMask = NSViewResizingMask.WidthSizable | NSViewResizingMask.HeightSizable;

        // 子层不在这里建：形态要到第一次 Apply 才知道，见 EnsureFillLayer。
    }

    /// <summary>
    /// 保证当前子层与所需形态匹配，不匹配就换一个。
    ///
    /// <para>
    /// <b>为什么不写成 <c>if (Layer is { } host)</c> 一把过</b>：那样在
    /// <c>Layer</c> 意外为 <c>null</c> 时会<b>静默什么都不做</b> ——
    /// 用户显式设的窗口背景会凭空消失，且没有任何征兆。
    /// 这正是本框架要消灭的那类失败模式（见 <c>IView.Background</c> 的注释：
    /// 「设背景永不抛异常」不等于「设背景可以悄悄不生效」）。
    /// 所以这里兜底自建图层，让"没有图层"这件事没有存在的余地。
    /// </para>
    /// </summary>
    void EnsureFillLayer(bool gradient)
    {
        if (_fill is { } existing && (existing is CAGradientLayer) == gradient) return;

        var host = Layer ?? (Layer = new CALayer());

        if (_fill is { } stale)
        {
            _fill = null;
            stale.RemoveFromSuperLayer();
            stale.Dispose();
        }

        var layer = gradient ? new CAGradientLayer() : new CALayer();

        // macOS 的绑定里有 CALayer.autoresizingMask（iOS 那边没有），让子层跟着宿主层尺寸伸缩。
        layer.AutoresizingMask = CAAutoresizingMask.WidthSizable | CAAutoresizingMask.HeightSizable;
        layer.Frame = NormalizedBounds();

        // 索引 0 = 最底层：在视图自身底色之上、在所有子视图的图层之下，正是"背景"的位置。
        host.InsertSublayer(layer, 0);
        _fill = layer;
    }

    /// <summary>
    /// 本视图的 bounds，但原点归零。
    ///
    /// <para>
    /// AppKit 的 <c>Bounds</c> 原点<b>可以不为零</b>（滚动等场景会挪它），
    /// 而子图层的 frame 是相对父层坐标系的。直接搬 <c>Bounds</c> 会把原点偏移也带进去 ——
    /// 本类不滚动，原点恒为零，但写成归零形式可以让这条不变式不依赖"调用方不滚动"这个外部前提。
    /// </para>
    /// </summary>
    CGRect NormalizedBounds()
    {
        var b = Bounds;
        return new CGRect(0, 0, b.Width, b.Height);
    }

    /// <summary>把 Mxui 的线性渐变写到背景子层上。几何换算见 <see cref="GradientLayers"/>。</summary>
    public void Apply(LinearGradientBrush gradient)
    {
        EnsureFillLayer(gradient: true);
        if (_fill is CAGradientLayer layer) _linearGradient = GradientLayers.Apply(layer, gradient, NormalizedBounds());
    }

    /// <summary>
    /// 径向渐变同样写进背景子层 —— 只是把图层切成径向模式。
    /// 与 iOS 那边对称。
    /// </summary>
    public void Apply(RadialGradientBrush gradient)
    {
        EnsureFillLayer(gradient: true);
        _linearGradient = null;
        if (_fill is CAGradientLayer layer) GradientLayers.Apply(layer, gradient);
    }

    /// <summary>
    /// 贴图写到普通 <c>CALayer</c> 的 <c>Contents</c> 上。
    /// 解码失败时不抛异常，图层保持空白（见 <see cref="ImageLayers.Apply"/>）。
    /// </summary>
    public void Apply(ImageBrush brush)
    {
        _linearGradient = null;
        EnsureFillLayer(gradient: false);
        if (_fill is { } layer) ImageLayers.Apply(layer, brush);
    }

    /// <summary>
    /// 视图尺寸变化时同步子图层。
    ///
    /// <para>
    /// macOS 这边没有 iOS 那样的 <c>LayoutSubviews</c> —— <c>NSView.Layout()</c> 只在
    /// <c>NeedsLayout</c> 为真时被调用，而本类不参与 Auto Layout，不会主动置位。
    /// <c>SetFrameSize</c> 才是"尺寸真的变了"的确定钩子（autoresizing 驱动的变化也会走到这里）。
    /// </para>
    /// </summary>
    public override void SetFrameSize(CGSize newSize)
    {
        base.SetFrameSize(newSize);

        AppleLinearGradientLayer.SetFrame(_fill, NormalizedBounds(), _linearGradient);
    }

    /// <summary>
    /// 按 Mxui 的坐标约定（左上原点、Y 向下）摆子图层。
    ///
    /// <para>
    /// AppKit 在 10.8 之后会把 <c>Layer.GeometryFlipped</c> <b>自动设成与本属性一致</b>，
    /// 所以这里覆写成 <c>true</c> 就够了 —— 子图层随之获得"左上原点、Y 向下"的坐标语义。
    /// <b>子图层自己不要再改 GeometryFlipped</b>：父层已经翻过，再翻一次渐变会上下颠倒。
    /// </para>
    /// </summary>
    public override bool IsFlipped => true;
}
