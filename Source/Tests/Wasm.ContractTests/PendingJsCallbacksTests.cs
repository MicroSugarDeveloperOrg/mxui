using MicroSugar.Mxui.Wasm;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// Wasm 桥"把回调交给 JS、等它回来"这套装置的契约护栏（<see cref="PendingJsCallbacks"/>）。
///
/// <para>
/// <b>为什么这组测试值得存在</b>：它钉的是本桥一处<b>错了不报错</b>的逻辑。
/// 用单个字段存"待回调"的话，第二次调用会把字段<b>覆盖</b>掉 ——
/// 于是先前那份委托失去<b>唯一的 C# 强引用</b>，随时可能被 GC 回收；
/// 而 JS 那侧的函数会随之<b>静默变成空操作</b>（不报错、不抛异常、不留日志），
/// 那条 await 就永远等不到结果 —— 症状是<b>挂死</b>。
/// 触发它的写法完全正当：对多个 <c>PickedFile</c> 同时 <c>OpenReadAsync</c>
/// （<c>Task.WhenAll</c>），或对同一个连读两次。
/// </para>
///
/// <para>
/// ⚠️ <b>本组测试钉的是结构性质，不是那个挂死本身</b>：挂死要等 GC 真的回收掉那份委托，
/// 无法确定复现（而且测试自己一旦把回调存进局部变量，就替它保了活、把问题掩盖掉了）。
/// 所以这里钉的是它<b>成立的前提</b> —— "每一份并发回调都必须被登记"，
/// 而单槽实现下这一步只能容纳 1 条。这条前提破了，挂死才有条件发生。
/// </para>
///
/// <para>
/// <b>为什么这些测试跑得起来</b>：被测类型刻意只碰 <see cref="Action{T}"/> 与
/// <see cref="Task"/>，<b>不碰任何 JS / DOM</b>，所以不需要浏览器。
/// 它被本工程以<b>源码链接</b>的方式编译进来（见 csproj 的注释），
/// 于是"它只碰 BCL"这条性质本身变成了一个<b>可执行的事实</b>。
/// </para>
///
/// <para>
/// <b>怎么在不跑浏览器的情况下模拟并发</b>：<c>Await</c> 的 <c>start</c> 参数
/// 就是"把回调交给 JS"那一步，测试把它换成一个"只把回调记下来"的动作 ——
/// 于是回调何时触发完全由测试掌控。真实 JS 侧本来就只调"传进来的那个函数"
/// （<c>mxui.js</c> 的 <c>pickFile</c> / <c>readFileAsBase64</c> 都没有全局槽），
/// 所以这个替身与真实形状一致，不是把问题绕开。
/// </para>
/// </summary>
[TestClass]
public class PendingJsCallbacksTests
{
    /// <summary>把"交给 JS"那一步换成一个只记回调的动作 —— 回调何时触发由测试决定。</summary>
    private static Action<Action<string>> Capture(List<Action<string>> captured)
        => callback => captured.Add(callback);

    [TestMethod]
    public async Task 并发两次时每一份回调都必须被登记()
    {
        var gate = new PendingJsCallbacks();
        var captured = new List<Action<string>>();

        var first = gate.Await(Capture(captured));
        var second = gate.Await(Capture(captured));

        // ★ 本装置的钉子：两份回调必须**同时**留在登记表里。
        //   单槽实现下这里只会有 1 —— 先发起的那一份随即失去唯一的强引用，
        //   于是"JS 静默失效 → 那条 await 永远等不到结果"才有了发生的条件。
        Assert.AreEqual(2, gate.Count,
            "并发两次必须登记两条。只留最后一条的话，先前那份委托就没人保活了。");

        // 反序回调，确认两条各自独立地收得到结果（不是共用一份）。
        captured[1]("second");
        captured[0]("first");

        Assert.AreEqual("second", await second, "后发起的那次应当拿到它自己那份回调交回的值。");
        Assert.AreEqual("first", await first, "先发起的那次也必须拿到结果 —— 它不该被后来者顶掉。");
    }

    [TestMethod]
    public async Task 回调回来之后必须从登记表里摘掉()
    {
        var gate = new PendingJsCallbacks();
        var captured = new List<Action<string>>();

        var task = gate.Await(Capture(captured));
        Assert.AreEqual(1, gate.Count, "等回调期间应当登记着 1 条（那份委托必须有主，否则会被回收）。");

        captured[0]("payload");
        await task;

        Assert.AreEqual(0, gate.Count, "回来之后必须摘掉 —— 留在登记表里就是一条只增不减的泄漏。");
    }

    [TestMethod]
    public async Task start抛异常也必须把回调摘掉()
    {
        var gate = new PendingJsCallbacks();
        var threw = false;

        try
        {
            // 模拟 DOM / JS 互操作层在"交出去"这一步就炸了。
            await gate.Await(_ => throw new InvalidOperationException("boom"));
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }

        Assert.IsTrue(threw, "start 抛出的异常应当原样冒出来，不在这里被吞掉。");
        Assert.AreEqual(0, gate.Count, "异常路径也必须摘掉 —— 否则登记表只增不减。");
    }

    [TestMethod]
    public async Task 重复回调以第一次为准()
    {
        var gate = new PendingJsCallbacks();
        var captured = new List<Action<string>>();

        var task = gate.Await(Capture(captured));

        // JS 侧理论上只回调一次（pickFile 有 settled 闸门）。万一重复，也必须以第一次为准，
        // 不能因为第二次把结果改掉 —— TaskCompletionSource.TrySetResult 的幂等正是为此。
        captured[0]("first");
        captured[0]("second");

        Assert.AreEqual("first", await task);
        Assert.AreEqual(0, gate.Count);
    }

    [TestMethod]
    public async Task 十次并发必须全部登记且全部完成()
    {
        var gate = new PendingJsCallbacks();
        var captured = new List<Action<string>>();

        var tasks = new List<Task<string?>>();
        for (var i = 0; i < 10; i++) tasks.Add(gate.Await(Capture(captured)));

        Assert.AreEqual(10, gate.Count, "十条都应当在等 —— 本装置不该对并发条数有任何隐含上限。");

        for (var i = 0; i < captured.Count; i++) captured[i](i.ToString());

        var results = await Task.WhenAll(tasks);

        for (var i = 0; i < results.Length; i++)
            Assert.AreEqual(i.ToString(), results[i], $"第 {i} 条应当拿到它自己那份回调交回的值。");

        Assert.AreEqual(0, gate.Count, "全部回来之后应当一条不剩。");
    }
}
