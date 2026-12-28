using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// WinForms 桥的 <c>IMeasureCapability&lt;ImageSource&gt;</c>：用 GDI+（<see cref="ImagePainter"/>
/// 的解码缓存）量出图片的原始尺寸 —— 与 <see cref="ImageHandler"/> 渲染图片用的是
/// <b>同一个解码器、同一份缓存</b>，量出来的和画出来的同源。
///
/// <para>
/// <b>换算链</b>：解码器给的是图片的<b>像素</b>尺寸；用屏幕 DC 的 DPI 转回逻辑像素
///（与 <see cref="TextMeasurer"/> 同一个 probe、同一条纪律 —— <c>Dpi.ToDevice</c>
/// 的严格互逆）。⚠️ 与 ImageBrush 背景通路的口径差异：那边把像素当逻辑值直接用
///（naturalSize 只参与"源矩形比例"计算，单位无关紧要），而本服务的输出是
/// <b>绝对逻辑尺寸</b>（Auto 行列/StackPanel 求和的布局输入），必须除 DPI。
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（在布局链上被调用；来源不存在/格式不支持/解码失败
/// 返回 <see cref="Size.Zero"/> —— 与"没注册"在调用方眼里同义）。
/// </para>
/// </summary>
public class ImageMeasurer : IMeasureCapability<ImageSource>
{
    // 与 ImageHandler 渲染共用一份解码缓存：static（进程生命周期，GdiFonts 同一风格），
    // 测量解码过的图渲染时直接命中，不重复解码。
    static readonly ImagePainter Painter = new();

    /// <summary>屏幕 DC 的 DPI。与 <see cref="TextMeasurer"/> 同一个取值方式（进程视角系统值，见其注释）。</summary>
    static readonly double ScreenDpi = QueryScreenDpi();

    static double QueryScreenDpi()
    {
        try
        {
            using var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero);
            return g.DpiX;
        }
        catch
        {
            // 连 DC 都拿不到（极端环境）——按 96 处理，测量退化为 1:1，不抛。
            return Dpi.BaseDpi;
        }
    }

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Size Measure(ImageSource source)
    {
        try
        {
            if (!Painter.TryGet(source, out var bitmap, out var naturalSize))
                return Size.Zero;

            double scale = ScreenDpi / Dpi.BaseDpi;
            return new Size(naturalSize.Width / scale, naturalSize.Height / scale);
        }
        catch
        {
            // 测量失败不能让布局炸掉 —— 返回 0（缺省尺寸语义，见 IMeasureCapability<ImageSource>.Measure）。
            return Size.Zero;
        }
    }
}
