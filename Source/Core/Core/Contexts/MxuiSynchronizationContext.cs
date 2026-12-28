namespace MicroSugar.Mxui.Contexts;

/// <summary>
/// 平台没有提供 <see cref="SynchronizationContext"/> 时的兜底上下文。
/// </summary>
/// <remarks>
/// <b>为什么是 <c>static readonly</c> 单例，而不是"可替换的静态属性 + 下发入口"</b>：
/// <see cref="SynchronizationContextDispatcher.IsInvokeRequired"/> 用 <c>ReferenceEquals</c>
/// 比对"当前线程的上下文"与"本实例认下的上下文"，这要求被认下的实例<b>恒定</b>。
/// 一旦 <c>Default</c> 可被替换，"已经装到线程上的那个"与"当前的 Default"就会分家
/// —— 实测：线程上装的是 ctx1，此后任何一个应用被构造就换成 ctx2，判等立刻为 False。
/// 于是"拿 <c>SynchronizationContext.Current</c> 与 <c>Default</c> 比身份"这类断言，
/// 只在"装与读之间没有新应用构造"时成立，并发或顺序一变就闪断。
///
/// <para>
/// 要换兜底请走 <see cref="SynchronizationContextDispatcher"/> 的<b>注入构造</b>：
/// 那是"每个 dispatcher 自带一份"，归属明确，且不碰任何全局状态。
/// </para>
/// </remarks>
public class MxuiSynchronizationContext : SynchronizationContext
{
    /// <summary>
    /// 进程内唯一的兜底实例。由类初始化器产出 ⇒ <b>恒非 null</b>，不存在"还没初始化"的窗口，
    /// 因此 <see cref="SynchronizationContextDispatcher"/> 不依赖 <c>MxuiApplication</c> 是否已构造。
    /// </summary>
    public static MxuiSynchronizationContext Default { get; } = new MxuiSynchronizationContext();
}
