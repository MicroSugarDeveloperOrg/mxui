using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>
/// 剪切板位图 —— 跨平台剪切板图片的<b>中立表示</b>。
///
/// <para>
/// <b>为什么不用 <c>DrawingImage"</c></b>：那住在 Render 程序集，而八个主桥
/// 按分层约束只引用 Core（见 README）。剪切板图片的字节口径恰好极薄 ——
/// 8-bit sRGB RGBA —— 一个不可变 record 就够，不值得为主桥开一条 Render 引用。
/// </para>
///
/// <para>
/// <b>字节约定</b>：<see cref="Rgba32"/> 是行优先、每像素 4 字节（R/G/B/A）、
/// 长度恒等于 <c>PixelWidth × PixelHeight × 4</c>。构造时校验长度与正尺寸 ——
/// 一个尺寸与字节对不上的位图在每个平台上的下场都是"渲染花屏"式的静默 bug，
/// 早失败好过八处防御。
/// </para>
/// </summary>
public sealed class ClipboardImage
{
    public int PixelWidth { get; }
    public int PixelHeight { get; }
    public byte[] Rgba32 { get; }

    public ClipboardImage(int pixelWidth, int pixelHeight, byte[] rgba32)
    {
        if (pixelWidth <= 0) throw new ArgumentOutOfRangeException(nameof(pixelWidth));
        if (pixelHeight <= 0) throw new ArgumentOutOfRangeException(nameof(pixelHeight));
        if (rgba32 is null) throw new ArgumentNullException(nameof(rgba32));
        var expected = checked(pixelWidth * pixelHeight * 4);
        if (rgba32.Length != expected)
            throw new ArgumentException(
                $"RGBA buffer length {rgba32.Length} does not match {pixelWidth}×{pixelHeight}×4 = {expected}.",
                nameof(rgba32));
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        Rgba32 = rgba32;
    }
}
