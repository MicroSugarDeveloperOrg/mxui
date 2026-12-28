using Foundation;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// 三种 <see cref="ImageSource"/> 形态 → <see cref="UIImage"/>，<b>任何失败都收敛成 null</b>。
///
/// <para>
/// <b>⚠️ 与 macOS 那份是"故意重复"的</b>：两个平台的图像类型来自不同程序集
/// （<c>Microsoft.iOS</c> 的 <c>UIImage</c> vs <c>Microsoft.macOS</c> 的 <c>NSImage</c>），
/// 类型不通用，没法靠共享源码合并 —— 与 <c>ImageLayers</c> / <c>GradientLayers</c>
/// 那几对是同一个结构性限制。<b>改动其中一份时务必对照另一份。</b>
/// 两边<b>唯一</b>的差异是"从文件读"那一步：
/// macOS 的 <c>NSImage</c> 没有工厂方法，要先过 <c>NSData.FromFile</c>（且返回 null 不抛）；
/// 本平台直接有 <c>UIImage.FromFile</c>，同样是"找不到就给 null"。
/// </para>
///
/// <para>
/// <b>本平台为什么只有这一个解码入口</b>：iOS 桥里
/// <c>WindowHandler.MapIcon</c> 是空实现（<c>UIWindow</c> 没有图标这个概念），
/// <c>TrayIconHandler</c> 把菜单栏映射成本地通知、不消费 <see cref="ITrayIcon.Icon"/>。
/// 所以真正读图的地方只有 <c>ImageLayers.TryDecode</c>（<c>ImageBrush</c> 贴图）一处。
/// 这意味着 <b>iOS 侧没有 macOS 那种"三份解码漂移"的隐患</b> ——
/// 但仍然把解码切成独立类型，理由是保住与 macOS 那份逐行对照的结构，
/// 以及日后 <c>MapIcon</c> 真要落地时的复用。若哪天这里多出第二个调用点，
/// 请直接复用本类型，不要再抄一份。
/// </para>
///
/// <para>
/// <b>为什么绝不能把异常放出去</b>：解码发生在<b>属性映射链</b>上
/// （<c>SetValue</c> → <c>OnBindablePropertyValueChanged</c> → <c>UpdateValue</c> →
/// <c>UpdateProperty</c> → 本类型），这条链上<b>没有任何 try</b>。
/// 图片解不出来应该是"没有图"，不是"应用起不来"。
/// （macOS 的托盘图标就是这样把整个进程掀掉的，见 macOS 那份的注释。）
/// </para>
///
/// <para>
/// <b>两个平台的失败语义并不一样</b>：本平台的 <c>UIImage.FromFile</c> 返回 null，
/// 而 macOS 的 <c>new NSImage(path)</c> 是<b>抛异常</b>。
/// 所以"照抄 macOS 的写法能跑"这件事在 iOS 上成立，反过来不成立 ——
/// 两边的防御必须都按"最坏情况"写，而不是按自己平台的实际表现写。
/// </para>
/// </summary>
internal static class ImageDecoder
{
    /// <summary>
    /// 解码。<b>不抛</b> —— 失败一律给 <c>null</c>，让调用方表现为"没有图"。
    /// </summary>
    public static UIImage? TryDecode(ImageSource? source)
    {
        if (source is null) return null;

        try
        {
            if (source.Path is { } path) return DecodePath(path);

            // 资源名形态：直接走"相对名 = 包内资源"那条路。理由与那份 macOS 的实现逐字相同
            // —— 两处是"故意重复"的一对，改这里务必对照 Mxui.macOS/ImageDecoder.cs。
            if (source.Asset is { } asset) return DecodePath(asset);

            if (source.Bytes is { } bytes)
            {
                using var data = NSData.FromArray(bytes);
                return data is null ? null : UIImage.LoadFromData(data);
            }

            if (source.Stream is { } stream)
            {
                using var data = NSData.FromStream(stream);
                return data is null ? null : UIImage.LoadFromData(data);
            }
        }
        catch
        {
            // 解码是"用户数据"第一次被真正读取的地方，失败方式不可枚举
            // （坏 PNG、权限不足、流位置已在末尾……）。统一收敛成"没有图"，
            // 理由见类型注释。
        }

        return null;
    }

    /// <summary>
    /// <see cref="ImageSource.Path"/> → <see cref="UIImage"/>。解析顺序与契约
    /// （见 <see cref="ImageSource.Path"/> 的注释）逐条对应：
    ///
    /// <list type="number">
    /// <item><b>包内命名资源</b> —— <see cref="UIImage.FromBundle(string)"/> 查主包，
    /// 覆盖 <c>Assets.xcassets</c> 与包内文件。放在最前是为了保住"传一个名字"这条既有用法。</item>
    /// <item><b>绝对名 = 文件系统路径</b>。</item>
    /// <item><b>相对名 = 包内资源</b>，按主包的 <see cref="NSBundle.ResourcePath"/> 拼接。
    /// 这一条是后加的（原契约里 iOS 只有"文件系统路径"一种含义），
    /// 与 Android 的「相对名 = APK assets」对齐。</item>
    /// </list>
    ///
    /// <para>
    /// <b>为什么第 3 步还要自己拼一次路径、不能只靠 <c>FromBundle</c></b>：
    /// <c>FromBundle</c> 底层是 <c>imageNamed:inBundle:…</c>，
    /// 它<b>不保证</b>会进子目录找 —— 而本框架的示例资源是按
    /// <c>Link="assets\image-demo.png"</c> 打进包的，带一层 <c>assets/</c>。
    /// 实测口径见类型注释与各 csproj 的说明；这里做"命名查找 + 包根拼接"两步，
    /// 两种打包方式都能命中。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不给相对名留一条"CWD 相对路径"的退路</b>：一条路径同时有两种可能的解释，
    /// 排查时就得先猜是哪一种 —— Android 那边已经确立了"相对名 = 平台资源包"的干净规则，
    /// 这里跟着走。需要按当前工作目录解析时，调用方自己 <c>Path.GetFullPath</c> 补全即可。
    /// </para>
    /// </summary>
    static UIImage? DecodePath(string path)
    {
        if (UIImage.FromBundle(path) is { } bundled) return bundled;

        if (Path.IsPathRooted(path)) return UIImage.FromFile(path);

        if (NSBundle.MainBundle.ResourcePath is { Length: > 0 } resourceRoot)
            return UIImage.FromFile(Path.Combine(resourceRoot, path));

        return null;
    }
}
