using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Shared;

/// <summary>
/// 内存态贴图来源（<see cref="ImageSource.Bytes"/> / <see cref="ImageSource.Stream"/>）的
/// 字节化、格式嗅探与落盘。
///
/// <para>
/// <b>为什么需要这个文件</b>：<see cref="ImageSource.Path"/> 在四个"URI 型"平台
/// （GTK3 / GTK4 / WinUI / Wasm）上都能直接变成一条 URI，而内存态来源不行 ——
/// 每个平台各自缺一块，缺的位置还不一样：
/// <list type="bullet">
/// <item><b>GTK3</b> —— 它的 CSS 解析器<b>接受</b> <c>data:</c> URI 却<b>渲染零像素</b>（实测）；
/// 所以 <c>data:</c> 这条路在 GTK3 上根本不存在。</item>
/// <item><b>WinUI</b> —— <c>BitmapImage</c> 收流只能走 <c>SetSourceAsync</c>（异步），
/// 而属性映射是<b>同步</b>路径（映射往往发生在布局过程中），在那里阻塞等待会把 UI 线程置于死锁风险中。</item>
/// <item><b>Wasm</b> —— 浏览器里没有文件系统，只有 <c>data:</c>。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>共享的做法</b>：把内存字节<b>落成一个临时文件</b>。落盘之后，它就与 <see cref="ImageSource.Path"/>
/// 形态<b>完全同形</b>了 —— GTK 侧包成 <c>file:///</c>、WinUI 侧直接当路径交给 <c>UriSource</c>，
/// 两条通路都已经是验证过的（GTK 的 <c>file:///</c> 通路在阶段一做了 4/4 像素取证）。
/// <b>Wasm 是唯一的例外</b>：它没有文件系统，走 <c>data:</c>，所以这里也给出
/// <see cref="MimeTypeOf"/> 供 <c>data:</c> URI 拼装。
/// </para>
///
/// <para>
/// <b>⚠️ 本文件最硬的约束：临时文件必须活过"首帧绘制"。</b>
/// 2026-09-16 的 GTK 实测（<c>imagebrush-verify/stage4_gtk_probe.py</c>，7 个用例，
/// 指标是"数盒子里的非黑像素"，画出 = 20000、不画 = 0）：
/// <list type="bullet">
/// <item>临时文件 + <c>file:///</c> → <b>20000</b>（基线，说明通路本身没问题）；</item>
/// <item>CSS 已应用、但<b>首帧之前就删掉文件</b> → <b>0</b>，而且<b>没有任何报错</b>
/// —— 这与"路径写错"完全同形，是本框架最难定位的一类症状；</item>
/// <item>画过一次之后再删（连<b>强制作废重绘</b>都试了）→ 仍 <b>20000</b>（GTK 已把 pixbuf 读进内存）。</item>
/// </list>
/// ⇒ 所以本文件<b>只在进程退出时</b>尽力清理，<b>绝不在进程中途删除</b>。
/// "首帧何时发生"在桥内是<b>观测不到</b>的（<c>SetBackground</c> 是即发即忘的），
/// 拿一个观测不到的状态去赌"现在可以删了"，代价是把图变成静默不画 ——
/// 这是本文件里唯一一处"明知可以更早清理也不做"的地方。
/// </para>
///
/// <para>
/// <b>由此推出一条边界：临时文件的寿命 = 进程寿命。</b>
/// 若消费方在<b>另一个进程</b>里（取证用的离屏渲染探针就是这种形态），
/// 它必须自己在写入方进程内先把文件复制走 —— 否则只会看到"文本里那个路径指向一个已不存在的文件"。
/// 真实框架不受影响：桥写入与平台渲染本来就在同一个进程。
/// 这条边界是本轮跑取证时被实测撞出来的（第一版探针就是这样失败了）。
/// </para>
///
/// <para>
/// <b>为什么要缓存字节</b>：<c>Stream</c> 是<b>一次性</b>的。
/// 窗口 resize 会重新解析 CSS（渐变与贴图的几何都依赖宽高比），第二次读同一个流只会读到 0 字节 ——
/// 症状是"图在 resize 之后消失"。所以第一次读出的字节必须与来源活得一样久。
/// </para>
///
/// <para>
/// <b>缓存与来源同寿命，不设上限</b>：键是弱引用（<c>Stream</c> 形态以流为键，
/// 同一个流的多个来源共用一份；<c>Bytes</c> 形态以来源为键）。只要还有控件或应用持有来源，
/// 字节就在，已读过的流能反复使用；来源不再被引用后，字节随之回收，持续换图不会累积。
/// 按数量淘汰会丢掉已读过的 <c>Stream</c>，那些图从此画不出来，所以不能那样做。
/// </para>
/// </summary>
internal static class ImageBytes
{
    /// <summary>锁住缓存与写盘：映射可能来自多个线程（不同窗口的布局）。</summary>
    static readonly object Gate = new();

    /// <summary>流或来源 → 字节，与键同寿命（理由见类注释）。</summary>
    static readonly ConditionalWeakTable<object, byte[]> Cache = new();

    /// <summary>本进程写出去的文件，供退出时清理。</summary>
    static readonly HashSet<string> Written = new();

    static bool _cleanupHooked;

    /// <summary>
    /// 取内存态来源的字节；<b>不是</b>内存态（<see cref="ImageSource.Path"/> 或空来源）时返回 <c>null</c>
    /// —— <c>Path</c> 形态<b>刻意不经过这里</b>：它本来就是文件，不需要复制一份。
    /// </summary>
    /// <remarks>
    /// 返回的是<b>缓存里的那一份</b>，调用方不要就地修改。
    /// 失败（流已关闭、读取异常）一律返回 <c>null</c>，调用方降级为"不画"。
    /// </remarks>
    public static byte[]? Of(ImageSource? source)
    {
        if (source is null) return null;

        object key = source.Stream is { } stream ? stream : source;
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;

            byte[]? bytes = Read(source);
            if (bytes is not null && bytes.Length > 0) Cache.Add(key, bytes);
            return bytes;
        }
    }

    /// <summary>
    /// 把字节落成一个临时文件，返回<b>文件路径</b>；失败返回 <c>null</c>（调用方降级不画）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 文件名由<b>内容哈希</b>决定 → 同一张图重复赋值只会命中同一个文件（幂等），
    /// 不会反复写盘。这也让 GTK3 与 GTK4 各自落盘时指向同一个文件。
    /// </para>
    /// <para>
    /// 落点固定为临时目录下的子目录，不污染用户目录。
    /// 临时目录不可写（沙箱、只读挂载）时<b>不抛</b>，返回 <c>null</c> ——
    /// 与 <c>IBackgroundSetter</c> 的"绝不抛"契约一致。
    /// </para>
    /// </remarks>
    public static string? ToTempFile(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return null;

        try
        {
            Sniff(bytes, out _, out string extension);
            string path = Path.Combine(Folder, "mxui-" + Hash(bytes) + extension);

            // 幂等：内容一样就直接复用（可能还是上一次进程留下的）。
            if (File.Exists(path)) return path;

            System.IO.Directory.CreateDirectory(Folder);
            File.WriteAllBytes(path, bytes);

            lock (Gate)
            {
                Written.Add(path);
            }

            HookCleanup();
            return path;
        }
        catch
        {
            // 吞掉一切：临时目录不可写、磁盘满、路径过长……调用方对每一种的反应都是同一个"降级不画"。
            return null;
        }
    }

    /// <summary>
    /// 嗅探图片的 MIME 类型，供 <c>data:</c> URI 使用（Wasm 侧）。
    /// 认不出时按 <c>image/png</c> 兜底。
    /// </summary>
    public static string MimeTypeOf(byte[] bytes)
    {
        if (bytes is null || bytes.Length == 0) return "image/png";
        Sniff(bytes, out string mime, out _);
        return mime;
    }

    static string Folder => Path.Combine(Path.GetTempPath(), "mxui-images");

    /// <summary>
    /// 三种来源形态收敛到"一份字节"。<c>Path</c> 与空来源返回 <c>null</c>。
    ///
    /// <para>
    /// <b>为什么 <c>Stream</c> 要先读进 <c>byte[]</c></b>：与 <c>Android/ImageDecoder</c>、
    /// <c>WinForms/ImagePainter</c> 同一取舍 —— 流是一次性的、带游标位置；
    /// 读一次成字节，把不确定性收在一处（同时让"resize 后重解"不至于读到空流）。
    /// </para>
    /// </summary>
    static byte[]? Read(ImageSource source)
    {
        try
        {
            if (source.Bytes is { Length: > 0 } bytes) return bytes;

            if (source.Stream is { CanRead: true } stream)
            {
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                return buffer.ToArray();
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 内容哈希（<c>SHA-256</c> 前 8 字节 → 16 位十六进制）。
    ///
    /// <para>
    /// 只取前 8 字节：碰撞的后果仅仅是"两份不同内容指向同一个文件"，
    /// 需要 2^64 分之一的巧合，且真碰上也只是图错、不会崩。
    /// 文件名保持短一些，便于在临时目录里肉眼辨认。
    /// </para>
    /// </summary>
    static string Hash(byte[] bytes)
    {
        using var sha = SHA256.Create();
        byte[] digest = sha.ComputeHash(bytes);

        var text = new System.Text.StringBuilder(16);
        for (int i = 0; i < 8; i++) text.Append(digest[i].ToString("x2"));
        return text.ToString();
    }

    /// <summary>
    /// 按魔数嗅探格式，给出 MIME 与扩展名。
    ///
    /// <para>
    /// <b>为什么要嗅探而不是写死 <c>.png</c></b>：真实项目里贴图十有八九不是 PNG。
    /// 而<b>扩展名与 MIME 其实都不参与解码决策</b> —— GTK（gdk-pixbuf）、WinUI（WIC）
    /// 与浏览器都按<b>内容</b>选解码器，所以这条表猜错不会导致静默失败；
    /// 反过来，"文件没有像样的扩展名而被某个环节拒绝"才是更坏的结果。
    /// 兜底取 PNG，理由同此。
    /// </para>
    /// </summary>
    static void Sniff(byte[] bytes, out string mime, out string extension)
    {
        mime = "image/png";
        extension = ".png";

        if (bytes.Length >= 4 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return;   // PNG 就是兜底值

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            mime = "image/jpeg";
            extension = ".jpg";
            return;
        }

        if (bytes.Length >= 4 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38)
        {
            mime = "image/gif";
            extension = ".gif";
            return;
        }

        if (bytes.Length >= 2 && bytes[0] == 0x42 && bytes[1] == 0x4D)
        {
            mime = "image/bmp";
            extension = ".bmp";
            return;
        }

        // RIFF....WEBP
        if (bytes.Length >= 12
            && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
            && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
        {
            mime = "image/webp";
            extension = ".webp";
        }
    }

    static void HookCleanup()
    {
        if (_cleanupHooked) return;
        _cleanupHooked = true;

        try
        {
            AppDomain.CurrentDomain.ProcessExit += (_, __) => Cleanup();
        }
        catch
        {
            // 某些宿主没有这个事件（例如被嵌进别的运行时）：那就交给系统的临时目录清理。
            // 不为了"清理得干净"去冒任何风险 —— 提前删除的代价远大于留下几个文件。
        }
    }

    /// <summary>
    /// 进程退出时的尽力清理。
    /// <b>⚠️ 绝不可在进程中途调用</b> —— 见类注释里的寿命铁律（删早了 = 静默不画）。
    /// </summary>
    static void Cleanup()
    {
        try
        {
            List<string> paths;
            lock (Gate)
            {
                paths = new List<string>(Written);
                Written.Clear();
            }

            foreach (string path in paths)
            {
                try { File.Delete(path); }
                catch { /* 尽力而为 */ }
            }
        }
        catch
        {
            // 退出路径上不抛任何异常。
        }
    }
}
