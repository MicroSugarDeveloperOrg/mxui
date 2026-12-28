using System;

using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>
/// 图片显示：native 映射路线的只读图片控件（意图接口见 <see cref="IImage"/>）。
///
/// <para>
/// <b>尺寸语义</b>：显式设了 <c>Width</c>/<c>Height</c> 就按叶子控件的通用规则走
///（显式值夹约束，见 <see cref="View.GetNaturalSize"/>）；<b>没设的那一维</b>经
/// <c>IMeasureCapability&lt;ImageSource&gt;</c> 用平台解码器量出图片的原始尺寸（逻辑像素）——
/// 这是本类对 <see cref="View.GetNaturalSize"/> 通道的第二次使用（文本之后）。
/// 由此 StackPanel 里不再塌 0、Grid 的 Auto 行列能吃到图片的真实大小。
/// <see cref="Stretch"/> 不影响自然尺寸（自然 = 原始比例，缩放是"摆进盒子时"的事）。
/// </para>
///
/// <para>
/// <b>测量与缓存</b>：测量输入就是 <see cref="ImageSource"/> 本身 —— 它不可变、
/// 值相等（Bytes 形态按内容、其余按引用），天然是缓存键，与各桥解码缓存同键。
/// 单槽缓存：来源没变就复用上次结果；<see cref="Source"/> 变更产生新键，自动重测
///（属性的 <c>propertyChanged</c> 释放旧来源，再用 <see cref="View.InvalidateMeasure"/>
/// 把布局标脏）。
/// </para>
///
/// <para>
/// <b>降级</b>：应用没注册 <c>IMeasureCapability&lt;ImageSource&gt;</c>（或平台解码不了该来源）
/// 时，固有尺寸按 0 处理 —— 显式尺寸照常，缺省即 0。
/// </para>
/// </summary>
public class Image : View, IImage, IImageFailureTarget
{
    /// <summary>
    /// The picture of <see cref="Source"/> cannot be opened or decoded. Raised on the UI thread, at most once for every
    /// value of <see cref="Source"/>, and never during layout or drawing. A handler may set another source.
    /// </summary>
    public event EventHandler<ImageFailedEventArgs>? ImageFailed;

    bool IImageFailureTarget.ReportImageFailure(ImageSource source, Exception error)
    {
        if (ImageFailed is not { } failed) return false;
        failed(this, new ImageFailedEventArgs(source, error));
        return true;
    }

    /// <summary>要显示的图片。默认 <c>null</c>（不显示）。变更会触发重测与平台下发。</summary>
    public static readonly BindableProperty<Image, ImageSource?> SourceProperty =
        BindableProperty<Image, ImageSource?>.Create(
            nameof(Source),
            defaultValue: null,
            propertyChanged: (v, _, _) =>
            {
                // 清空来源或改为固定尺寸后不会再测量，旧图片不能由缓存键继续持有。
                v._lastSource = null;
                v.InvalidateMeasure();
            });

    /// <inheritdoc cref="SourceProperty" />
    public ImageSource? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>
    /// 图片在盒子里的缩放语义。默认 <see cref="ImageStretch.Uniform"/>（等比放得下）——
    /// 与 <see cref="ImageBrush"/> 的 <c>UniformToFill</c> 默认刻意不同，理由见
    /// <see cref="IImage.Stretch"/>。不影响布局尺寸，只有渲染语义。
    /// </summary>
    public static readonly BindableProperty<Image, ImageStretch> StretchProperty =
        BindableProperty<Image, ImageStretch>.Create(
            nameof(Stretch),
            defaultValue: ImageStretch.Uniform);

    /// <inheritdoc cref="StretchProperty" />
    public ImageStretch Stretch
    {
        get => GetValue(StretchProperty);
        set => SetValue(StretchProperty, value);
    }

    // —— 测量 ——

    /// <summary>上次测量的来源（缓存键 —— ImageSource 值相等，与各桥解码缓存同键）。</summary>
    ImageSource? _lastSource;

    /// <summary>上次测量的结果。仅当 <see cref="_lastSource"/> 匹配时有效。</summary>
    Size _lastMeasured;

    /// <summary>
    /// 内容固有尺寸：图片的原始尺寸（逻辑像素）。
    /// 显式尺寸优先；<see cref="Source"/> 为 null、测量服务没注册或解码失败时降级为 0
    ///（与 TextBlock/TextBox 的"缺省即 0"同一条）。
    /// </summary>
    protected override Size GetNaturalSize(Size constraint)
    {
        // 显式尺寸都在时不需要平台测量 —— 与叶子默认语义完全一致
        if (Width > 0 && Height > 0)
            return base.GetNaturalSize(constraint);

        var source = Source;
        if (source is null)
            return base.GetNaturalSize(constraint);

        // The handler has the picture: its size needs no second decoding, and is zero until the picture is loaded.
        if (Handler is INativeImageHandler native)
        {
            var natural = native.NaturalSize;
            return new Size(Width > 0 ? Math.Min(Width, constraint.Width) : natural.Width, Height > 0 ? Math.Min(Height, constraint.Height) : natural.Height);
        }

        var measurer = MxuiApplication.IsInitialized
            ? MxuiApplication.SharedApplication.Capabilities.Get<IMeasureCapability<ImageSource>>()
            : null;
        if (measurer is null || !measurer.IsSupported)
            return base.GetNaturalSize(constraint);

        // 单槽缓存：ImageSource 值相等即命中（各桥解码缓存是同一把键）。
        if (_lastSource is null || !_lastSource.Equals(source))
        {
            // 测量契约：同步、不抛（解码失败返回 Zero，见 IMeasureCapability<ImageSource>.Measure）。
            // 这里不 try —— 契约破了的实现应当响亮地暴露，而不是被吞掉。
            _lastMeasured = measurer.Measure(source);
            _lastSource = source;
        }

        double w = Width > 0 ? Math.Min(Width, constraint.Width) : _lastMeasured.Width;
        double h = Height > 0 ? Math.Min(Height, constraint.Height) : _lastMeasured.Height;
        return new Size(w, h);
    }
}
