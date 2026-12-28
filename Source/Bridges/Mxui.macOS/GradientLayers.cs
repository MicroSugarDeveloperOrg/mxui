using CoreAnimation;
using MicroSugar.Mxui.Apple;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// 把 Mxui 的渐变搬到 <c>CAGradientLayer</c> 上。
///
/// <para>
/// <b>放在这里而不是各自的 Handler 里</b>：容器的 <c>PanelHandler</c> 与窗口的
/// <c>WindowHandler</c> 都要做这件事，而且是<b>同一件事</b> —— 两个地方各写一遍，
/// 只要有一处改动不同步，同一份 Brush 就会在容器与窗口上画出不同的结果。
/// </para>
///
/// <para>
/// <b>⚠️ 与 iOS 那份是"故意重复"的</b>：两个平台的 <c>CAGradientLayer</c> 来自
/// 不同的程序集（<c>Microsoft.macOS</c> vs <c>Microsoft.iOS</c>），类型不通用，
/// 没法靠共享源码合并。差异只有颜色构造这一处（这里是 <c>NSColor</c>，
/// iOS 是 <c>UIColor</c>）。改动其中一份时务必对照另一份。
/// </para>
///
/// <para>
/// 线性渐变的色标保持相对坐标，轴终点按图层尺寸投影。原生图层在单位空间取色，
/// 换算后与 Mxui 在像素空间里的渐变一致。
/// </para>
/// </summary>
internal static class GradientLayers
{
    public static LinearGradientBrush Apply(CAGradientLayer layer, LinearGradientBrush gradient, CGRect frame)
    {
        gradient = GradientSpread.NormalizeForAnySize(gradient);
        var stops = AppleGradientStops.Sample(gradient.GradientStops);
        var colors = new CGColor[stops.Count];
        var locations = new NSNumber[stops.Count];

        for (int i = 0; i < stops.Count; i++)
        {
            var c = stops[i].Color;
            // 走与其它 AppKit 代码同一条颜色路径（MacColors：NSColor → CGColor，sRGB 空间），
            // 避免同一份 Brush 在窗口与本容器/窗口底色之间出现色差。
            colors[i] = c.ToNSColor().CGColor;
            locations[i] = NSNumber.FromDouble(stops[i].Offset);
        }

        layer.AutoresizingMask = 0;
        AppleLinearGradientLayer.Apply(layer, frame, gradient, colors, locations);
        return gradient;
    }

    /// <summary>
    /// 把 <see cref="RadialGradientBrush"/> 搬到 <c>CAGradientLayer</c> 的径向模式。
    ///
    /// <para>
    /// <b>属性名是 <c>LayerType</c> 不是 <c>Type</c></b>（2026-09 用 Cecil 核对 ref 程序集确认）：
    /// 绑定为了避开 <c>NSObject.Type</c> 这个保留名，把 <c>type</c> 属性重命名成了
    /// <c>LayerType</c>（另有一个 <c>WeakLayerType</c> 的 <c>NSString</c> 版本）。
    /// 按 OC 文档的印象写 <c>layer.Type</c> 会直接编译失败。枚举 <c>CAGradientLayerType</c>
    /// 的取值也核实过：<c>Axial = 0</c> / <c>Radial = 1</c> / <c>Conic = 2</c>。
    /// iOS 侧的绑定与此完全一致（同一份探针核对过）。
    /// </para>
    ///
    /// <para>
    /// <b>几何怎么映射</b>：径向模式下 <c>StartPoint</c> 是圆心、<c>EndPoint</c> 决定椭圆的<b>两个半轴</b>
    /// —— CA 取的是这个向量的<b>分量</b>（<c>rx = (end.x-start.x) × 图层宽</c>、
    /// <c>ry = (end.y-start.y) × 图层高</c>），不是"两点的欧氏距离当半径"。
    /// 于是 <see cref="RadialGradientBrush.RadiusX"/> / <see cref="RadialGradientBrush.RadiusY"/>
    /// 可以<b>各自直接落位</b>，椭圆也是支持的 —— 2026-09-19 像素级实测确认
    ///（<c>RadiusX=0.45 / RadiusY=0.12</c> 画出的非纯色区宽高比 3.02，明显是椭圆）。
    /// 这里曾经写着"Apple 只认正圆，所以取两轴中较大的那份"—— <b>那是错的</b>，
    /// 当时那个"正圆"其实是退化椭圆的副作用，见下面 <see cref="Apply(CAGradientLayer, RadialGradientBrush)"/>
    /// 里的说明。
    /// </para>
    ///
    /// <para>
    /// <b>焦点（<c>Origin</c>）在这条路上被丢弃</b>：与 Android 单圆构造的理由相同 ——
    /// <c>StartPoint</c> 同时承担"圆心"这一个角色，没有第二个属性可以放焦点。
    /// 圆心与焦点重合（默认）时本路径精确；不重合时按"焦点 = 圆心"渲染，
    /// 这是 <see cref="RadialGradientBrush"/> 类型注释里已声明的降级契约。
    /// </para>
    /// </summary>
    public static void Apply(CAGradientLayer layer, RadialGradientBrush gradient)
    {
        gradient = (RadialGradientBrush)MicroSugar.Mxui.Media.GradientSpread.NormalizeForAnySize(gradient);
        layer.AutoresizingMask = CAAutoresizingMask.WidthSizable | CAAutoresizingMask.HeightSizable;
        layer.LayerType = CAGradientLayerType.Radial;

        // 圆心 = StartPoint；半径端点 = 圆心沿两个轴各推进对应的半轴。
        //
        // ⚠️ <b>两个轴都必须推进，不能只推 +X</b>（2026-09-19 实机 + 逐像素实测更正）：
        // 这里曾经写成 EndPoint = (center.X + radius, center.Y)，以为 CA 是按
        // "两点的欧氏距离"取半径。实际 CA 取的是向量的<b>分量</b>：
        //     rx = (end.x - start.x) × 图层宽
        //     ry = (end.y - start.y) × 图层高
        // 只推 +X 会让 ry 恒为 0 —— 椭圆退化成一条水平线，
        // 于是整层塌成<b>最后一个色标</b>的纯色。
        // 症状是"径向渐变没效果"（不报错、也不画错方向），最容易被误判成"平台没实现"。
        //
        // 实测（Sample 的 MainWindow，100×100 的元素、圆心 (0.25,0.75)）：
        //   · 只推 +X  → 198×198 的区域整块是纯蓝 #0533ff，上半屏<b>一个偏红像素都没有</b>；
        //   · 两轴都推 → 红色中心出现在像素 (90,1308)，与代码算出的 (0.25,0.75) 逐像素吻合。
        layer.StartPoint = new CGPoint(gradient.Center.X, gradient.Center.Y);
        layer.EndPoint = new CGPoint(
            gradient.Center.X + gradient.RadiusX,
            gradient.Center.Y + gradient.RadiusY);

        var stops = AppleGradientStops.Sample(gradient.GradientStops);
        var colors = new CGColor[stops.Count];
        var locations = new NSNumber[stops.Count];

        for (int i = 0; i < stops.Count; i++)
        {
            var c = stops[i].Color;
            colors[i] = c.ToNSColor().CGColor;
            locations[i] = NSNumber.FromDouble(stops[i].Offset);
        }

        layer.Colors = colors;
        layer.Locations = locations;
    }

    /// <summary>
    /// 渐变里有没有半透明色标。窗口用它决定"窗口表面要不要真的透明" ——
    /// 全不透明的渐变不需要，而让窗口变透明是有代价的（合成层、可能影响阴影/性能）。
    /// </summary>
    public static bool HasTransparency(LinearGradientBrush gradient)
    {
        var stops = gradient.GradientStops;
        for (int i = 0; i < stops.Count; i++)
        {
            if (stops[i].Color.A < 255) return true;
        }

        return false;
    }

    /// <summary>
    /// 径向渐变版的 <see cref="HasTransparency(LinearGradientBrush)"/>。
    /// 两个重载而不是一个收 <c>Brush</c> 的版本：调用方本来就已经知道自己是哪种渐变
    /// （switch 分支里），传基类反而要在方法内再判一次类型。
    /// </summary>
    public static bool HasTransparency(RadialGradientBrush gradient)
    {
        var stops = gradient.GradientStops;
        for (int i = 0; i < stops.Count; i++)
        {
            if (stops[i].Color.A < 255) return true;
        }

        return false;
    }
}
