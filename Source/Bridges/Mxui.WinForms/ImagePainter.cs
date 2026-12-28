using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using MicroSugar.Mxui.Media;
using GdiBitmap = System.Drawing.Bitmap;
using GdiGraphics = System.Drawing.Graphics;
using GdiImage = System.Drawing.Image;
using GdiRectangleF = System.Drawing.RectangleF;
// ⚠️ 别名刻意<b>不</b>叫 `WinForms`：本文件的命名空间就是 `MicroSugar.Mxui.WinForms`，
// 而 C# 的简单名查找是"命名空间成员先于 using 别名" —— 于是 `WinForms.ImageLayout`
// 会被解析成 `MicroSugar.Mxui.WinForms.ImageLayout`（CS0234），别名根本轮不到。
using Forms = System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// 贴图（<see cref="ImageBrush"/>）在 WinForms 上的解码与绘制。
///
/// <para>
/// <b>为什么需要它</b>：与 <see cref="GradientPainter"/> 同一个理由 ——
/// 容器的 <c>PanelHandler</c> 与窗口的 <c>WindowHandler</c> 要做的是<b>同一件事</b>，
/// 各写一遍则"同一份 Brush 在容器与窗口上画出不同结果"只是时间问题。
/// 另外它把"解码很贵"这件事收口成一处缓存，避免每个使用点各自决定要不要缓存。
/// </para>
///
/// <para>
/// <b>几何一分钱都不在这里算</b>：目标矩形全部来自
/// <see cref="ImageProjection"/>（Core 侧平台无关的换算），
/// 本类只做它做不了的两件事 —— 把"图像像素"解出来、把逻辑矩形换成 GDI+ 的物理矩形。
/// </para>
///
/// <para>
/// <b>⚠️ 逻辑空间 vs 物理空间（本类唯一容易写错的地方）</b>：
/// <see cref="ImageProjection"/> 的 <c>Box</c> 与 <c>DestRectPx</c> 契约都是<b>逻辑像素</b>
/// （见其类型注释），而 WinForms 的 <c>ClientSize</c> 与 GDI+ 的坐标都是<b>物理像素</b>。
/// 所以这里是"逻辑空间投影 → 乘回缩放得到物理矩形"，
/// 与同目录 <see cref="Dpi"/> 处理 <c>CornerRadius</c> / <c>BorderThickness</c> 的规则完全一致。
/// </para>
///
/// <para>
/// <b>为什么图像自身像素数被当作逻辑单位</b>：这是 CSS 的语义
/// （<c>background-size: auto</c> 时图像固有尺寸就是 CSS px），也是 Core 侧
/// <see cref="ImageStretch.None"/> 的定义 —— 于是 150% 缩放下 WinForms 与
/// GTK / Wasm 画出同样大的图。⚠️ 原生 <c>BackgroundImageLayout</c> 做不到这一点
/// （实测：它按物理像素 1:1 摆放），这正是 <see cref="CanUseNativeLayout"/>
/// 把 <see cref="ImageStretch.None"/> 排除掉的原因。
/// </para>
/// </summary>
internal sealed class ImagePainter : IDisposable
{
    // 解码结果与它的键。一个 Handler 同一时刻只有一个 Background，
    // 所以这里只需要"一格记忆"，不需要字典、也就没有增长与淘汰策略要管。
    //
    // 命中判据是 ImageSource 的**值相等** —— 这正是 Core 给 ImageSource 补
    // IEquatable 时说的"自然尺寸缓存的键前提"落到实处的样子：
    // 若它退化成引用比较，同一张图每次被 new 出来的 ImageSource 都会判为"变了"
    // → 每趟布局重新解码一次 PNG。
    ImageSource? _key;
    GdiBitmap? _bitmap;

    /// <summary>当前是否已经解出一张可用的图。<see cref="TryGet"/> 之前为 <c>false</c>。</summary>
    public bool HasImage => _bitmap is not null;

    /// <summary>
    /// 取（必要时解码）<paramref name="source"/> 对应的位图与其自然尺寸（逻辑单位）。
    ///
    /// <para>
    /// <b>绝不抛异常</b>：路径不存在、文件不是图像、流已关闭都是常态
    /// （设置 <c>Background</c> 常发生在布局与资源就绪之前），
    /// 此时返回 <c>false</c>，由调用方按"本平台画不了"降级 ——
    /// 与 <see cref="IBackgroundSetter"/> 的契约一致。
    /// </para>
    ///
    /// <para>
    /// <b>自然尺寸是逻辑单位</b>：直接取位图的像素宽高，理由见类型注释。
    /// </para>
    /// </summary>
    public bool TryGet(ImageSource source, out GdiBitmap bitmap, out Size naturalSize)
    {
        // 键相等 → 复用上一次的解码结果。这是本类存在的全部理由。
        if (_bitmap is not null && _key is not null && _key.Equals(source))
        {
            bitmap = _bitmap;
            naturalSize = new Size(_bitmap.Width, _bitmap.Height);
            return true;
        }

        var decoded = Decode(source);
        if (decoded is null)
        {
            // 解码失败：把旧的那份也放掉 —— 留着它只会让"当前这张图"与缓存不一致。
            Clear();
            bitmap = null!;
            naturalSize = Size.Zero;
            return false;
        }

        Clear();
        _key = source;
        _bitmap = decoded;
        bitmap = decoded;
        naturalSize = new Size(decoded.Width, decoded.Height);
        return true;
    }

    /// <summary>放掉当前缓存的位图。换图、解码失败、断开连接时调用。</summary>
    public void Clear()
    {
        _bitmap?.Dispose();
        _bitmap = null;
        _key = null;
    }

    /// <inheritdoc />
    public void Dispose() => Clear();

    // ——————————————————————————————————————————————————————————————
    // 原生 vs 自绘的路由（探针实测决定，见 CanUseNativeLayout 注释）
    // ——————————————————————————————————————————————————————————————

    /// <summary>
    /// 这一档贴图能不能交给原生的 <c>BackgroundImage</c> + <c>BackgroundImageLayout</c> 画。
    ///
    /// <para>
    /// <b>实测结论（2026-09-16 一次性探针，100×50 测试图 / 400×300 盒子 / 本机 150%）</b>：
    /// <list type="table">
    /// <item><term><c>Stretch</c>（= <see cref="ImageStretch.Fill"/>)</term>
    ///   <description>实测铺满整个盒子 → 与 <see cref="ImageProjection"/> 一致 ✅</description></item>
    /// <item><term><c>Zoom</c>（= <see cref="ImageStretch.Uniform"/>)</term>
    ///   <description>实测 (0,50,400,200) → 与投影逐项一致 ✅</description></item>
    /// <item><term><c>Center</c>（= <see cref="ImageStretch.None"/>)</term>
    ///   <description>实测 (150,125,<b>100,50</b>) → <b>图像像素 = 物理像素</b>，
    ///     而逻辑语义要求 150% 下是 150×75 ❌ 分叉</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么只有这两档可以留在原生</b>：它们都是<b>比例驱动</b>的
    /// （目标尺寸 = 盒子尺寸 × 一个由宽高比定出的系数），
    /// 逻辑与物理的换算因子在分子分母上各出现一次、自己约掉了，
    /// 于是"按物理算"与"按逻辑算"结果必然相同。
    /// <see cref="ImageStretch.None"/> 是<b>绝对尺寸</b>语义（1× 不缩放），
    /// 单位不会约掉，于是原生的物理像素解释与 Core 的逻辑像素契约就分叉了。
    /// </para>
    ///
    /// <para>
    /// <b>为什么 <see cref="ImageStretch.UniformToFill"/> 必然自绘</b>：
    /// <c>ImageLayout</c> 枚举只有 <c>None / Tile / Center / Stretch / Zoom</c>，
    /// <b>没有 cover 语义</b>（实测 Enum.GetNames 确认）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么圆角非 0 时一律自绘</b>：原生背景图<b>不认圆角</b> ——
    /// 实测在一个 300×200 的控件上设原生背景图 + 自绘圆角填充（半径 60），
    /// 四角 <b>4/4</b> 都露出了图像色。这与仓库既有的
    /// <c>NeedsRoundedFill</c>（"圆角非 0 时纯色也不能走 BackColor"）是同一条规则。
    /// </para>
    /// </summary>
    public static bool CanUseNativeLayout(ImageBrush brush, CornerRadius cornerRadius)
        => brush.Stretch is ImageStretch.Fill or ImageStretch.Uniform && cornerRadius.IsZero;

    /// <summary>
    /// 自绘档对应的 <c>ImageLayout</c>。<b>只对
    /// <see cref="CanUseNativeLayout"/> 放行的两档有意义</b> ——
    /// 另外两档没有等价的枚举值（这也是它们必须自绘的原因）。
    /// </summary>
    public static Forms.ImageLayout ToNativeLayout(ImageStretch stretch) => stretch switch
    {
        ImageStretch.Fill => Forms.ImageLayout.Stretch,
        ImageStretch.Uniform => Forms.ImageLayout.Zoom,
        // 调用方不该走到这里（CanUseNativeLayout 已排除）。退回 Stretch 而不是抛：
        // 背景映射是全框架"绝不抛"契约的一部分，宁可画得不对也不要崩掉整个布局链。
        _ => Forms.ImageLayout.Stretch,
    };

    // ——————————————————————————————————————————————————————————————
    // 绘制
    // ——————————————————————————————————————————————————————————————

    /// <summary>
    /// 把 <paramref name="bitmap"/> 按 <paramref name="brush"/> 的缩放语义画满
    /// <paramref name="control"/> 的客户区。
    ///
    /// <para>
    /// <b>溢出由调用方裁剪</b>：<see cref="ImageStretch.UniformToFill"/> 与
    /// "图比盒子大的 <see cref="ImageStretch.None"/>"都会让目标矩形超出客户区，
    /// 这是正常情况。GDI+ 的 <c>Graphics</c> 在 <c>Paint</c> 里本来就裁到客户区，
    /// 若容器还有圆角，调用方要额外按圆角路径收紧一次裁剪（见 <c>PanelHandler.PaintFill</c>）。
    /// </para>
    /// </summary>
    public static void DrawFill(GdiGraphics graphics, Forms.Control control, GdiBitmap bitmap, ImageBrush brush)
    {
        var client = control.ClientSize;
        if (client.Width <= 0 || client.Height <= 0) return;   // 还没布局，无从下笔

        double scale = Dpi.Scale(control);

        // 逻辑空间投影（见类型注释），再乘回缩放变成 GDI+ 的物理矩形。
        var boxLogical = new Size(client.Width / scale, client.Height / scale);
        var naturalLogical = new Size(bitmap.Width, bitmap.Height);
        var projection = ImageProjection.Project(brush, naturalLogical, boxLogical);
        if (projection.IsDegenerate) return;

        var dest = projection.DestRectPx;
        var target = new GdiRectangleF(
            (float)(dest.X * scale),
            (float)(dest.Y * scale),
            (float)(dest.Width * scale),
            (float)(dest.Height * scale));

        // 重采样模式显式设定并还原：GDI+ 的默认是 Bilinear，放大时明显糊，
        // 而缩小比例大时（UniformToFill 常见）双三次更接近其它平台的观感。
        // 用完还原是为了不污染调用方在同一根 Paint 回调后面的绘制（描边等）。
        var savedInterpolation = graphics.InterpolationMode;
        var savedPixelOffset = graphics.PixelOffsetMode;

        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

        try
        {
            graphics.DrawImage(bitmap, target);
        }
        finally
        {
            graphics.InterpolationMode = savedInterpolation;
            graphics.PixelOffsetMode = savedPixelOffset;
        }
    }

    // ——————————————————————————————————————————————————————————————
    // 解码
    // ——————————————————————————————————————————————————————————————

    /// <summary>
    /// 把三种 <see cref="ImageSource"/> 形态统一解成一张<b>自有的</b>位图。
    /// 失败返回 <c>null</c>（不抛）。
    ///
    /// <para>
    /// <b>为什么要"拷进新位图"而不是直接用 <c>Image.FromStream</c> 的结果</b>：
    /// GDI+ 的那个对象<b>依赖流一直开着</b>（关掉流之后绘制会抛），
    /// 而 <c>Image.FromFile</c> 还会<b>锁住文件</b>直到对象被释放 ——
    /// 对"用户随时可能换图 / 删图"的框架来说这是难查的隐性耦合。
    /// 拷一份的代价只是一张位图的内存，换来的是"我们完全拥有它"。
    /// </para>
    /// </summary>
    static GdiBitmap? Decode(ImageSource source)
    {
        byte[]? bytes = ReadBytes(source);
        if (bytes is null || bytes.Length == 0) return null;

        try { return DecodeBitmap(bytes); }
        catch
        {
            // 路径不存在 / 不是图像 / 数据损坏 —— 全部收敛到"解不出来"，
            // 与 IBackgroundSetter 的"绝不抛"契约一致。
            return null;
        }
    }

    /// <summary>Decodes on any thread. The result owns its pixels; damaged data throws.</summary>
    internal static GdiBitmap DecodeBitmap(byte[] bytes)
    {
        using var stream = new System.IO.MemoryStream(bytes, writable: false);
        using var raw = GdiImage.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);

        // 32bppArgb：贴图可能带 alpha（PNG），别的格式会让 alpha 通道丢失或预乘错误。
        var owned = new GdiBitmap(raw.Width, raw.Height, PixelFormat.Format32bppArgb);
        using var g = GdiGraphics.FromImage(owned);
        // 先清成全透明，否则新建位图的未定义像素会参与后面的 alpha 合成。
        g.Clear(System.Drawing.Color.Transparent);
        g.DrawImage(raw, 0, 0, raw.Width, raw.Height);
        return owned;
    }

    /// <summary>
    /// 取来源的原始字节。<see cref="ImageSource.Path"/> 与 <see cref="ImageSource.Asset"/>
    /// 都走文件（资源名先经 <see cref="ImageSource.ToLocalFilePath"/> 按桌面约定换算成绝对路径），
    /// <see cref="ImageSource.Bytes"/> 直接用，<see cref="ImageSource.Stream"/> 读到结束。
    /// </summary>
    static byte[]? ReadBytes(ImageSource source)
    {
        try
        {
            if (source.ToLocalFilePath() is { Length: > 0 } path)
            {
                return System.IO.File.Exists(path) ? System.IO.File.ReadAllBytes(path) : null;
            }

            if (source.Bytes is { Length: > 0 } bytes) return bytes;

            if (source.Stream is { } stream)
            {
                // 从当前位置读到结束 —— ImageSource 的文档已声明"流是一次性的、
                // 解码通常读到末尾"，这里如实照做，不去玩 seek 回退（那会在
                // 不可寻址的流上抛异常，把一个"读不到"变成崩溃）。
                if (stream.CanRead)
                {
                    using var buffer = new System.IO.MemoryStream();
                    stream.CopyTo(buffer);
                    return buffer.ToArray();
                }
            }

            return null;
        }
        catch
        {
            return null;
        }
    }
}
