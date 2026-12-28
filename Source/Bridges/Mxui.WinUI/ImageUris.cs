using System.Diagnostics.CodeAnalysis;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// 图片来源路径 → WinUI <c>BitmapImage</c> 能接受的<b>绝对</b> URI。
///
/// <para>
/// <b>为什么需要这一步</b>：<c>BitmapImage.UriSource</c> 是 WinRT 属性，<b>只收绝对 URI</b>。
/// 给它一个相对 URI 不会"相对于应用基址解析"，而是当场抛
/// <c>ArgumentException</c>（<c>E_INVALIDARG</c>，消息形如
/// <c>参数错误。no-such-image-file.png 不是有效的绝对 URI。</c>）。
/// 而 <see cref="ImageSource.ToLocalFilePath"/> 对 <c>Path</c> 形态是
/// <b>原样返回</b>（这条已被 <c>ImageSourceAssetContractTests</c> 锁住），
/// 于是 <c>ImageSource.FromFile("a.png")</c> 这类相对写法会把一个相对 URI 一路递到这里。
/// </para>
///
/// <para>
/// <b>相对路径按什么基准补全</b>：<b>当前工作目录</b> —— 与 GTK / WinForms 把路径直接交给
/// 原生文件 API（<c>Gdk.Pixbuf</c> / <c>Image.FromFile</c>）时的解析基准一致，
/// 也正是 <c>ImageSource.Path</c> 文档写明的桌面语义（"相对 <c>Path</c> 会被当成
/// 当前工作目录相对路径"）。刻意<b>不</b>取应用基址：那样 WinUI 会与另外七桥给出
/// 不同解释，而"资源在哪"这件事本就该交给 <c>ImageSource.FromAsset</c>
///（只有它按应用目录解析）。
/// </para>
///
/// <para>
/// <b>失败一律返回 <c>false</c></b>，由调用方降级为"不画"：文件不存在、路径含非法字符、
/// 超长路径……都不该让一次属性赋值变成崩溃 —— 这是全桥一致的降级规则，
/// 也是示例第 ⑦ 格（"来源失效（文件不存在）：应静默空白，不崩溃"）要求的。
/// </para>
/// </summary>
internal static class ImageUris
{
    /// <summary>
    /// 试把 <paramref name="path"/> 变成一个可加载的绝对 URI。
    /// 已经是绝对 URI 的输入（Windows 绝对路径、<c>file://</c>、<c>ms-appx://</c> 等）原样采用。
    /// </summary>
    /// <returns>能拼出可加载的 URI 时为 <c>true</c>；否则 <c>false</c>（调用方应降级为不画）。</returns>
    internal static bool TryCreateSourceUri(string? path, [NotNullWhen(true)] out Uri? uri)
    {
        uri = null;
        if (path is not { Length: > 0 }) return false;

        // ① 已经是绝对 URI：Windows 绝对路径（C:\a.png）在这里就被解释成
        //    file:///C:/a.png；file:// / ms-appx:// 这类形式原样可用。
        if (Uri.TryCreate(path, UriKind.Absolute, out var absolute))
        {
            // 文件 URI 顺带确认文件在。不存在的文件交给 WinUI 只会换来一次静默的
            // ImageFailed —— 反正画不出来，不如我们自己降级，行为与其它桥一致、
            // 也不必依赖 WinRT 的失败时不抛这一条。
            if (absolute.IsFile && !System.IO.File.Exists(absolute.LocalPath)) return false;

            uri = absolute;
            return true;
        }

        // ② 相对路径：按桌面语义（相对当前工作目录）补全成绝对路径。
        try
        {
            var full = System.IO.Path.GetFullPath(path);
            if (!System.IO.File.Exists(full)) return false;

            uri = new Uri(full, UriKind.Absolute);
            return true;
        }
        catch (Exception)
        {
            // GetFullPath 对非法字符 / 超长路径会抛，new Uri 也可能抛。
            // "路径本身就不成立"属于正常降级，不是崩溃。
            return false;
        }
    }
}
