namespace MicroSugar.Mxui;

/// <summary>
/// <b>控件族能力</b>的查表口：按契约类型取出本平台接上的那个实现。
///
/// <para>
/// <b>为什么按契约类型查、而不是在 <see cref="IMxuiApplication"/> 上加命名属性</b>：
/// 控件族能力随控件族增长而增长。每个能力都在应用接口上占一个属性 + 在装配层占两个
/// <c>UseXxx</c> 重载，等于让框架的接口面积随"有多少种可测量的内容"线性膨胀，
/// 而这类接口恰恰是<b>无法提前穷举</b>的。改成"契约类型即键"之后，
/// 新增一个能力不再触碰 <see cref="IMxuiApplication"/>、<c>MxuiApplication</c>
/// 与 <c>ApplicationBuilder</c>。
/// </para>
///
/// <para>
/// <b>契约集是封闭的</b>：能查到什么由框架内的契约清单（<c>CapabilityDefaults</c>）决定，
/// 不是"谁注册了算什么"。新增契约要落到 Core 并经过评审 —— 这是有意的摩擦：
/// 契约集是框架的词汇表，保持封闭才有"约束能力"可言；
/// 无限开放的是<b>实现</b>（任意程序集、任意平台）与<b>绑定的视图类型</b>。
/// </para>
///
/// <para>
/// <b>三种情况，语义不同（这是本契约最要紧的一条）</b>：
/// </para>
/// <list type="table">
/// <item>
///   <term>宿主注册过该实现</term>
///   <description>返回宿主那一个实例（同一引用）。</description>
/// </item>
/// <item>
///   <term>未注册，但契约在清单里</term>
///   <description>
///   返回框架的兜底实例：<see cref="ICapability.IsSupported"/> 为 <c>false</c>、
///   查询方法返回安全值（不抛）。<b>"本平台没有这个能力"是正常状态</b>，
///   调用方据此退回"显式尺寸"等旧行为即可。
///   </description>
/// </item>
/// <item>
///   <term>契约不在清单里</term>
///   <description>
///   <b>抛 <see cref="System.InvalidOperationException"/></b>，消息里列出已知契约。
///   "问了一个框架不认识的契约"是<b>编程错误</b>，不是平台限制，必须响亮地暴露 ——
///   把它降级成一个 <c>null</c> 返回值只会把错误推迟到下一次 <c>NullReferenceException</c>。
///   </description>
/// </item>
/// </list>
///
/// <para>
/// <b>「不知道这个契约」≠「本平台没有这个能力」</b>。前者抛、后者兜底，
/// 两者绝不可混为一谈。
/// </para>
///
/// <para>
/// <b>时序</b>：注册只允许发生在装配期（<c>ApplicationBuilder.Build()</c> 内，
/// 此时 <c>SharedApplication</c> 尚未发布）。<c>Build()</c> 之后本表视作只读 ——
/// 读侧不加锁，因为 <see cref="IMeasureCapability{TSource}.Measure"/> 在布局热路径上。
/// </para>
/// </summary>
public interface ICapabilityRegistry
{
    /// <summary>
    /// 取出本平台接上的能力实现；未注册时返回框架兜底实例（<c>IsSupported</c> 为 <c>false</c>）。
    ///
    /// <para>
    /// <b>永不返回 <c>null</c>、永不因"平台没接"而抛</b>；只在
    /// <typeparamref name="TCapability"/> 不属于框架声明的契约集时抛
    /// <see cref="System.InvalidOperationException"/>。所以调用点不需要判空，
    /// 只需要判 <see cref="ICapability.IsSupported"/>。
    /// </para>
    /// </summary>
    /// <exception cref="System.InvalidOperationException">
    /// <typeparamref name="TCapability"/> 不在契约清单里。
    /// </exception>
    TCapability Get<TCapability>() where TCapability : class;

    /// <summary>
    /// 与 <see cref="Get{TCapability}"/> 同义，但不抛：只报"这个契约在不在清单里"。
    /// 供需要探测契约集本身的场合（测试、诊断）使用；调用方要取能力值用
    /// <see cref="Get{TCapability}"/> 更直接。
    /// </summary>
    bool TryGet<TCapability>(out TCapability? capability) where TCapability : class;
}
