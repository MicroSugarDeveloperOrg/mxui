namespace MicroSugar.Mxui.Media;

using System;

/// <summary>
/// 贴图画笔：用一张图像填充整块区域。
///
/// <para>
/// 这是 <see cref="Brush"/> 的第四种形态，与 <see cref="SolidColorBrush"/>、
/// <see cref="LinearGradientBrush"/>、<see cref="RadialGradientBrush"/> 并列。
/// 它与三个渐变兄弟的区别只有一个：填充内容的来源是<b>外部图像</b>而不是算术表达式，
/// 因此多了一层"要不要解码、解码后多大"的依赖（见下）。
/// </para>
///
/// <para>
/// <b>缩放语义</b>：由 <see cref="Stretch"/> 决定图像与盒子宽高比不一致时怎么摆，
/// 具体几何统一由 <see cref="ImageProjection"/> 换算。默认
/// <see cref="ImageStretch.UniformToFill"/>（<c>cover</c>）——
/// 背景贴图最常见的意图是"铺满、不留白"，而 WPF 的默认 <c>Fill</c> 会拉伸变形，
/// 是最少被想要的那种。<b>这是有意偏离 WPF 默认值</b>，写在文档里免得被当成笔误。
/// </para>
///
/// <para>
/// <b>值语义依赖 <see cref="ImageSource"/> 的相等实现</b>：
/// 本类的 <see cref="Brush.Equals(Brush)"/> 直接比较 <see cref="Source"/>。
/// 若 <see cref="ImageSource"/> 退化成引用比较，同一个路径每次构造都会判为"变了"，
/// 于是每趟布局都重写原生属性并<b>重新解码图像</b>。两者必须同批落地。
/// </para>
///
/// <para>
/// <b>不能用于描边</b>：<see cref="IBorder.BorderBrush"/> 的类型虽然是 <see cref="Brush"/>，
/// 但"贴图沿边框绕一圈"在 CSS 与原生九条路上都没有对应语义（九宫格切片会把图切碎，
/// 与径向渐变描边是同一类问题）。各平台对贴图描边一律<b>降级不画</b> ——
/// 这是有依据的取舍，不是漏了分支。
/// </para>
///
/// <para>
/// <b>命名提醒</b>：本类型不加框架前缀，因此与 WinUI 的
/// <c>Microsoft.UI.Xaml.Media.ImageBrush</c> 撞名（CS0104）。
/// 平台代码里请写全名 —— 好在这是编译期错误而不是静默遮蔽。
/// </para>
///
/// <para>
/// <b>平台落地现状（2026-09 收口）</b>：八个平台的通路都已落地，且<b>三种来源形态</b>
/// （<see cref="ImageSource.Path"/> / <see cref="ImageSource.FromBytes"/> /
/// <see cref="ImageSource.FromStream"/>）在八个平台上都支持。
/// 四条"URI 型"平台（GTK3 / GTK4 / WinUI / Wasm）拿不到内存指针，收敛方式按各自能力分两类：
/// GTK3 / GTK4 / WinUI <b>落临时文件</b>后当普通路径用（GTK3 是被迫的 —— 它的 CSS 解析器接受
/// <c>data:</c> 却渲染零像素，而两版 GTK 又必须给出同一段声明串）；Wasm 内联 <c>data:</c>
/// （浏览器里没有文件系统）。临时文件的寿命有一条实测出来的硬约束，见共享项目的 <c>ImageBytes</c>。
/// </para>
/// </summary>
public sealed class ImageBrush : Brush
{
    /// <summary>贴图来源。不可能是 <c>null</c>（构造期已拒绝）。</summary>
    public ImageSource Source { get; }

    /// <summary>缩放语义。决定图像与盒子宽高比不一致时怎么摆。</summary>
    public ImageStretch Stretch { get; }

    /// <summary>
    /// 用指定来源与缩放语义构造。
    /// </summary>
    /// <param name="source">贴图来源。</param>
    /// <param name="stretch">
    /// 缩放语义。默认 <see cref="ImageStretch.UniformToFill"/>（铺满不留白）。
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> 为 <c>null</c>。</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="stretch"/> 是未定义的枚举值（例如 <c>(ImageStretch)99</c>）。
    ///
    /// <para>
    /// 在这里拒绝而不是留给平台，理由与 <see cref="LinearGradientBrush"/> 校验色标数量一致：
    /// 八个平台会对"认不出的缩放模式"各自降级（有的画原尺寸、有的当 <c>Fill</c>、
    /// 有的直接不画），同一个输入八种结果。在入口拒绝是唯一能保证
    /// "八个平台画出同一个结果"的做法 —— 因为根本不会有这种 Brush 流到平台上。
    /// </para>
    /// </exception>
    public ImageBrush(ImageSource source, ImageStretch stretch = ImageStretch.UniformToFill)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));

        switch (stretch)
        {
            case ImageStretch.None:
            case ImageStretch.Fill:
            case ImageStretch.Uniform:
            case ImageStretch.UniformToFill:
                break;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(stretch), stretch, "未定义的缩放模式。");
        }

        Source = source;
        Stretch = stretch;
    }

    /// <inheritdoc />
    protected override bool EqualsCore(Brush other)
        => other is ImageBrush image
           && image.Stretch == Stretch
           && image.Source == Source;

    /// <inheritdoc />
    protected override int GetHashCodeCore()
    {
        // 手写组合，与 LinearGradientBrush / Color 保持一致
        //（System.HashCode 是 .NET Standard 2.1 才有的类型）。
        unchecked
        {
            return (Source.GetHashCode() * 397) ^ (int)Stretch;
        }
    }

    /// <inheritdoc />
    public override string ToString() => $"ImageBrush({Source}, {Stretch})";
}
