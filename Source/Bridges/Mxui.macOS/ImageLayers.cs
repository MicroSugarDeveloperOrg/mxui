using AppKit;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// 把 Mxui 的贴图（<see cref="ImageBrush"/>）搬到 <c>CALayer</c> 的 <c>Contents</c> 上。
///
/// <para>
/// <b>⚠️ 与 iOS 那份是"故意重复"的</b>：两个平台的 <c>CALayer</c> / <c>CGImage</c> 来自
/// 不同的程序集（<c>Microsoft.macOS</c> vs <c>Microsoft.iOS</c>），类型不通用，
/// 没法靠共享源码合并 —— 与 <c>GradientLayers</c> 那两份是同一个结构性限制。
/// 差异只有解码这一处（这里是 <c>NSImage.AsCGImage</c>，iOS 是 <c>UIImage.CGImage</c>）。
/// <b>改动其中一份时务必对照另一份。</b>
/// </para>
///
/// <para>
/// <b>几何为什么是"零换算"</b>、<b>为什么 <c>ContentsScale</c> 必须是 1</b>、
/// <b>为什么必须落在独立子层上而不能写 <c>view.Layer.Contents</c></b>、
/// <b>为什么 <c>MasksToBounds</c> 四档一律开</b> —— 四条理由与 iOS 那份逐字相同，
/// 完整论证写在 <c>Mxui.iOS/ImageLayers.cs</c> 的类型注释里，这里不重复，避免两份注释漂移。
/// 简要复述：<c>contentsScale</c> 定义"点 ↔ 像素"的映射，
/// 而 <c>center</c> 这个 gravity 不缩放，只有 scale == 1 时它才等于
/// "1 图像像素 = 1 逻辑点"（= <see cref="ImageStretch.None"/> 的语义）。
/// </para>
/// </summary>
internal static class ImageLayers
{
    /// <summary>
    /// <see cref="ImageStretch"/> → <c>CAGravity</c> 常量。
    /// 用常量而不是裸字符串的理由见 iOS 那份（<c>ContentsGravity</c> 是 string，
    /// 裸字符串拼错不会编译报错，CA 会静默退回默认值 <c>resize</c>）。
    /// </summary>
    public static string ToGravity(ImageStretch stretch) => stretch switch
    {
        ImageStretch.None => CALayer.GravityCenter,
        ImageStretch.Fill => CALayer.GravityResize,
        ImageStretch.Uniform => CALayer.GravityResizeAspect,
        _ => CALayer.GravityResizeAspectFill,
    };

    /// <summary>
    /// 把贴图写到图层上。解码失败时图层变为空白（<c>Contents = null</c>）而不是抛异常 ——
    /// 遵循 <see cref="IBackgroundSetter"/> 的"绝不抛"契约。
    /// </summary>
    /// <returns>解码成功（图层上确有图像）为 <c>true</c>。</returns>
    public static bool Apply(CALayer layer, ImageBrush brush)
    {
        var image = TryDecode(brush.Source);

        // 顺序：先 gravity 与 scale，最后才给 contents（理由见 iOS 那份）。
        layer.ContentsGravity = ToGravity(brush.Stretch);
        layer.ContentsScale = 1f;
        layer.Contents = image;

        // 四档一律开，理由见 iOS 那份里关于 masksToBounds 只管子层的说明。
        layer.MasksToBounds = true;

        return image is not null;
    }

    /// <summary>
    /// 三种 <see cref="ImageSource"/> 形态 → <c>CGImage</c>。
    ///
    /// <para>
    /// <b>解码本身不在这里</b>：三种形态怎么变成 <c>NSImage</c> 由 <see cref="ImageDecoder"/>
    /// 负责，本方法只多做一步"再转成 <c>CGImage</c>"。切开是因为那段解码在本桥有<b>三个</b>
    /// 调用点（此处、<c>TrayIconHandler.TryCreateImage</c>、<c>WindowHandler.MapIcon</c>），
    /// 三份各写一遍正是托盘那次"加载失败 → 整个应用起不来"的来源。
    /// </para>
    ///
    /// <para>
    /// <b>剩下这一步为什么仍然要兜 catch</b>：<c>NSImage</c> 构造成功<b>不等于</b>一定转得出
    /// <c>CGImage</c>（零尺寸、当前没有可用表示都会落空）。这里的 <c>catch</c> 保留原样，
    /// 与 <see cref="IBackgroundSetter"/> 的"绝不抛"契约一致。
    /// </para>
    ///
    /// <para>
    /// <b>真名是 <c>AsCGImage(ref CGRect, NSGraphicsContext, NSDictionary)</c></b>，
    /// 不是 <c>CGImageForProposedRect</c>（那是 Objective-C 的 selector 名，
    /// 按它写会 CS1061）。这条在上一轮的一次性探针里已经抓过一次。
    /// </para>
    ///
    /// <para>
    /// <b>为什么刻意不 <c>Dispose</c> 原生图像对象</b>：<c>AsCGImage</c> 返回的 CGImage
    /// 由 <c>NSImage</c> 生成，而这里的对象最终要交给 Core Animation ——
    /// <c>CALayer.contents</c> 是 <c>retain</c> 语义。但只要在<b>赋值之前</b>就释放了 NSImage，
    /// CGImage 就可能悬垂（解码与赋值分处两个方法，这里保证不了顺序）。
    /// 所以选择不主动 Dispose，交给 GC（届时 CA 早已持有引用）。
    /// 与 iOS 那份的处理一致。
    /// </para>
    /// </summary>
    static CGImage? TryDecode(ImageSource source)
    {
        try
        {
            if (ImageDecoder.TryDecode(source) is not { } native) return null;

            // 提议的目标矩形取图像自身的点尺寸 —— 只是"建议"，
            // AsCGImage 可能会另选一个更合适的表示（例如按当前屏幕缩放）。
            // 我们只关心它给出的位图，尺寸/摆放由 gravity 决定，所以这里传什么都行。
            var rect = new CGRect(0, 0, native.Size.Width, native.Size.Height);
            return native.AsCGImage(ref rect, null!, null!);
        }
        catch
        {
            // 转 CGImage 这一步的失败方式同样不可枚举（见方法注释）。
            // 统一收敛成"画不出来"，与 IBackgroundSetter 的契约一致。
            return null;
        }
    }
}
