namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 容器子视图<b>顺序语义</b>的回归护栏。
///
/// <para>
/// 锁的核心命题：<b>Core 的 Children 顺序同时就是绘制层次，平台侧必须收到并使用同一个索引</b>。
/// 这条契约此前在 10 个平台里有 9 个被破坏（<c>LayoutCommands.Insert</c> 一律当 Add 用，
/// <c>LayoutChildChange.Index</c> 被丢弃），表现为 "Core 里排第一、屏幕上却画在最上面"
/// 且不抛任何异常。
/// </para>
///
/// <para>
/// <b>为什么测到 <see cref="ViewChildrenCollection"/> 为止</b>：真正的平台实现需要加载
/// WinForms / Android 等程序集，那是另一层的事。这里能守住的是"Core 发出去的索引是对的、
/// 顺序是对的"—— 平台实现只要照契约消费就不会错。平台侧是否消费，靠各桥接的代码评审
/// 与 <see cref="LayoutCommands.Insert"/> 上的契约注释保证（GTK 的 Canvas 是唯一显式降级点）。
/// </para>
/// </summary>
[TestClass]
public class ChildOrderContractTests
{
    /// <summary>最小可用的虚拟视图：只满足 <see cref="IVirtualView"/> 的两个属性。</summary>
    sealed class StubView : IVirtualView
    {
        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }
    }

    /// <summary>
    /// 记录"容器发给平台的命令"的假 Handler。
    ///
    /// <para>
    /// <see cref="ViewChildrenCollection"/> 通过 <c>owner.Handler?.Invoke</c> 通知平台，
    /// 所以把 handler 挂上再操作集合，就能观察到 Core 到底发了什么 ——
    /// 这正是"平台侧会收到什么"的完整答案。
    /// </para>
    /// </summary>
    sealed class RecordingHandler : IViewHandler
    {
        public List<(string Command, object? Args)> Calls { get; } = new();

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }

        public bool Invoke(string command, object? args = null)
        {
            Calls.Add((command, args));
            return true;
        }

        /// <summary>取最后一次指定命令对应的 <see cref="LayoutChildChange"/>。</summary>
        public LayoutChildChange? Last(string command)
            => Calls.LastOrDefault(c => c.Command == command).Args as LayoutChildChange;
    }

    /// <summary>
    /// 容器的替身：承载一个 <see cref="ViewChildrenCollection"/> 与一个记录型 Handler。
    /// 它也实现 <see cref="IView"/> 之外的最小面（集合自身的失效逻辑只用到 Handler）。
    /// </summary>
    sealed class StubOwner : IVirtualView
    {
        public StubOwner()
        {
            Children = new ViewChildrenCollection(this);
            Handler = new RecordingHandler();
        }

        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }
        public ViewChildrenCollection Children { get; }
        public RecordingHandler Recorder => (RecordingHandler)Handler!;
    }

    // —— 1. Insert 的索引必须原样传给平台 ——

    [TestMethod]
    public void 插入_必须把目标位置原样传给平台()
    {
        // 这条是整件事的核心：平台侧拿到的 Index 就是它要插的位置。
        // 若这里传 -1 或 0，平台即使"消费了 index"也摆不对。
        var owner = new StubOwner();
        owner.Children.Add(new StubView());
        owner.Children.Add(new StubView());

        var inserted = new StubView();
        owner.Children.Insert(1, inserted);

        var change = owner.Recorder.Last(LayoutCommands.Insert);
        Assert.IsNotNull(change, "Insert 必须发出 LayoutCommands.Insert 命令。");
        Assert.AreSame(inserted, change!.Child);
        Assert.AreEqual(1, change.Index, "Index 必须是调用方指定的目标位置。");
    }

    [TestMethod]
    public void 插入_集合顺序必须与索引一致()
    {
        // Core 的列表顺序 = 绘制层次。插到 1 位就必须真的在 1 位。
        var owner = new StubOwner();
        var a = new StubView();
        var b = new StubView();
        var c = new StubView();
        owner.Children.Add(a);
        owner.Children.Add(b);

        owner.Children.Insert(1, c);

        Assert.AreEqual(3, owner.Children.Count);
        Assert.AreSame(a, owner.Children[0]);
        Assert.AreSame(c, owner.Children[1], "c 应插在 a 与 b 之间。");
        Assert.AreSame(b, owner.Children[2]);
    }

    [TestMethod]
    public void 插入到末尾_索引等于原数量()
    {
        // Insert(Count, x) 是合法的（等价于 Add），不能因为"等于边界"就被拒。
        var owner = new StubOwner();
        owner.Children.Add(new StubView());
        owner.Children.Add(new StubView());

        var last = new StubView();
        owner.Children.Insert(2, last);

        Assert.AreSame(last, owner.Children[2]);
        Assert.AreEqual(2, owner.Recorder.Last(LayoutCommands.Insert)!.Index);
    }

    [TestMethod]
    public void 插入到最前_索引为零()
    {
        var owner = new StubOwner();
        var original = new StubView();
        owner.Children.Add(original);

        var first = new StubView();
        owner.Children.Insert(0, first);

        Assert.AreSame(first, owner.Children[0]);
        Assert.AreEqual(0, owner.Recorder.Last(LayoutCommands.Insert)!.Index);
    }

    [TestMethod]
    public void 插入越界_必须抛异常而不是静默丢进末尾()
    {
        // 静默钳位会让"顺序不对"变成看不出原因的现象；
        // 越界一定是调用方的 bug（比如把索引算成了别的容器的）。
        var owner = new StubOwner();
        owner.Children.Add(new StubView());

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => owner.Children.Insert(2, new StubView()));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => owner.Children.Insert(-1, new StubView()));
    }

    // —— 2. Add 用 -1 表示"追加到末尾" ——

    [TestMethod]
    public void 追加_必须用减一表示末尾()
    {
        // -1 是"不用算位置，直接放最后"的约定（见 LayoutChildChange.Index 的注释）。
        // 平台侧据此可以省掉一次查询。若改成传真实索引，平台仍需正确工作 ——
        // 但这条约定本身要被锁住，否则两边的理解会漂移。
        var owner = new StubOwner();
        owner.Children.Add(new StubView());

        var change = owner.Recorder.Last(LayoutCommands.Add);
        Assert.IsNotNull(change);
        Assert.AreEqual(-1, change!.Index, "Add 必须传 -1（追加到末尾）而不是具体索引。");
    }

    // —— 3. Remove 必须报出被移除者的原始位置 ——

    [TestMethod]
    public void 移除_必须报出原始位置()
    {
        // 移除后 Core 的索引会重排。平台侧若不同步，后续 Insert 的 index 就会错位 ——
        // 所以移除时也必须让平台知道"少的是哪一位"，两边才能保持对齐。
        var owner = new StubOwner();
        var a = new StubView();
        var b = new StubView();
        var c = new StubView();
        owner.Children.Add(a);
        owner.Children.Add(b);
        owner.Children.Add(c);

        owner.Children.Remove(b);

        var change = owner.Recorder.Last(LayoutCommands.Remove);
        Assert.IsNotNull(change);
        Assert.AreSame(b, change!.Child);
        Assert.AreEqual(1, change.Index, "b 原来在 1 位，必须以 1 报出。");

        // 移除后剩下的顺序必须收紧，不能留空洞。
        Assert.AreEqual(2, owner.Children.Count);
        Assert.AreSame(a, owner.Children[0]);
        Assert.AreSame(c, owner.Children[1]);
    }

    [TestMethod]
    public void 按位置移除_同样报出该位置()
    {
        var owner = new StubOwner();
        owner.Children.Add(new StubView());
        var target = new StubView();
        owner.Children.Add(target);

        owner.Children.RemoveAt(1);

        Assert.AreEqual(1, owner.Recorder.Last(LayoutCommands.Remove)!.Index);
    }

    // —— 4. 顺序与索引在多次增删后仍必须自洽 ——

    [TestMethod]
    public void 多次增删后_集合顺序仍是唯一真相()
    {
        // 真实使用里增删是交错的。这条用一个序列走一遍，确认
        // "集合最终顺序" 与 "按索引逐个推导出来的顺序" 始终一致。
        var owner = new StubOwner();
        var views = new[] { new StubView(), new StubView(), new StubView(), new StubView() };

        owner.Children.Add(views[0]);          // [0]
        owner.Children.Add(views[1]);          // [0,1]
        owner.Children.Insert(0, views[2]);    // [2,0,1]
        owner.Children.Insert(2, views[3]);    // [2,0,3,1]
        owner.Children.Remove(views[0]);       // [2,3,1]

        Assert.AreEqual(3, owner.Children.Count);
        Assert.AreSame(views[2], owner.Children[0]);
        Assert.AreSame(views[3], owner.Children[1]);
        Assert.AreSame(views[1], owner.Children[2]);
    }

    [TestMethod]
    public void 清空_必须发清空命令且不留子视图()
    {
        var owner = new StubOwner();
        owner.Children.Add(new StubView());
        owner.Children.Add(new StubView());

        owner.Children.Clear();

        Assert.AreEqual(0, owner.Children.Count);
        Assert.IsTrue(owner.Recorder.Calls.Any(c => c.Command == LayoutCommands.Clear));
    }

    // —— 5. 顺序命令本身就是绘制层次 ——

    [TestMethod]
    public void 顺序命令必须走命令通道而不是属性通道()
    {
        // 顺序/层次变化是"动作"而非"值"，走 Command 才能被平台按动作实现
        //（重排原生子视图），走 Property 则只能表达"某个键变了"。
        // 这条防止将来有人把 Insert 改成属性映射 —— 那会让平台侧拿不到 Child。
        var owner = new StubOwner();
        var view = new StubView();
        owner.Children.Add(view);

        var change = owner.Recorder.Last(LayoutCommands.Add);
        Assert.IsNotNull(change, "顺序变更必须通过 Handler.Invoke 发出。");
        Assert.AreSame(view, change!.Child, "命令必须携带具体是哪个子视图。");
    }
}
