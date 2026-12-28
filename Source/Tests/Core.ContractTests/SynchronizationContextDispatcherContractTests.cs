using System.Threading;

using MicroSugar.Mxui.Contexts;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="SynchronizationContextDispatcher"/> 认"UI 线程"的<b>时机</b>契约：
/// 必须在<b>构造期</b>就把当时线程的 <see cref="SynchronizationContext"/> 定下来，
/// 而不是留到第一次访问时惰性取。
///
/// <para>
/// <b>兜底的归属</b>：平台始终没提供上下文时用来兜底的那个实例由 dispatcher <b>自带</b>
/// （默认 <see cref="MxuiSynchronizationContext.Default"/>，也可经注入构造换成平台自己的实现），
/// 不来自任何全局可变态。因此本文件<b>不依赖 <c>MxuiApplication</c> 被构造过</b> ——
/// 干净进程里单跑也必须全绿；任何"必须先建应用才有兜底"的写法都会把这组测试变成顺序相关。
/// </para>
///
/// <para>
/// <b>为什么这件事值得单独钉住</b>：惰性取的失效方式非常安静。
/// 若第一次访问发生在<b>工作线程</b>上（那里 <c>Current</c> 通常为 <c>null</c>），
/// 实现就会把 <see cref="MxuiSynchronizationContext.Default"/> 缓存下来
/// （并且顺手把它装到那个工作线程上）。此后在真正的 UI 线程上
/// <see cref="MxuiDispatcherBase.IsInvokeRequired"/> <b>恒为 true</b> ——
/// 所有本该就地执行的 UI 工作都被投进线程池，<b>而屏幕上没有任何异常可查</b>。
/// </para>
///
/// <para>
/// <b>为什么用真线程而不是 <c>Task.Run</c></b>：任务可能被调度到已经有上下文的池线程上，
/// 那样"这个线程的上下文是什么"就不由本测试决定了；而本文件测的恰恰是
/// "实例是在哪个上下文下创建的"。专用线程 + 显式
/// <see cref="SynchronizationContext.SetSynchronizationContext"/> 才能把这件事钉死。
/// </para>
/// </summary>
[TestClass]
public class SynchronizationContextDispatcherContractTests
{
    /// <summary>
    /// 一个只用来"把某个线程标记成 UI 线程"的上下文：<c>Post</c> 就地执行，
    /// 顺便记下被投递了几次 —— 于是"投到了哪个上下文"变成可观察的事实。
    /// </summary>
    sealed class MarkerContext : SynchronizationContext
    {
        public int PostCount { get; private set; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            PostCount++;
            d(state);
        }
    }

    /// <summary>
    /// 在一个"上下文已知"的专用线程上跑一段代码并把结果带回来。
    /// <paramref name="context"/> 传 <c>null</c> 表示显式清空 —— 用于复现"UI 线程还没有上下文"。
    /// </summary>
    static T RunOnThreadWithContext<T>(SynchronizationContext? context, Func<T> body)
    {
        T result = default!;
        Exception? failure = null;
        using var done = new ManualResetEventSlim(false);

        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(context);
                result = body();
            }
            catch (Exception exception) { failure = exception; }
            finally { done.Set(); }
        })
        { IsBackground = true };

        thread.Start();
        if (!done.Wait(TimeSpan.FromSeconds(10)))
            throw new AssertFailedException("专用线程没有在 10 秒内结束（可能死锁）");
        if (failure is not null)
            throw new AssertFailedException($"专用线程上抛了异常：{failure}");
        return result;
    }

    [TestMethod]
    public void 构造期就认下UI线程的上下文_先被别的线程访问也不改认()
    {
        var uiContext = new MarkerContext();

        // ① 在"UI 线程"上构造 —— 构造期必须已经把 uiContext 认下来。
        var dispatcher = RunOnThreadWithContext(uiContext, () => new SynchronizationContextDispatcher());

        // ② 让**本测试线程**先访问一次。这是本回归的关键一步：
        //    惰性实现会在这里把"本测试线程的上下文"缓存下来（本线程没有上下文时就是 Default），
        //    从此再也认不回 uiContext。
        _ = dispatcher.IsInvokeRequired;

        // ③ 回到 UI 线程上问 —— 必须仍然是"不需要切线程"。
        var invokeRequiredOnUiThread =
            RunOnThreadWithContext(uiContext, () => dispatcher.IsInvokeRequired);

        Assert.IsFalse(invokeRequiredOnUiThread,
            "★ 构造期已认下 UI 线程的上下文，别的线程先访问一次不得把它改掉 —— " +
            "否则真正的 UI 线程上 IsInvokeRequired 恒为 true，所有 UI 工作被投到线程池，且没有任何异常可查。");
    }

    [TestMethod]
    public void 从别的线程Invoke必须投到构造时认下的上下文()
    {
        var uiContext = new MarkerContext();
        var dispatcher = RunOnThreadWithContext(uiContext, () => new SynchronizationContextDispatcher());

        // 本测试线程不是 UI 线程 ⇒ 必须走 Post，且落到 uiContext 上（而不是"当前线程的上下文"）。
        var executed = 0;
        dispatcher.Invoke(() => executed++);

        Assert.AreEqual(1, uiContext.PostCount,
            "必须投到构造期认下的那个上下文 —— 投到别处等于 UI 工作跑错线程");
        Assert.AreEqual(1, executed, "MarkerContext 就地执行，回调应当已经跑过");
    }

    [TestMethod]
    public void 构造时线程没有上下文_装上默认上下文并认它()
    {
        // 两条命题，一条是护栏、一条是钉子：
        //  · 护栏：没有上下文时必须把 MxuiSynchronizationContext.Default 装上去 ——
        //    本类正是为"UI 线程还没建立 SynchronizationContext"的平台准备的，Post 靠它才有落点。
        //  · 钉子：**第一次**问 IsInvokeRequired 就必须是 false。
        //    写错求值顺序的版本是 `!ReferenceEquals(SynchronizationContext.Current, Current)`：
        //    左边的 SynchronizationContext.Current 会先被求值 ⇒ 那一刻兜底还没装、读到 null，
        //    首次调用拿到的是"当前线程的上下文(null) vs 认下的上下文(Default)" ⇒ 误报"要切线程"，
        //    白白把第一次调用投进线程池（第二次起才正确）。
        //    注意这个窗口**不是**靠"构造期安装"关掉的（兜底仍是惰性的）：Current 的 getter 有
        //    "没有就装"的副作用，所以关掉它的办法是求值顺序 —— **先取 Current，再比对**。
        //
        // 求值顺序：先问 IsInvokeRequired，再读 SynchronizationContext.Current —— "问"的那一步会补装默认上下文，
        // 所以"装没装"必须在"问"之后读，否则测到的是"还没被访问过"，而不是"装上且被认下"。
        var probe = RunOnThreadWithContext<(bool Installed, bool InvokeRequired)>(null, () =>
        {
            var created = new SynchronizationContextDispatcher();
            var invokeRequired = created.IsInvokeRequired;
            return (
                Installed: ReferenceEquals(SynchronizationContext.Current, MxuiSynchronizationContext.Default),
                InvokeRequired: invokeRequired);
        });

        Assert.IsTrue(probe.Installed,
            "当前线程没有上下文时必须把 MxuiSynchronizationContext.Default 装上去 —— Post 靠它才有落点");
        Assert.IsFalse(probe.InvokeRequired,
            "装上去之后本线程就是被认下的 UI 线程");
    }

    [TestMethod]
    public void 没有平台上下文时必须装上注入的兜底上下文()
    {
        // 兜底的归属是"每个 dispatcher 自带一份"：默认那份是 MxuiSynchronizationContext.Default，
        // 平台/宿主给了自己的实现就必须用它的 —— 否则"可注入"形同虚设。
        var injected = new MarkerContext();

        var probe = RunOnThreadWithContext<(bool Installed, bool InvokeRequired)>(null, () =>
        {
            var created = new SynchronizationContextDispatcher(injected);
            var invokeRequired = created.IsInvokeRequired;
            return (
                Installed: ReferenceEquals(SynchronizationContext.Current, injected),
                InvokeRequired: invokeRequired);
        });

        Assert.IsTrue(probe.Installed,
            "构造参数给的兜底就是本实例的兜底 —— 装到线程上的必须是它，而不是全局 Default");
        Assert.IsFalse(probe.InvokeRequired,
            "兜底装上之后本线程就是被认下的 UI 线程");
    }

    [TestMethod]
    public void 全局兜底上下文必须是不可替换的单例()
    {
        // 为什么值得用反射钉住"没有 setter"：IsInvokeRequired 靠 ReferenceEquals 比对身份，
        // 前提是"被认下的那个实例恒定"。一旦 Default 变成可写（或再长出一个
        // SetMxuiSynchronizationContext 之类的下放入口），"线程上装着的实例"与"当时的 Default"
        // 就会分家 —— 于是"拿 SynchronizationContext.Current 与 Default 比身份"这类断言
        // 开始随执行顺序闪断（实测见工作区探针 Q13）。
        // 要换兜底请走注入构造：那条路不碰全局状态，也不给 dispatcher 强加
        // "必须先构造 MxuiApplication"这种隐式前提。
        var property = typeof(MxuiSynchronizationContext).GetProperty(nameof(MxuiSynchronizationContext.Default));

        Assert.IsNotNull(property, "Default 必须存在");
        Assert.IsTrue(property!.GetMethod!.IsStatic, "Default 是进程级单例");
        Assert.IsNull(property.SetMethod, "Default 必须只读 —— 可替换会打破\"被认下的实例恒定\"这条前提");
        Assert.IsNull(
            typeof(MxuiSynchronizationContext).GetMethod("SetMxuiSynchronizationContext"),
            "不提供全局替换入口 —— 要换兜底请走 SynchronizationContextDispatcher 的注入构造");
    }
}
