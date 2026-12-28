namespace MicroSugar.Mxui.Media;

/// <summary>
/// 贴图的缩放语义 —— 回答"当图像的自然尺寸与目标盒子的宽高比不一致时怎么办"。
///
/// <para>
/// 四种取值的名字与语义<b>刻意对齐 CSS <c>background-size</c> 与 WPF / WinUI 的 <c>Stretch</c></b> ——
/// 这两套概念在业界已经稳定，用户看到名字就能预期结果，不需要查文档：
/// <list type="bullet">
/// <item><b><see cref="None"/></b> —— 不缩放，按自然尺寸居中
/// （CSS <c>background-size: auto</c>）。图比盒子大时超出部分被裁剪。</item>
/// <item><b><see cref="Fill"/></b> —— 拉伸到填满整个盒子，<b>不保持宽高比</b>
/// （CSS <c>background-size: 100% 100%</c>）。宽高比不一致时图像会变形。</item>
/// <item><b><see cref="Uniform"/></b> —— 等比缩放，直到图像<b>完全放得下</b>
/// （CSS <c>background-size: contain</c>）。会按需在某个方向留白。</item>
/// <item><b><see cref="UniformToFill"/></b> —— 等比缩放，直到<b>铺满整个盒子</b>
/// （CSS <c>background-size: cover</c>）。超出部分被裁剪，不留白。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>命名为什么不叫 <c>Stretch</c></b>：WinUI 桥的现实代码里有
/// <c>using Microsoft.UI.Xaml.Media;</c>，而那里已经存在一个 <c>Stretch</c>。
/// 同名会让每一个使用点都必须写全限定（CS0104）。加 <c>Image</c> 前缀既避开撞车，
/// 也正好与本类型只描述"图像怎么摆"的职责范围相符。
/// </para>
/// <para>
/// 另一个候选名 <c>StretchMode</c> 被否掉，是因为本框架已有 <c>RenderMode</c> ——
/// <c>*Mode</c> 后缀在本仓库里表示"换一条渲染管线"，而这里只是同一个管线里的一个参数。
/// </para>
/// </summary>
public enum ImageStretch
{
    /// <summary>不缩放，按自然尺寸居中；超出盒子的部分被裁剪。</summary>
    None,

    /// <summary>拉伸填满盒子，不保持宽高比（可能变形）。</summary>
    Fill,

    /// <summary>等比缩放到完全放得下（若干方向会留白）。</summary>
    Uniform,

    /// <summary>等比缩放到铺满盒子（超出部分被裁剪，不留白）。</summary>
    UniformToFill,
}
