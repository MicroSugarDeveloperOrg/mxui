using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui;

/// <summary>
/// 框架的<b>能力契约清单 + 兜底实例</b>。这一张表同时是三样东西：
///
/// <list type="number">
/// <item><description>
/// <b>契约清单的唯一真源</b> —— 能查出什么由它决定；不在表里的契约类型一律查不到（会抛）。
/// </description></item>
/// <item><description>
/// <b>兜底实例</b> —— 宿主没注册时返回什么。规则统一为"能力存在但报不支持、
/// 查询返回安全值"，于是"平台没接上"永远不会变成调用点的 <c>NullReferenceException</c>。
/// </description></item>
/// <item><description>
/// <b>新增契约时唯一需要评审的地方</b> —— 契约集是本框架的词汇表，
/// 保持封闭、必须过审是<b>有意</b>的摩擦：无限开放的是实现与绑定的视图类型，
/// 不是契约本身。
/// </description></item>
/// </list>
///
/// <para>
/// <b>为什么兜底是显式登记的，而不是让契约自己声明</b>：C# 里"让接口强制自报兜底"
/// 要写 <c>static abstract</c> 接口成员，而本工程是 <b>netstandard2.0</b> ——
/// 实测报 <c>CS8919: 目标运行时不支持接口中的静态抽象成员</c>。
/// 所以只能在这里逐条登记（成本是新增测量族时多一行，收益是零反射、零运行时魔法）。
/// </para>
///
/// <para>
/// <b>新增一个"可测量"的控件族要做两件事</b>：
/// ① 若形状与 <see cref="IMeasureCapability{TSource}"/> 同构，直接复用（<b>不新增接口</b>），
/// 否则在 <c>Capabilities/</c> 下加一个泛型契约；
/// ② 在本表加一行。兜底类不用再写 ——
/// <see cref="NullMeasureCapability{TSource}"/> 已经覆盖了所有测量契约。
/// </para>
/// </summary>
internal static class CapabilityDefaults
{
    /// <summary>
    /// 全部已声明的契约及其兜底实例。
    /// <b>注册的契约若不在本表里，装配期就会抛</b>（见 <c>CapabilityRegistry.Register</c>）。
    /// </summary>
    internal static readonly IReadOnlyList<(Type Type, ICapability Instance)> Entries =
        new (Type Type, ICapability Instance)[]
        {
            (typeof(IMeasureCapability<TextLayoutRequest>), new NullMeasureCapability<TextLayoutRequest>()),
            (typeof(IMeasureCapability<ImageSource>), new NullMeasureCapability<ImageSource>()),
            (typeof(PlatformImageCodec), new PlatformImageCodec.None()),
            (typeof(INativeThemeScopePlatform), new NoNativeThemeScope()),
        };
}

/// <summary>
/// 测量能力的<b>无状态</b>兜底：能力"存在"，但本平台没接上。
///
/// <para>
/// 与"可 <c>Attach</c> 的装饰器"相比，这里刻意不持有任何可变状态 ——
/// 注册就是<b>替换</b>表里的实例，而不是往一个壳里塞实现。
/// 少一层可变状态，就少一处"注册了但忘了挂载"的失败面。
/// </para>
/// </summary>
internal sealed class NullMeasureCapability<TSource> : IMeasureCapability<TSource>
{
    /// <inheritdoc />
    public bool IsSupported => false;

    /// <inheritdoc />
    public Size Measure(TSource source) => Size.Zero;
}
