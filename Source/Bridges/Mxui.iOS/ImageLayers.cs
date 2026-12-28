using CoreAnimation;
using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Media;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// 把 Mxui 的贴图（<see cref="ImageBrush"/>）搬到 <c>CALayer</c> 的 <c>Contents</c> 上。
///
/// <para>
/// <b>放在这里而不是各自的 Handler 里</b>：与 <see cref="GradientLayers"/> 同一个理由 ——
/// 容器的 <c>PanelHandler</c> 与窗口的 <c>WindowHandler</c> 要做的是同一件事，
/// 两处各写一遍则"同一份 Brush 在容器与窗口上画出不同结果"只是时间问题。
/// </para>
///
/// <para>
/// <b>为什么能"零换算"（不用 <see cref="ImageProjection"/>）</b>：
/// <c>CAGravity</c> 的四个取值与四种 <see cref="ImageStretch"/> 逐条同构，
/// 且 Apple 文档对 <c>resizeAspect</c> / <c>resizeAspectFill</c> 都明确写了"居中"
/// （"centered in the partial axis" / "centered in the axis it exceeds"），
/// 与 Mxui"四种模式一律居中"的约定一致。逐条对应关系见 <see cref="ToGravity"/>。
/// </para>
///
/// <para>
/// <b>⚠️ 唯一的前提，也是本文件最容易被改错的一行：<c>ContentsScale = 1</c></b>。
/// Apple 文档对 <c>contentsScale</c> 的定义是"图层逻辑坐标（点）与物理坐标（像素）之间的映射"，
/// 于是 contents 在图层里的"点尺寸" = 像素尺寸 ÷ <c>ContentsScale</c>。
/// 而 <c>center</c> 这个 gravity <b>不缩放</b>（对比 <c>resize</c> 文档明确写 "resized"），
/// 所以只有 <c>ContentsScale == 1</c> 时它才等于"1 图像像素 = 1 逻辑点" = Mxui 的
/// <see cref="ImageStretch.None"/>。
/// </para>
/// <para>
/// 若不设这一行，iOS 上会跟随视图变成 2x / 3x，<see cref="ImageStretch.None"/>
/// 就<b>静默</b>退化成"1 图像像素 = 1 物理像素"—— 正是 WinForms 那条被逐出原生档的错语义
/// （见 <c>ImagePainter.CanUseNativeLayout</c> 的注释）。这里没有编译期信号，只有这一行注释挡着。
/// </para>
/// <para>
/// 反过来，另外三档（<c>resize</c> / <c>resizeAspect</c> / <c>resizeAspectFill</c>）
/// <b>不受</b> <c>ContentsScale</c> 影响：它们是比例驱动的，像素尺寸在分子分母各出现一次自己约掉 ——
/// 与 WinForms 侧"换算因子会不会约掉"那条判据是同一条。所以 <c>1</c> 是<b>一套值服务四档</b>，
/// 不存在取舍。
/// </para>
///
/// <para>
/// <b>⚠️ 为什么必须落在独立子层上，不能写 <c>view.Layer.Contents</c></b>：
/// Apple 文档在 <c>contents</c> 一节里明确警告 ——
/// "If the layer object is tied to a view object, you should avoid setting the contents of this
/// property directly. The interplay between views and layers usually results in the view
/// replacing the contents of this property during a subsequent update."
/// 也就是说写在视图自己的图层上会被 UIKit 覆写掉。
/// 附带好处：自己创建的 <c>CALayer</c> 其 <c>ContentsScale</c> 默认就是 1.0 且不会被视图改动
/// （文档："For layers you create and manage yourself, you must set the value of this property yourself"），
/// 与上面那条前提天然吻合。
/// </para>
///
/// <para>
/// <b>⚠️ <c>MasksToBounds</c> 一律开</b>：封面（<c>resizeAspectFill</c>）
/// 与"图比盒子大的 <c>None</c>"都会让 contents 溢出图层边界。
/// 需要说明的是 <c>masksToBounds</c> 的文档标题句写的是"whether <b>sublayers</b> are clipped"，
/// 而 contents 不是子层 —— 所以"溢出会不会被自动裁掉"文档<b>并未明说</b>。
/// 这里选择四档一律开：代价是每个贴图层多一层离屏合成，
/// 换来的是"绝不出现越界绘制"这条不需要实机确认的保证。
/// 若将来实机证实不开也不溢出，可以按 <see cref="ImageStretch"/> 收窄成只对会溢出的两档开。
/// </para>
/// </summary>
internal static class ImageLayers
{
    /// <summary>
    /// <see cref="ImageStretch"/> → <c>CAGravity</c> 常量。
    ///
    /// <para>
    /// <b>用常量而不是裸字符串</b>：<c>ContentsGravity</c> 是 <c>string</c> 而不是枚举，
    /// 写裸字符串 <c>"resizeAspectFill"</c> 拼错了<b>编译期一无所知</b> ——
    /// Core Animation 遇到认不出的取值会退回默认值 <c>resize</c>（即 <see cref="ImageStretch.Fill"/>），
    /// 于是"我明明设了 cover，画出来却是拉伸变形"这种问题没有任何报错。
    /// 绑定的 <c>CALayer.Gravity*</c> 常量从 native 符号取值，拼错就是 CS0117。
    /// </para>
    /// <para>
    /// 四个常量名与 <c>CALayerContentsGravity</c> 的对应关系已由一次性探针编过确认存在
    /// （工程 <c>tmp-ios-macos-imagebrush/</c>，验完删除）。
    /// </para>
    /// </summary>
    public static string ToGravity(ImageStretch stretch) => stretch switch
    {
        // 不缩放、居中。图比盒子大时溢出（本文件顶部已说明为什么这里等价于"1 像素 = 1 逻辑点"）。
        ImageStretch.None => CALayer.GravityCenter,

        // 拉伸填满整个盒子，不保持宽高比。
        ImageStretch.Fill => CALayer.GravityResize,

        // 等比缩放到完全放得下，留白；文档保证在留白的那条轴上居中。
        ImageStretch.Uniform => CALayer.GravityResizeAspect,

        // 等比缩放到铺满，溢出；文档保证在溢出的那条轴上居中。
        // default 不可达 —— ImageBrush 构造函数已拒绝未定义的枚举值（与 ImageProjection 的兜底同处理）。
        _ => CALayer.GravityResizeAspectFill,
    };

    /// <summary>
    /// 把贴图写到图层上。解码失败时图层变为空白（<c>Contents = null</c>）而不是抛异常 ——
    /// 遵循 <see cref="IBackgroundSetter"/> 的"绝不抛"契约：图不存在 / 格式不认 / 流已读到末尾
    /// 都是常态而非错误。
    /// </summary>
    /// <returns>解码成功（图层上确有图像）为 <c>true</c>。</returns>
    public static bool Apply(CALayer layer, ImageBrush brush)
    {
        var image = TryDecode(brush.Source);

        // 顺序有讲究：先把 gravity 与 scale 摆好，最后才给 contents。
        // 反过来的话，CA 会先拿到图像、再被改 gravity，中间那一刻按默认 gravity(resize) 处理。
        // 这里全部发生在同一次调用内，写对顺序的代价为零，就不留这个不确定性。
        layer.ContentsGravity = ToGravity(brush.Stretch);

        // ★ 本文件最不能删的一行，理由见类型注释。
        layer.ContentsScale = 1f;

        layer.Contents = image;

        // 四档一律开，理由见类型注释。
        layer.MasksToBounds = true;

        return image is not null;
    }

    /// <summary>
    /// 三种 <see cref="ImageSource"/> 形态 → <c>CGImage</c>。
    ///
    /// <para>
    /// <b>为什么两桥各写一份、不共享</b>：与 <c>GradientLayers</c> 同样的结构性限制 ——
    /// iOS 与 macOS 的 <c>CGImage</c> / <c>CALayer</c> 来自不同程序集
    /// （<c>Microsoft.iOS</c> vs <c>Microsoft.macOS</c>），类型不通用。
    /// 改动其中一份时务必对照另一份。
    /// </para>
    ///
    /// <para>
    /// <b>解码本身不在这里</b>：三种形态怎么变成 <c>UIImage</c> 由 <see cref="ImageDecoder"/>
    /// 负责，本方法只多做一步"再转成 <c>CGImage</c>"。切开是为了保住与 macOS 那份逐行对照的结构
    /// —— macOS 那边那段解码曾经有三个调用点、各写一份，然后其中一份的 catch 接不住异常，
    /// 把整个应用启动掀掉了。切法两边一致，对照起来才不会有盲区。
    /// </para>
    ///
    /// <para>
    /// <b>剩下这一步为什么仍然要兜 catch</b>：<c>UIImage</c> 拿到<b>不等于</b>它的 <c>CGImage</c>
    /// 一定可用（零尺寸、惰性解码的图在某些表示下 <c>CGImage</c> 为 null）。
    /// 这里的 <c>catch</c> 保留原样，与 <see cref="IBackgroundSetter"/> 的"绝不抛"契约一致。
    /// </para>
    ///
    /// <para>
    /// <b>为什么刻意不 <c>Dispose</c> 原生图像对象</b>：<c>UIImage.CGImage</c> 拿到的 CGImage
    /// 由 <c>UIImage</c> 持有，而这里的对象最终要交给 Core Animation ——
    /// <c>CALayer.contents</c> 是 <c>retain</c> 语义，赋上去之后 CA 自己会持有它。
    /// 但只要在<b>赋值之前</b>就把 UIImage 释放了，CGImage 就可能悬垂。
    /// 解码与赋值分处两个方法，无法在这里保证顺序，所以选择不主动 Dispose，
    /// 交给 GC（届时 CA 早已持有引用）。代价是每换一次贴图滞留一个原生对象到下次 GC，
    /// 远小于悬垂的代价。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不需要缓存</b>：本方法只在 <c>SetBackground</c> 时被调用，而映射层对相同 Brush
    /// 有相等短路（<see cref="Brush.Equals(Brush)"/> 依赖 <see cref="ImageSource"/> 的值语义），
    /// 所以"同一份 Brush 被反复下发"不会走到这里。
    /// 这一点与 WinForms 不同 —— 那边要在每次 <c>Paint</c> 里取图，所以必须缓存。
    /// </para>
    /// </summary>
    static CGImage? TryDecode(ImageSource source)
    {
        try
        {
            if (ImageDecoder.TryDecode(source) is not { } native) return null;

            return native.CGImage;
        }
        catch
        {
            // 转 CGImage 这一步的失败方式同样不可枚举（见方法注释）。
            // 统一收敛成"画不出来"，与 IBackgroundSetter 的契约一致。
        }

        return null;
    }
}
