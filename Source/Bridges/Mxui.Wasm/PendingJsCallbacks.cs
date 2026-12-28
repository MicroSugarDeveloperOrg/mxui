namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// 「把一个 C# 回调交给 JS、等它回来」这套装置 —— <b>只碰 BCL 的那一半</b>。
///
/// <para>
/// <b>为什么单独成一个类型</b>：用它的地方（<c>FileDialogHandler</c>）满是 JS / DOM 互操作类型，
/// 在开发机上根本跑不起来；而"并发两次会不会互相覆盖"恰恰是<b>错了不报错</b>的那一类
/// （症状是挂死，不是异常）。把它抽成只碰 <see cref="Action{T}"/> 与 <see cref="Task"/> 的形状，
/// 就能在没有浏览器的机器上用单元测试钉住 —— 与本仓库其余各桥"抽纯函数"的做法同源。
/// </para>
///
/// <para>
/// <b>为什么是集合而不是一个槽</b>：用单个字段的话，第二次调用会<b>覆盖</b>第一个的回调 ——
/// 那份回调随即失去唯一的 C# 强引用（保活的责任全在 C# 侧，见下一段），
/// 于是它对应的那条 await 永远等不到结果：调用方拿到的是一条<b>永不完成的 Task</b>，
/// 而屏幕上没有任何异常可查。
/// </para>
///
/// <para>
/// <b>为什么必须留强引用</b>：<b>JS 端不持有 C# 回调的引用</b> ——
/// 它只是把传进来的那个函数当普通函数值调用（<c>mxui.js</c> 的
/// <c>pickFile</c> / <c>readFileAsBase64</c> 都没有任何全局槽，
/// 但这<b>不代表</b>它替 C# 保住了那份委托）。
/// 于是保活的责任<b>全在 C# 侧</b>：委托一旦没人引用就会被 GC 回收，
/// 而 JS 那侧的函数会<b>静默变成空操作</b>（不报错、不抛异常、不留日志）——
/// 表现就是这条 await 永远等不到结果，也就是挂死。
/// 本类型的存在就是为了让<b>每一份</b>委托在整个等待期间都有主。
/// </para>
///
/// <para>
/// ⚠️ 上面这条不是推测，是本桥既有的实测结论，同款注记另见
/// <c>PanelHandler</c> / <c>PointerMonitorProvider</c> / <c>WindowHandler</c>
/// 三处（"传给 JS 的 Action 如果没有 C# 侧强引用，GC 回收后 JS callback() 变空操作"）。
/// </para>
/// </summary>
internal sealed class PendingJsCallbacks
{
    private readonly List<Action<string>> _pending = new();

    /// <summary>当前还在等回调的条数。给测试用 —— 正常路径上它回到 <c>0</c>。</summary>
    internal int Count => _pending.Count;

    /// <summary>
    /// 发起一次"交给 JS、等它回来"：登记回调 → 调 <paramref name="start"/> 把回调交出去 →
    /// 等 JS 调它，最后无论成败都摘掉。
    ///
    /// <para>
    /// <b>每次调用各生成一份委托，并且每一份都登记进来</b>：JS 侧把回调当普通函数参数用
    /// （没有任何全局槽），所以并发调用各自持有自己那一份、互不覆盖；
    /// 而<b>每一份都必须留在集合里</b> —— 只留最后一份的话，先前那些就失去了唯一的强引用，
    /// 随时可能被 GC 回收，JS 那边随即静默失效（见类型注释）。
    /// </para>
    ///
    /// <para>
    /// <b>摘除放在 <c>finally</c></b>：无论是正常回来、还是 <paramref name="start"/> 抛了
    /// （DOM / JS 互操作层的意外），都不能把回调留在集合里 —— 那是一条只增不减的泄漏。
    /// </para>
    ///
    /// <para>
    /// <b>刻意不指定 <c>RunContinuationsAsynchronously</c></b>：本平台单线程，
    /// 续体就地（在回调那一帧里）跑掉是最省事且无需任何线程池参与的形态。
    /// </para>
    /// </summary>
    /// <param name="start">
    /// 把回调交给 JS 的动作。它的参数就是<b>本次调用专属</b>的那份回调 ——
    /// 调用方必须把它原样传给 JS，不能另存到别处。
    /// </param>
    /// <returns>JS 交回的那段字符串。</returns>
    internal async Task<string?> Await(Action<Action<string>> start)
    {
        var completion = new TaskCompletionSource<string>();

        Action<string> callback = payload => completion.TrySetResult(payload);
        _pending.Add(callback);
        try
        {
            start(callback);
            return await completion.Task.ConfigureAwait(true);
        }
        finally
        {
            _pending.Remove(callback);
        }
    }
}
