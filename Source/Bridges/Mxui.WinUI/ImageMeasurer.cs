using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// WinUI 桥的 <c>IMeasureCapability&lt;ImageSource&gt;</c>：<b>v1 降级实现</b>。
///
/// <para>
/// <b>为什么降级</b>：WinUI 的图片解码只有异步形态 —— <c>BitmapImage</c> 的像素尺寸
/// 要等 <c>ImageOpened</c> 事件、<c>BitmapDecoder</c> 全是 async API —— 而
/// <c>IMeasureCapability&lt;ImageSource&gt;.Measure</c> 的契约是<b>同步</b>（在布局链上被调用）。
/// 异步方案的落点是解码完成回调 + InvalidateMeasure（
/// 是框架第一条"异步固有尺寸"通路，需单独设计）。
/// </para>
///
/// <para>
/// <b>为什么还要注册</b>：与 <see cref="PointerMonitorProvider"/> 的 Mode=None 同一姿态
/// —— "本平台量不出"要<b>写在启动代码里</b>，而不是让应用从"没注册"里去猜。
/// 不注册也能跑（兜底同样返回 Zero），注册是把这一位显式审过。
/// </para>
/// </summary>
public class ImageMeasurer : IMeasureCapability<ImageSource>
{
    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Size Measure(ImageSource source)
    {
        // 同步解码在 WinUI 不可得 —— 恒返回 Zero（降级语义：显式尺寸可用，
        // Auto 行列拿不到图片真实大小；见类型注释）。
        return Size.Zero;
    }
}
