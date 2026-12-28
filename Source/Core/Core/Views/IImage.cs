using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>
/// 「图片显示」的意图声明 —— native 映射路线的只读图片控件。
///
/// <para>
/// <b>它解决什么</b>：图片是 README 立项时"内容固有尺寸"的另一大来源
///（文本之外），也是 roadmap 点名的第二批控件（"TextBox/IME 与图片控件是
/// 后续独立工作"）。自绘路线已有 <c>DrawingImageView</c>（画在自绘表面里），
/// 两条路线并存不互通 —— 但一份图片语义在两边一致：
/// <see cref="ImageSource"/>（四种形态、不可变、
/// 值相等可作各桥解码缓存键），<see cref="ImageStretch"/>（对齐 CSS background-size / WPF Stretch）。
/// </para>
///
/// <para>
/// <b>自然尺寸走 <c>IMeasureCapability&lt;ImageSource&gt;</c></b>：图片解码在 Core 做不了
///（netstandard2.0 不能拖解码器；自绘路线的解码器住在 Render 工程），
/// 与文本测量同一立场 —— 桥接层注册的同步服务，各桥用自家解码器实现。
/// <see cref="Stretch"/> 不影响自然尺寸（自然 = 图片的原始比例，
/// 缩放语义是"摆进盒子时"的事）。
/// </para>
///
/// <para>
/// <b>纯展示叶子</b>：没有事件、没有双向数据流（与 TextBox 相比简单一档）。
/// 解码失败（文件不存在 / 格式不支持）在平台侧静默降级为空白 ——
/// 加载失败事件与异步加载是后续工作。
/// </para>
///
/// <para>
/// <b>平台支持差异走能力矩阵</b>：WinUI/Wasm 的同步解码有平台障碍
///（解码 API 只有异步 / 需图片加载完成），自然尺寸测量在该两桥降级；
/// </para>
/// </summary>
public interface IImage : IView, IVirtualView
{
    /// <summary>要显示的图片。默认 <c>null</c>（不显示）。</summary>
    ImageSource? Source { get; set; }

    /// <summary>
    /// 图片在盒子里的缩放语义（见 <see cref="ImageStretch"/> 的四种取值）。
    /// 默认 <see cref="ImageStretch.Uniform"/> —— 等比缩放到完全放得下，
    /// 这是独立图片控件的心智模型（与 <see cref="ImageBrush"/> 的
    /// <c>UniformToFill</c> 默认不同：背景填充要铺满，控件显示要不变形）。
    /// </summary>
    ImageStretch Stretch { get; set; }
}
