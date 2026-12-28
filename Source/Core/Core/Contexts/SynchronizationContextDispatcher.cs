using MicroSugar.Mxui.Contexts;

namespace MicroSugar.Mxui;

/// <summary>
/// 基于 <see cref="SynchronizationContext"/> 的通用 UI 线程调度器。
/// 构造期捕获当前线程已经装好的平台上下文；只有在<b>首次访问</b> <see cref="Current"/> 时
/// 当前线程仍然没有上下文，才安装<b>本实例自带的兜底上下文</b>。
/// </summary>
/// <remarks>
/// <b>为什么"捕获"在构造期、"安装兜底"却推迟到首次访问</b>：本类可能在平台
/// <see cref="SynchronizationContext"/> 尚未建立时就被构造（见
/// <c>ApplicationBuilder.UseDispatcher</c> 的注释）。若构造期就把兜底装上，
/// 构造线程会被永久钉成"Mxui 兜底上下文" —— <c>_context</c> 只赋一次值，
/// 平台稍后装上的真上下文再也不会被认下。
///
/// <para>
/// <b>兜底来自构造参数，不是全局可变态</b>：默认走
/// <see cref="MxuiSynchronizationContext.Default"/>（进程内恒定单例），
/// 平台/宿主需要定制自己的兜底就从
/// <see cref="SynchronizationContextDispatcher(SynchronizationContext)"/> 注入 ——
/// 每个 dispatcher 自带一份。所以本类<b>不依赖 <c>MxuiApplication</c> 是否已构造</b>：
/// 默认兜底是类初始化器产物，进程启动即可用，不存在"必须先建应用"这种隐式前提。
/// </para>
///
/// <para>
/// 推迟安装的代价有两个，都记在这里以免被当成 bug 排查：
/// <list type="bullet">
/// <item>"首次询问 <see cref="IsInvokeRequired"/> 会顺带把兜底装上"这个副作用 ——
/// 所以该属性的求值顺序必须是<b>先装后比</b>，见它的 remarks。</item>
/// <item>懒装的含义是"<b>平台始终没提供上下文时，谁先来问，谁就被认成 UI 线程</b>"
/// —— 注意这条<b>只</b>在构造期也没捕获到平台上下文（<c>_context</c> 仍为 <c>null</c>）时成立；
/// 捕获到了就永远认构造线程。所以本类必须在真正的 UI 线程上构造
/// （见 <c>ApplicationBuilder.UseDispatcher</c>：工厂在 <c>Build</c> 内立即执行）。</item>
/// </list>
/// </para>
/// </remarks>
public sealed class SynchronizationContextDispatcher : MxuiDispatcherBase
{
    /// <summary>
    /// 用 <see cref="MxuiSynchronizationContext.Default"/> 作兜底 —— 绝大多数场合走这条路。
    /// </summary>
    public SynchronizationContextDispatcher() : this(MxuiSynchronizationContext.Default) { }

    /// <summary>
    /// 用调用方给的上下文作兜底。适用于"本平台有自己的兜底实现"的场合。
    /// </summary>
    /// <param name="fallback">
    /// 构造线程既没有平台上下文、调用方也不给兜底时，<see cref="Current"/> 将无落点可返回
    /// （<see cref="IsInvokeRequired"/> 的答案与 <c>Post</c> 的目标都指着它），
    /// 所以这里不接受 <c>null</c> —— 装配期的错误要响亮。
    /// </param>
    public SynchronizationContextDispatcher(SynchronizationContext fallback)
    {
        _fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
        // A startup-only continuation queue must never become the permanent application dispatcher.
        var current = SynchronizationContext.Current;
        _context = ApplicationInitializationExecution.IsPreparationContext(current) ? null : current;
    }

    /// <summary>本实例自带的兜底上下文。构造期注入 ⇒ 恒非 null。</summary>
    readonly SynchronizationContext _fallback;

    SynchronizationContext? _context;

    /// <summary>
    /// 捕获构造线程已经安装的平台上下文；仅当平台没有提供上下文时，才安装本实例的兜底实现。
    /// </summary>
    public SynchronizationContext Current
    {
        get
        {
            if (_context is null)
            {
                var context = SynchronizationContext.Current;
                if (ApplicationInitializationExecution.IsPreparationContext(context)) return context!;
                if (context is null)
                {
                    context = _fallback;
                    SynchronizationContext.SetSynchronizationContext(context);
                }

                _context = context;
            }

            return _context;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// <b>这里的求值顺序是有意的，别顺手换回一行写法。</b>
    /// <see cref="Current"/> 的 getter 在平台没提供上下文时会把兜底装上（见该类注释），
    /// 所以必须<b>先取它、再拿当前线程的上下文去比</b>。
    /// 写成 <c>!ReferenceEquals(SynchronizationContext.Current, Current)</c> 时，左边的
    /// <c>SynchronizationContext.Current</c> 会先被求值 —— 那一刻兜底还没装、读到 <c>null</c>，
    /// 于是<b>首次询问必然误报"要切线程"</b>（第二次起才正确）。
    /// 后果很安静：本线程的第一次 UI 工作被白白投进线程池，屏幕上没有任何异常可查。
    /// </remarks>
    public override bool IsInvokeRequired
    {
        get
        {
            var accepted = Current;
            return !ReferenceEquals(SynchronizationContext.Current, accepted);
        }
    }

    protected override void Post(Action action)
        => Current.Post(static state => ((Action)state!).Invoke(), action);
}
