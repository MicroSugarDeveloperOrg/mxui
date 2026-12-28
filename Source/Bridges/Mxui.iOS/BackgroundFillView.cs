using CoreAnimation;
using MicroSugar.Mxui.Apple;
using MicroSugar.Mxui.Media;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// 承载窗口背景的填充视图：铺满整个窗口、内部挂一个"背景子层"，
/// 子层的具体类型随 <see cref="Brush"/> 的形态而定。
///
/// <para>
/// <b>为什么窗口这边要用"视图 + 子图层"，而容器那边是直接往视图的 layer 上插子层</b>：
/// 容器（<c>PanelHandler</c>）拿到的是一个由框架自己创建、尺寸由 Core 驱动的视图，
/// 尺寸变化有 <c>SetFrame</c> 这条明确的通路可挂。窗口没有 ——
/// iOS 的 <c>UIWindow</c> 恒定整屏，尺寸只在旋转等少数时刻变，没有"窗口 SetFrame"这回事。
/// 于是这里把一个<b>会自己跟着父视图伸缩</b>的填充视图交给 UIKit 管：
/// <c>AutoresizingMask</c> 负责视图本身，<see cref="LayoutSubviews"/> 负责子图层。
/// </para>
///
/// <para>
/// <b>为什么要在 LayoutSubviews 里同步子图层</b>：UIKit 的 view-based layer 由 UIKit
/// 自己维护尺寸，但<b>我们手动加的子图层不会跟着变</b>。而 iOS 的绑定里
/// <b>没有</b> <c>CALayer.AutoresizingMask</c>（只有 macOS 绑定有，编译期就会 CS0117），
/// 所以显式同步不是"多一道保险"，是唯一的一条路。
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
///
/// <para>
/// <b>坐标系为什么可以直接搬</b>：UIKit 是左上原点、Y 向下的坐标系，
/// 与 <c>CAGradientLayer</c> 的文档语义一致，也与 Mxui 的相对坐标一致 ——
/// 与容器那条路的前提相同，所以两边画出的是同一个方向。
/// </para>
/// </summary>
internal sealed class BackgroundFillView : UIView
{
    // 当前的背景子层。类型是 CALayer 而不是 CAGradientLayer ——
    // 但它可能是 CAGradientLayer（渐变）或普通 CALayer（贴图），由 EnsureFillLayer 保证匹配。
    CALayer? _fill;
    LinearGradientBrush? _linearGradient;

    public BackgroundFillView()
    {
        // 纯背景，不该参与命中测试。
        UserInteractionEnabled = false;

        // 跟着父视图（窗口）尺寸伸缩。这是在 iOS 上唯一可用的"自动跟随"手段：
        // CALayer 那一层没有 autoresizingMask（见类型注释）。
        AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;

        // 子层不在这里建：形态要到第一次 Apply 才知道，见 EnsureFillLayer。
    }

    /// <summary>
    /// 保证当前子层与所需形态匹配，不匹配就换一个。
    ///
    /// <para>
    /// <b>判据是"类型是否匹配"而不是"存不存在"</b>：连续两次设置渐变之间不该重建图层
    /// （重建会丢失图层的隐式动画状态，也是一次白白的分配），
    /// 但"渐变 → 贴图"这种形态切换必须换掉，因为两者用的是互斥的内容来源。
    /// </para>
    /// </summary>
    void EnsureFillLayer(bool gradient)
    {
        if (_fill is { } existing && (existing is CAGradientLayer) == gradient) return;

        var host = Layer;

        if (_fill is { } stale)
        {
            _fill = null;
            stale.RemoveFromSuperLayer();
            stale.Dispose();
        }

        var layer = gradient ? new CAGradientLayer() : new CALayer();
        layer.Frame = Bounds;

        // 索引 0 = 本视图最底层。视图自己不开底色，所以它就是这一层的背景。
        host.InsertSublayer(layer, 0);
        _fill = layer;
    }

    /// <summary>把 Mxui 的线性渐变写到背景子层上。几何换算见 <see cref="GradientLayers"/>。</summary>
    public void Apply(LinearGradientBrush gradient)
    {
        EnsureFillLayer(gradient: true);
        if (_fill is CAGradientLayer layer) _linearGradient = GradientLayers.Apply(layer, gradient, Bounds);
    }

    /// <summary>
    /// 径向渐变同样写进背景子层 —— 只是把图层切成径向模式。
    /// 两种渐变态共用同一个 <c>CAGradientLayer</c> 实例是有意的：图层数量不变，
    /// 形态切换由 <c>LayerType</c> 承担（见 <see cref="GradientLayers.Apply(CAGradientLayer, RadialGradientBrush)"/>）。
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

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();

        AppleLinearGradientLayer.SetFrame(_fill, Bounds, _linearGradient);
    }
}
