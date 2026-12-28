namespace MicroSugar.Mxui.Media;

/// <summary>
/// 画笔：描述"用什么填充一块区域"，<b>不描述</b>"谁来填"。
///
/// <para>
/// 本框架是 <b>Native 映射 + 自绘的混合模型</b>，同一种 Brush 在两类宿主上有不同的落地方式：
/// <list type="bullet">
/// <item><b>原生映射的元素</b>（Button / 容器等）—— Brush 被翻译成该平台原生的填充属性
/// （WinForms 的 <c>BackColor</c>、iOS 的 <c>BackgroundColor</c>、
/// Wasm 与 GTK 的 CSS <c>background</c>、Android 的 <c>Drawable</c>）。</item>
/// <item><b>自绘的元素</b>—— Brush 被翻译成一串绘制指令，交给平台的绘图 API。</item>
/// </list>
/// 两种落地方式对上层是透明的：用户只写 <c>Background = Brushes.Red</c>
/// （等价于 <c>new SolidColorBrush(Colors.Red)</c>，见 <see cref="Brushes"/>），
/// 由各 Bridge 决定怎么实现。这正是 Brush 能同时服务于两条渲染路径的原因。
/// </para>
///
/// <para>
/// <b>已实现的形态</b>：<see cref="SolidColorBrush"/>（纯色）、
/// <see cref="LinearGradientBrush"/>（线性渐变）、
/// <see cref="RadialGradientBrush"/>（径向渐变）。Render 层另提供引用已解码图像的
/// <c>DrawingImageBrush</c>。抽象基类留在这里，是为了让
/// <see cref="IView.Background"/> 的类型从一开始就是 Brush 而不是 Color ——
/// 加新形态时不必改动任何已有的属性签名和平台映射入口，
/// 只需新增一个子类，并在各平台 handler 的类型分支里多加一条 <c>case</c>。
/// </para>
///
/// <para>
/// <b>不可变性</b>：Brush 是本框架里纯粹的"值对象"，构造后不可变。
/// 这样它天然可以跨线程共享、可以安全地用作缓存键，也避免了
/// "改了 Brush 实例但没人知道要重绘"这类难查的问题。
/// 需要换颜色请整体替换 <c>Background</c>，而不是修改 Brush 自身。
/// </para>
/// </summary>
public abstract class Brush : IEquatable<Brush>
{
    /// <summary>Convenience syntax for a solid brush; public foreground/background APIs remain brush-typed.</summary>
    public static implicit operator Brush(Color color) => new SolidColorBrush(color);

    /// <summary>
    /// 用于派生类构造，禁止外部直接继承以外的实例化。
    /// </summary>
    protected Brush()
    {
    }

    /// <summary>整体不透明度（标准 Brush.Opacity），0..1，默认 1。乘进画刷的每个颜色。</summary>
    public double Opacity
    {
        get => _opacity;
        init => _opacity = !double.IsNaN(value) && value >= 0 && value <= 1 ? value
            : throw new ArgumentOutOfRangeException(nameof(Opacity), value, "Brush opacity must be between 0 and 1.");
    }
    private readonly double _opacity = 1;

    /// <summary>画刷变换（标准 Brush.Transform），作用在画刷坐标上，默认单位矩阵。</summary>
    public MicroSugar.Mxui.Rendering.DrawingTransform Transform { get; init; } = MicroSugar.Mxui.Rendering.DrawingTransform.Identity;

    /// <summary>变换中心（标准 Brush.TransformOrigin），相对填充区域，默认左上角。</summary>
    public MicroSugar.Mxui.Rendering.RelativePoint TransformOrigin { get; init; } = MicroSugar.Mxui.Rendering.RelativePoint.TopLeft;

    /// <summary>Opacity、Transform 都是默认值：画刷按原样绘制，不需要换算。</summary>
    public bool HasComposition => _opacity != 1 || !Transform.IsIdentity;

    /// <summary>
    /// 判断两个 Brush 是否描述同一种填充。
    ///
    /// 平台映射普遍会拿"新值是否等于旧值"做短路
    /// （避免每趟布局都去写一次原生属性，那会触发无谓的重绘）。
    /// 基类统一比较 Opacity / Transform / TransformOrigin，再交给派生类的 <see cref="EqualsCore"/>，
    /// 派生类因此不可能漏掉这三项。
    /// </summary>
    public bool Equals(Brush? other)
        => other is not null && (ReferenceEquals(this, other) ||
            _opacity.Equals(other._opacity) && SameTransform(Transform, other.Transform) && SameOrigin(TransformOrigin, other.TransformOrigin) && EqualsCore(other));
    private static bool SameTransform(MicroSugar.Mxui.Rendering.DrawingTransform a, MicroSugar.Mxui.Rendering.DrawingTransform b)
        => a.M11.Equals(b.M11) && a.M12.Equals(b.M12) && a.M21.Equals(b.M21) && a.M22.Equals(b.M22) && a.OffsetX.Equals(b.OffsetX) && a.OffsetY.Equals(b.OffsetY);
    private static bool SameOrigin(MicroSugar.Mxui.Rendering.RelativePoint a, MicroSugar.Mxui.Rendering.RelativePoint b)
        => a.X.Equals(b.X) && a.Y.Equals(b.Y) && a.Unit == b.Unit;

    /// <summary>派生类自身内容的比较（类型、颜色、色标…），不含基类的三项。</summary>
    protected abstract bool EqualsCore(Brush other);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Brush brush && Equals(brush);

    /// <inheritdoc />
    public sealed override int GetHashCode()
    {
        var hash = GetHashCodeCore();
        if (!HasComposition) return hash; // unchanged hashes for plain brushes (origin only matters with a transform)
        var t = Transform;
        unchecked
        {
            hash = hash * 31 + _opacity.GetHashCode();
            hash = (((hash * 31 + t.M11.GetHashCode()) * 31 + t.M12.GetHashCode()) * 31 + t.M21.GetHashCode()) * 31 + t.M22.GetHashCode();
            hash = ((hash * 31 + t.OffsetX.GetHashCode()) * 31 + t.OffsetY.GetHashCode()) * 31 + TransformOrigin.X.GetHashCode();
            return hash * 31 + TransformOrigin.Y.GetHashCode();
        }
    }

    /// <summary>派生类自身内容的哈希，不含基类的三项。</summary>
    protected abstract int GetHashCodeCore();
}

/// <summary>
/// 纯色画笔：用单一颜色填充整块区域。
///
/// 这是覆盖平台最完整的一种 Brush —— 八个平台的实现全都落在"原生填充色属性"上
/// （WinForms <c>BackColor</c> / WinUI <c>Background</c> / Wasm 与 GTK 的 CSS /
/// Android <c>ColorDrawable</c> / iOS <c>BackgroundColor</c> / macOS <c>NSColor</c>），
/// 不需要任何绘制管线参与。所以它是第一种被实现的 Brush。
///
/// <para>
/// 常用颜色<b>不必自己 <c>new</c></b>：直接用 <see cref="Brushes"/> 里的预设
/// （<c>Brushes.Red</c>、<c>Brushes.White</c> …）即可。那些预设是不可变的共享实例，
/// 与你自己 new 出来的同色实例完全等价，只是少一次分配。见 <see cref="Brushes"/>。
/// </para>
/// </summary>
public sealed class SolidColorBrush : Brush
{
    /// <summary>填充色。</summary>
    public Color Color { get; }

    /// <summary>
    /// 用指定颜色构造。
    ///
    /// 注意 <see cref="Media.Color"/> 自带 alpha 通道：传
    /// <c>new Color(128, 255, 0, 0)</c> 就是半透明红。
    /// 各平台对透明的支持程度不同（见各 Bridge 的映射注释），
    /// 但"接受了 alpha 值"与"能正确表现 alpha"是两件事，后者由平台能力决定。
    /// </summary>
    public SolidColorBrush(Color color)
    {
        Color = color;
    }

    /// <summary>
    /// 便捷构造：直接给 RGB（不透明）。
    /// 写 <c>new SolidColorBrush(255, 0, 0)</c> 比先构造 <see cref="Media.Color"/> 少一层噪音。
    /// </summary>
    public SolidColorBrush(byte r, byte g, byte b)
        : this(new Color(255, r, g, b))
    {
    }

    /// <summary>便捷构造：给 ARGB。</summary>
    public SolidColorBrush(byte a, byte r, byte g, byte b)
        : this(new Color(a, r, g, b))
    {
    }

    /// <inheritdoc />
    protected override bool EqualsCore(Brush other)
        => other is SolidColorBrush solid && solid.Color == Color;

    /// <inheritdoc />
    protected override int GetHashCodeCore() => Color.GetHashCode();

    /// <inheritdoc />
    public override string ToString() => $"SolidColorBrush({Color})";
}

/// <summary>
/// <see cref="Brush"/> 的扩展方法集合。
/// </summary>
public static class BrushExtensions
{
    /// <summary>
    /// 尝试把 Brush 收敛成纯色。<see cref="SolidColorBrush"/> 返回 <c>true</c> 并给出颜色；
    /// <c>null</c>（不干预）与其它任何形态（渐变、贴图）都返回 <c>false</c>。
    ///
    /// <para>
    /// <b>给谁用</b>：只实现了纯色、暂时画不了渐变的平台 handler。
    /// 它们不能在"值是 null"（不干预）与"值是这个平台画不了的形态"（降级）之间
    /// 做出行为差异 —— 两者都收敛到"撤下框架设过的背景，交还给平台默认外观"，
    /// 所以这里用一个布尔返回值把两种情况并成一个判断，
    /// 而不是返回 <c>Color?</c> 逼调用方去区分一件没有区别的事。
    /// </para>
    ///
    /// <para>
    /// <b>这不是静默失败，是设计好的降级路径</b>：与
    /// <see cref="IWindow.IsBackdropSupported"/>、以及
    /// "未注册的 <see cref="LayoutCommands"/> 命令 <c>Invoke</c> 返回 false"是同一种态度 ——
    /// 平台画不了就说画不了，而不是硬画一个看起来像但其实不对的东西。
    /// 各平台 <c>IBackgroundSetter.SetBackground</c> 的注释里都写明了本平台支持哪些形态。
    /// </para>
    /// </summary>
    public static bool TryGetSolid(this Brush? brush, out Color color)
    {
        if (brush is SolidColorBrush solid)
        {
            color = solid.Color;
            return true;
        }

        color = default;
        return false;
    }
}
