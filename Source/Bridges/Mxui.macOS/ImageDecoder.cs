using AppKit;
using Foundation;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// 三种 <see cref="ImageSource"/> 形态 → <see cref="NSImage"/>，<b>任何失败都收敛成 null</b>。
///
/// <para>
/// <b>为什么单独一个类型、而不是每个调用点各写一份</b>：本桥原来有<b>三处</b>各自实现这段解码
/// —— <c>TrayIconHandler.TryCreateImage</c>（Icon 属性映射）、
/// <c>WindowHandler.MapIcon</c>（窗口图标）、<c>ImageLayers.TryDecode</c>（ImageBrush 贴图）。
/// 三份的差别只在"解出来之后干什么"，而"怎么解"曾经写得不一样 ——
/// 于是就出现了只有托盘那一处会崩的场面（见下）。三份合并之后，
/// "怎么解"这件事只有一个地方可改，不会再漂移。
/// </para>
///
/// <para>
/// <b>⚠️ 与 iOS 那份是"故意重复"的</b>：两个平台的图像类型来自不同程序集
/// （<c>Microsoft.macOS</c> 的 <c>NSImage</c> vs <c>Microsoft.iOS</c> 的 <c>UIImage</c>），
/// 类型不通用，没法靠共享源码合并 —— 与 <c>ImageLayers</c> / <c>GradientLayers</c>
/// 那几对是同一个结构性限制。<b>改动其中一份时务必对照另一份。</b>
/// 两边<b>唯一</b>的差异是：本平台 <c>NSImage</c> <b>没有</b> <c>FromFile</c> 工厂方法
/// （只有 <c>FromStream</c> / <c>ImageNamed</c> / <c>ImageWithSize</c>），
/// 所以"从文件读"必须先过 <see cref="NSData.FromFile(string)"/>；
/// iOS 那边则直接有 <c>UIImage.FromFile</c>。
/// </para>
///
/// <para>
/// <b>为什么绝不能把异常放出去</b>：解码发生在<b>属性映射链</b>上
/// （<c>SetValue</c> → <c>OnBindablePropertyValueChanged</c> → <c>UpdateValue</c> →
/// <c>UpdateProperty</c> → 本类型），这条链上<b>没有任何 try</b>。
/// 于是"图片文件没找到"这件小事会顺着调用栈一路穿到 <c>RunAsync</c>，
/// 把<b>整个应用启动</b>掀掉。图片解不出来应该是"没有图"，不是"起不来"。
/// </para>
///
/// <para>
/// <b>这个坑的具体形状（记下来免得重踩）</b>：<c>new NSImage(path, false)</c> 在文件不存在时
/// <b>不返回 null</b>，而是抛 <see cref="System.Exception"/>
///（"the native 'init*' method returned nil"，由 <c>ObjCRuntime.Class.ThrowOnInitFailure</c> 控制），
/// 而托盘那份当时只 catch 了 <see cref="System.ArgumentException"/> 与
/// <see cref="System.IO.IOException"/> —— <b>两者都是派生类，接不住基类</b>
/// （.NET 里异常类型的匹配是单向的）。这就是那句"看起来写了防御，实际一点没防住"。
/// </para>
/// </summary>
internal static class ImageDecoder
{
    /// <summary>
    /// 解码。<b>不抛</b> —— 失败一律给 <c>null</c>，让调用方表现为"没有图"。
    /// </summary>
    public static NSImage? TryDecode(ImageSource? source)
    {
        if (source is null) return null;

        try
        {
            if (source.Path is { } path) return DecodePath(path);

            // 资源名形态：直接走"相对名 = 包内资源"那条路 ——
            // 这是<b>设计意图</b>而不是省事：资源名的契约（见 ImageSource.Asset）就是
            // "与工程 Link= 一致的名字"，而本平台对相对名的解释恰好就是这个名字。
            // 共用 DecodePath 还带来两个好处：命名资源查找（ImageNamed）与包内拼接
            // 两个入口都自动生效，且将来改解析规则时不会只改一半。
            if (source.Asset is { } asset) return DecodePath(asset);

            if (source.Bytes is { } bytes)
            {
                using var stream = new MemoryStream(bytes, writable: false);
                return NSImage.FromStream(stream);
            }

            if (source.Stream is { } input) return NSImage.FromStream(input);
        }
        catch (Exception)
        {
            // 解码是"用户数据"第一次被真正读取的地方，失败方式不可枚举
            // （坏 PNG、权限不足、文件被别的进程占住、流位置已在末尾……）。
            // 统一收敛成"没有图"，理由见类型注释。
        }

        return null;
    }

    /// <summary>
    /// <see cref="ImageSource.Path"/> → <see cref="NSImage"/>。解析顺序与契约
    /// （见 <see cref="ImageSource.Path"/> 的注释）逐条对应：
    ///
    /// <list type="number">
    /// <item><b>包内命名资源</b> —— <see cref="NSImage.ImageNamed(string)"/> 会查主包的
    /// 资源目录与 <c>Assets.car</c>。放在最前是为了保住"传一个名字"这条既有用法。</item>
    /// <item><b>绝对名 = 文件系统路径</b>。</item>
    /// <item><b>相对名 = 包内资源</b>，按主包的 <see cref="NSBundle.ResourcePath"/> 拼接。
    /// 这一条是后加的（原契约里 macOS 只有"文件系统路径"一种含义），
    /// 与 Android 的「相对名 = APK assets」对齐。</item>
    /// </list>
    ///
    /// <para>
    /// <b>为什么不给相对名留一条"CWD 相对路径"的退路</b>：一条路径同时有两种可能的解释，
    /// 排查时就得先猜是哪一种 —— Android 那边已经确立了"相对名 = 平台资源包"的干净规则，
    /// 这里跟着走。需要按当前工作目录解析时，调用方自己 <c>Path.GetFullPath</c> 补全即可
    ///（.app 包里 CWD 本来就不确定，这条路原先也不可靠）。
    /// </para>
    /// </summary>
    static NSImage? DecodePath(string path)
    {
        if (NSImage.ImageNamed(path) is { } named) return named;

        if (Path.IsPathRooted(path)) return LoadFile(path);

        if (NSBundle.MainBundle.ResourcePath is { Length: > 0 } resourceRoot)
            return LoadFile(Path.Combine(resourceRoot, path));

        return null;
    }

    /// <summary>
    /// 从文件读。<c>File.Exists</c> 只短路"路径压根不存在"这一种最常见的失败，
    /// <b>不是</b>充分条件 —— 文件在但内容不是图像时仍要外层 <c>catch (Exception)</c> 兜底。
    /// </summary>
    static NSImage? LoadFile(string path)
    {
        if (!File.Exists(path)) return null;

        using var data = NSData.FromFile(path);
        return data is null ? null : new NSImage(data);
    }
}
