// 与 ButtonHandler/TextBlockHandler 同一套别名约定：裸名 Size 被 Core 抢走。
using WinFormsSize = System.Drawing.Size;

using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// WinForms 桥的 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>：用 GDI（<see cref="System.Windows.Forms.TextRenderer"/>）
/// 量出文字的实际尺寸 —— 与 <see cref="TextBlockHandler"/> 画文字用的是<b>同一个引擎、
/// 同一份字体缓存</b>（<see cref="GdiFonts"/>），量出来的和画出来的同源。
///
/// <para>
/// 格式由 <see cref="TextLabel"/> 统一提供：<see cref="TextLayoutRequest.Wrapping"/> 和
/// <see cref="TextLayoutRequest.MaxLines"/> 参与测量；LineHeight、Direction、Language 本平台不支持，
/// 显示侧同样忽略。
/// </para>
///
/// <para>
/// <b>换算链</b>：<see cref="TextLabel"/> 按<b>物理像素</b>测量；用屏幕 DC 的 DPI 转回逻辑像素（<see cref="Dpi.BaseDpi"/> 基准）。
/// 字体本身是磅相对单位（见 <see cref="GdiFonts"/>），不参与 DPI 换算。
/// ⚠️ 混合 DPI 多显示器下，这里取的是进程启动时的系统 DPI —— 若测量发生在
/// 与主屏不同 DPI 的显示器上，结果会差一个缩放比。这是 GDI 测量没有"每窗口 DC"
/// 上下文的平台限制，能力矩阵如记录；单 DPI 环境下逐位精确。
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（<c>IMeasureCapability&lt;TextLayoutRequest&gt;.Measure</c> 在布局链上被调用，
/// 任何失败返回 <see cref="Size.Zero"/> —— 见该方法的注释）。
/// </para>
/// </summary>
public class TextMeasurer : IMeasureCapability<TextLayoutRequest>
{
    /// <summary>屏幕 DC 的 DPI。GDI 测量没有控件上下文，这里取进程视角的系统值（见类注释的混合 DPI 说明）。</summary>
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
    public Size Measure(TextLayoutRequest request)
    {
        try
        {
            var font = GdiFonts.FromDescriptor(request.Style)
                ?? System.Windows.Forms.Control.DefaultFont;

            double scale = ScreenDpi / Dpi.BaseDpi;
            // 与 Dpi.ToDevice 同样取整，测量用的宽度就是控件得到的宽度。
            var width = request.Constraint.Width * scale;
            var device = TextLabel.Measure(request.Text, font, width >= 1 && width < int.MaxValue
                ? (int)Math.Round(width, MidpointRounding.AwayFromZero) : int.MaxValue, request.Wrapping, request.MaxLines);
            return new Size(device.Width / scale, device.Height / scale);
        }
        catch
        {
            // 测量失败不能让布局炸掉 —— 返回 0（缺省尺寸语义，见 IMeasureCapability<TextLayoutRequest>.Measure）。
            return Size.Zero;
        }
    }
}
