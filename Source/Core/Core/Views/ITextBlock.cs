using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui;

/// <summary>
/// 「静态文本」的意图声明 —— native 映射路线的只读文字控件。
///
/// <para>
/// <b>它解决什么</b>：文本渲染（字形、IME 的候选框定位、无障碍的朗读、系统级字体回退）
/// 是 README 立项时"为什么主要控件走原生映射"的第一批理由，而此前框架里
/// 唯一的文本控件是自绘路线的 <c>DrawingTextBlock</c>（画在自绘表面里，
/// 进不了原生容器）。<see cref="ITextBlock"/> 是 native 路线的对应物：
/// 八个平台各自映射到自家的静态文本控件（WinForms <c>Label</c>、GTK <c>Gtk.Label</c>、
/// Android <c>TextView</c>、iOS <c>UILabel</c>……），文字由平台渲染，取文本的
/// <b>自然尺寸</b>（<c>TextBlock.GetNaturalSize</c> → <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>）
/// 也由平台文本引擎给出 —— 量出来的和画出来的同源。
/// </para>
///
/// <para>
/// <b>与自绘路线并存，语义刻意对齐</b>：属性集与类型镜像自绘的 <c>IDrawingTextBlock</c>
/// （<see cref="TextLayoutWrapping"/> / <see cref="TextLayoutTrimming"/> 等枚举直接复用
/// Core 里的同一套），唯一差别是 <see cref="IForeground.Foreground"/>：native 路线是
/// <c>Color?</c>（<c>null</c> = 不干预，保留平台主题外观，见 <see cref="IForeground"/>），
/// 自绘路线是非空 <see cref="Media.Color"/>（自绘没有"主题"可回退）。
/// 两条路线各自独立呈现（native 进原生容器、自绘进 DrawingSurface），
/// 但一份排版意图在两边语义一致。
/// </para>
///
/// <para>
/// <b>平台支持差异走能力矩阵</b>：不是每个平台的静态文本控件都能表达全部十项属性
/// （WinForms <c>Label</c> 就不支持自动换行）。表达不了的平台在 handler 里静默降级，
/// 与按钮/标题栏等既有控件同一姿态。
/// </para>
/// </summary>
public interface ITextBlock : IView, IVirtualView, IForeground
{
    /// <summary>显示的文字。默认 <c>null</c>（空文本）。</summary>
    string? Text { get; set; }

    /// <summary>
    /// 文字的排版样式（族、号、粗斜体）。默认 <c>new FontDescriptor()</c> =
    /// 应用默认字族；未配置 Fonts.DefaultFamily 时保留平台主题字体。
    /// 显式 FontFamily.System 可退出应用默认字族选择。
    /// </summary>
    FontDescriptor TextStyle { get; set; }

    /// <summary>换行策略。默认 <see cref="TextLayoutWrapping.NoWrap"/>。</summary>
    TextLayoutWrapping Wrapping { get; set; }

    /// <summary>约束宽度内的水平对齐。默认 <see cref="TextLayoutAlignment.Start"/>。</summary>
    TextLayoutAlignment TextAlignment { get; set; }

    /// <summary>内容超宽（或超行数）时的省略方式。默认 <see cref="TextLayoutTrimming.None"/>。</summary>
    TextLayoutTrimming Trimming { get; set; }

    /// <summary>段落方向。默认 <see cref="TextLayoutDirection.Auto"/>（由平台 bidi 解析）。</summary>
    TextLayoutDirection Direction { get; set; }

    /// <summary>最大可见行数，<c>null</c> 表示不限。默认 <c>null</c>。</summary>
    int? MaxLines { get; set; }

    /// <summary>显式行盒高度（逻辑像素），<c>null</c> 表示用字体原生行高。默认 <c>null</c>。</summary>
    double? LineHeight { get; set; }

    /// <summary>BCP-47 语言偏好（影响断行与字体回退的偏好），<c>null</c> 表示交给平台。默认 <c>null</c>。</summary>
    string? Language { get; set; }
}
