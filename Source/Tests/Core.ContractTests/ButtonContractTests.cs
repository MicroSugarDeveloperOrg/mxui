using System.Windows.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="Button"/> 第 1 层能力（Content / IsEnabled / Click / Command）的
/// <b>框架侧契约</b>回归护栏。
///
/// <para>
/// 锁的命题有五条：
/// <list type="bullet">
/// <item><b>点击链路</b>：平台桥调 <see cref="IButton.OnClick"/> →
/// <see cref="IButton.Click"/> 事件先触发、命令后执行（顺序有意锁定：
/// 用户在 Click 订阅里改 <see cref="Button.CommandParameter"/> 后，
/// 命令拿到的是改过的值 —— 这是"事件在前"的直接收益）。</item>
/// <item><b>点击参数的原样转述</b>：<see cref="ClickEventArgs"/> 从
/// <see cref="IButton.OnClick"/> 一路透传到 <see cref="IButton.Click"/> 订阅方，
/// 不得被替换成空对象；<c>null</c> 入参必须被补成非 <c>null</c> 的空参数
/// （订阅方不必各自判空）。</item>
/// <item><b>命令参与启用态合成</b>：设了 <see cref="ICommand"/> 时
/// <see cref="IButton.IsEnabledEffective"/> 由 <c>CanExecute</c> 决定，
/// <c>CanExecuteChanged</c> 自动刷新。</item>
/// <item><b>意图与合成分离</b>：<see cref="IButton.IsEnabled"/> 是<b>用户意图</b>，
/// 命令<b>不得覆写</b>它；合成规则是"任一为假则为假"，且不得把用户意图翻回可用。</item>
/// <item><b>属性通知</b>：合成启用态变更必须走到 <c>UpdateValue</c>（平台桥靠它拿新值），
/// 且同值不重复下发。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>为什么不需要加载平台程序集</b>：八桥的 IsEnabled 映射与原生事件订阅
/// 是平台侧的事（与 <c>BorderContractTests</c> 同一分工），这里只锁 Core/Controls
/// 的语义 —— 桥不管怎么写，调的都是同一个 <c>OnClick</c>、读的都是同一个键。
/// </para>
///
/// <para>
/// <b>合成值为什么断言在 <c>IsEnabledEffective</c> 上</b>：那个属性是
/// <see cref="IButton"/> 的<b>公开接口成员</b>，八个桥就是读它落原生启用态的。
/// 只断言 <c>IsEnabled</c> 会漏掉"平台到底拿到了什么"这一层 ——
/// 那恰好是本次修复的核心。
/// </para>
/// </summary>
[TestClass]
public class ButtonContractTests
{
    /// <summary>记录属性通知的假 Handler（与 BorderContractTests 的同名类同职责的精简版）。</summary>
    sealed class RecordingHandler : IViewHandler
    {
        public List<string> PropertyUpdates { get; } = new();
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) => PropertyUpdates.Add(property);
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;
    }

    /// <summary>
    /// 可变 CanExecute 的测试命令。Core 自带的 <c>Command&lt;T&gt;</c> 把 canExecute
    /// 固定在构造时 —— 测"CanExecuteChanged 自动刷新"必须能翻这个开关。
    /// </summary>
    sealed class MutableCommand : ICommand
    {
        int _executed;
        public bool CanExecuteValue = true;
        public object? LastParameter { get; private set; }
        public int ExecutedCount => _executed;

        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => CanExecuteValue;
        public void Execute(object? parameter)
        {
            System.Threading.Interlocked.Increment(ref _executed);
            LastParameter = parameter;
        }

        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 记录"当前挂着几个订阅者"的命令 —— 用来观察按钮有没有把 <c>CanExecuteChanged</c> 订阅退干净。
    ///
    /// <para>
    /// 为什么要自定义实现而不是用 Core 自带的 <c>Command</c>：后者的 <c>CanExecuteChanged</c>
    /// 是普通字段式事件，<b>外部读不出订阅者数量</b>，也就无从断言"退订真的发生了"。
    /// 这里把 <c>add</c> / <c>remove</c> 显式实现成计数，订阅关系于是变成可观察的状态。
    /// </para>
    /// </summary>
    sealed class SubscriptionCountingCommand : ICommand
    {
        public int Subscribers { get; private set; }

        public event EventHandler? CanExecuteChanged
        {
            add => Subscribers++;
            remove => Subscribers--;
        }

        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) { }
    }

    /// <summary>
    /// 探针：把 <c>protected</c> 的 <c>Dispose(bool)</c> 露出来，好精确复现终结器所走的那条路径。
    /// 与 <c>MxObjectDisposeContractTests.DisposeProbe</c> 同一手法 ——
    /// 不真去等 GC（时机不可控、也不可重复），而是直接调 <c>Dispose(disposing: false)</c>。
    /// </summary>
    sealed class ButtonDisposeProbe : Button
    {
        public void SimulateFinalizer() => Dispose(disposing: false);
    }

    sealed class ButtonFixture
    {
        public Button Button { get; }
        public RecordingHandler Handler { get; }
        public MutableCommand Command { get; } = new();

        public ButtonFixture()
        {
            TestAppContext.EnsureInitialized();

            Button = new Button();
            Handler = new RecordingHandler();
            Handler.SetVirtualView(Button);
            Button.Handler = Handler;
        }
    }

    // —— 1. 点击链路 ——

    [TestMethod]
    public void OnClick必须先触发事件后执行命令()
    {
        var f = new ButtonFixture();
        f.Button.CommandParameter = "p1";
        f.Button.Command = f.Command;

        var order = new List<string>();
        f.Button.Click += (_, _) =>
        {
            order.Add("click");
            // 订阅方改参数：命令必须拿到改过的值（事件在前的原因，见类注释）。
            f.Button.CommandParameter = "p2";
        };

        f.Button.OnClick();

        CollectionAssert.AreEqual(new[] { "click" }, order);
        Assert.AreEqual(1, f.Command.ExecutedCount, "OnClick 必须执行命令");
        Assert.AreEqual("p2", f.Command.LastParameter, "命令必须拿到 Click 订阅方更新后的参数");
    }

    [TestMethod]
    public void 命令不可执行时OnClick只触发事件不执行命令()
    {
        var f = new ButtonFixture();
        f.Command.CanExecuteValue = false;
        f.Button.Command = f.Command;   // 合成后 IsEnabledEffective = CanExecute = false
        Assert.IsFalse(f.Button.IsEnabledEffective);

        var clicked = false;
        f.Button.Click += (_, _) => clicked = true;

        f.Button.OnClick();

        Assert.IsTrue(clicked, "事件是上报的如实转述，不应被启用态过滤");
        Assert.AreEqual(0, f.Command.ExecutedCount, "不可执行 / 禁用状态下不得执行命令");
    }

    // —— 1b. 点击参数的原样转述 ——

    [TestMethod]
    public void OnClick必须把参数原样转述给订阅方()
    {
        // 平台的原始数据（比如 NativeEvent 里的原生事件对象）必须一路透传，
        // 不能被替换成新对象 —— 否则订阅方拿到的就不是平台那一份了。
        var f = new ButtonFixture();
        var native = new object();
        var args = new ClickEventArgs(nativeEvent: native, timestamp: 1234.5d, isKeyboardOriginated: true);

        ClickEventArgs? received = null;
        f.Button.Click += (_, e) => received = e;

        f.Button.OnClick(args);

        Assert.AreSame(args, received, "必须转述同一个参数对象，不能另造一个");
        Assert.AreSame(native, received!.NativeEvent, "NativeEvent 必须原样保留");
        Assert.AreEqual(1234.5d, received.Timestamp, "Timestamp 必须原样保留");
        Assert.IsTrue(received.IsKeyboardOriginated, "IsKeyboardOriginated 必须原样保留");
    }

    [TestMethod]
    public void OnClick传null时订阅方仍拿到非null参数()
    {
        // 契约：参数可空（无参调用点会自然写出 OnClick()），但订阅方永远拿到非 null，
        // 不必各自写判空 —— 这是"绝不抛、能降级就降级"的落地形式。
        var f = new ButtonFixture();
        ClickEventArgs? received = null;
        f.Button.Click += (_, e) => received = e;

        f.Button.OnClick(null);
        Assert.IsNotNull(received, "null 入参必须被补成空参数对象");

        // 完全不传（等价于旧的无参调用）也走同一条路。
        received = null;
        f.Button.OnClick();
        Assert.IsNotNull(received, "省略入参同样要拿到非 null 参数");
    }

    [TestMethod]
    public void 事件参数不含坐标()
    {
        // 回归护栏：ClickEventArgs 刻意不放 Position —— 八个平台只有 Wasm 拿得到坐标，
        // 放进来就要求其余七个平台填 null 或伪造 (0,0)。
        // 这条测试用反射把"没有坐标属性"钉住，防止将来有人好心加回来。
        var props = typeof(ClickEventArgs).GetProperties().Select(p => p.Name).ToArray();

        CollectionAssert.DoesNotContain(props, "Position",
            "ClickEventArgs 不得包含坐标：平台拿不到，放进来只能填 null 或伪造");
        CollectionAssert.DoesNotContain(props, "X", "同上，坐标不得以分量形式进入");
        CollectionAssert.DoesNotContain(props, "Y", "同上，坐标不得以分量形式进入");
    }

    // —— 2. 命令参与启用态合成 ——

    [TestMethod]
    public void CanExecute为假时按钮自动禁用()
    {
        var f = new ButtonFixture();
        f.Command.CanExecuteValue = false;

        f.Button.Command = f.Command;

        Assert.IsFalse(f.Button.IsEnabledEffective, "CanExecute=false 必须让合成启用态为假");
    }

    [TestMethod]
    public void CanExecuteChanged必须刷新启用态()
    {
        var f = new ButtonFixture();
        f.Button.Command = f.Command;
        Assert.IsTrue(f.Button.IsEnabledEffective);

        f.Command.CanExecuteValue = false;
        f.Command.RaiseCanExecuteChanged();
        Assert.IsFalse(f.Button.IsEnabledEffective, "CanExecute 变化后必须自动刷新");

        f.Command.CanExecuteValue = true;
        f.Command.RaiseCanExecuteChanged();
        Assert.IsTrue(f.Button.IsEnabledEffective);
    }

    [TestMethod]
    public void 摘掉命令后启用态回到自由值()
    {
        var f = new ButtonFixture();
        f.Command.CanExecuteValue = false;
        f.Button.Command = f.Command;
        Assert.IsFalse(f.Button.IsEnabledEffective);

        f.Button.Command = null;

        Assert.IsTrue(f.Button.IsEnabledEffective, "无命令时合成启用态不应停留在接管期的 false");
    }

    // —— 3. 意图与合成分离（双真相源的修复）——

    [TestMethod]
    public void 命令不得覆写用户的禁用意图()
    {
        // 回归护栏：早期实现里 UpdateCommandEnabled() 直接写 IsEnabled，
        // 用户手动禁用后，命令的 CanExecuteChanged 一到就把按钮改回可用，
        // 用户意图被静默丢弃。这里锁死"命令只参与合成，不碰 IsEnabled"。
        var f = new ButtonFixture();
        f.Button.IsEnabled = false;          // 用户意图：禁用
        f.Button.Command = f.Command;        // 命令可执行（CanExecuteValue 默认 true）

        Assert.IsFalse(f.Button.IsEnabled, "命令不得把用户的禁用意图改回 true");
        Assert.IsFalse(f.Button.IsEnabledEffective, "用户禁用优先于命令可执行：任一为假则为假");
    }

    [TestMethod]
    public void 用户禁用意图在CanExecuteChanged时不被翻回可用()
    {
        var f = new ButtonFixture();
        f.Button.Command = f.Command;
        f.Button.IsEnabled = false;

        f.Command.CanExecuteValue = false;
        f.Command.RaiseCanExecuteChanged();
        Assert.IsFalse(f.Button.IsEnabledEffective);

        // 关键一步：命令恢复可执行 —— 合成值仍须为假，因为用户意图还压着。
        f.Command.CanExecuteValue = true;
        f.Command.RaiseCanExecuteChanged();

        Assert.IsFalse(f.Button.IsEnabled, "两次通知都不得改写用户意图");
        Assert.IsFalse(f.Button.IsEnabledEffective, "用户禁用期间命令恢复可执行也不能自动可用");
    }

    [TestMethod]
    public void 用户重新启用后合成值跟随命令()
    {
        // 反向：意图放开，启用态即交回命令 —— 两条真相各自的边界都要成立，
        // 只测"用户禁用压得住"会漏掉"用户放开能还回去"。
        var f = new ButtonFixture();
        f.Button.Command = f.Command;
        f.Button.IsEnabled = false;
        Assert.IsFalse(f.Button.IsEnabledEffective);

        f.Command.CanExecuteValue = false;
        f.Button.IsEnabled = true;           // 用户放开，但命令恰不可执行

        Assert.IsFalse(f.Button.IsEnabledEffective, "意图为真时由命令决定");

        f.Command.CanExecuteValue = true;
        f.Command.RaiseCanExecuteChanged();
        Assert.IsTrue(f.Button.IsEnabledEffective);
    }

    [TestMethod]
    public void 命令不可执行时用户禁用再放开仍然禁用()
    {
        // 三方状态的全组合里最容易错的一组：意图从 true → false → true，
        // 而命令始终不可执行。终态必须为假，且 _lastEffectiveEnabled 的去重
        // 不能把中间那次"没变化"（false→false）误判成"有效值没变所以不用发"。
        var f = new ButtonFixture();
        f.Command.CanExecuteValue = false;
        f.Button.Command = f.Command;
        Assert.IsFalse(f.Button.IsEnabledEffective);

        f.Button.IsEnabled = false;          // 合成值 false → false（无变化）
        f.Button.IsEnabled = true;           // 合成值 false → false（仍无变化）

        Assert.IsFalse(f.Button.IsEnabledEffective, "命令不可执行时，用户放开禁用意也只是回到命令的答案");
    }

    // —— 4. 属性通知 ——

    [TestMethod]
    public void IsEnabled变更必须下发属性通知()
    {
        var f = new ButtonFixture();
        var before = f.Handler.PropertyUpdates.Count;

        f.Button.IsEnabled = false;

        // 恰好一次，且是<b>合成值</b>那一路（Button 的合成闸门），不是基类的逐属性转发。
        // 数量锁成 1 有两层意义：少于 1 说明平台读不到新启用态；
        // 多于 1 说明两条路都在发 —— 那样"意图变了但合成值没变"的场景
        // 会白白惊动八个平台（见 ButtonTicket.IsEnabledEffective 的说明）。
        Assert.AreEqual(before + 1,
            f.Handler.PropertyUpdates.Count(k => k == nameof(IButton.IsEnabled)),
            "合成启用态变化必须下发恰好一次（平台桥靠它拿到新值）");
    }

    [TestMethod]
    public void IsEnabled赋相同值不下发属性通知()
    {
        var f = new ButtonFixture();
        f.Button.IsEnabled = false;
        var before = f.Handler.PropertyUpdates.Count;

        f.Button.IsEnabled = false;          // 同值

        Assert.AreEqual(before, f.Handler.PropertyUpdates.Count,
            "同值不得重复下发（SetValue 的相等短路 + _lastEffectiveEnabled 的去重）");
    }

    [TestMethod]
    public void CanExecuteChanged但合成值未变时不下发属性通知()
    {
        var f = new ButtonFixture();
        f.Button.Command = f.Command;
        var before = f.Handler.PropertyUpdates.Count;

        // 命令可执行性没变，只是喊了一声 —— 合成值仍是 true，不该惊动平台。
        f.Command.RaiseCanExecuteChanged();

        Assert.AreEqual(before, f.Handler.PropertyUpdates.Count,
            "合成值没变就不该下发，否则八个平台每次都白写一遍原生启用态");
    }

    [TestMethod]
    public void 命令导致合成值变化时必须下发属性通知()
    {
        var f = new ButtonFixture();
        f.Button.Command = f.Command;
        var before = f.Handler.PropertyUpdates.Count(k => k == nameof(IButton.IsEnabled));

        f.Command.CanExecuteValue = false;
        f.Command.RaiseCanExecuteChanged();

        Assert.AreEqual(before + 1,
            f.Handler.PropertyUpdates.Count(k => k == nameof(IButton.IsEnabled)),
            "合成值真变了必须下发一次");
    }

    [TestMethod]
    public void 合成值不变时意图来回不下发属性通知()
    {
        // 命令不可执行 → 合成值恒为假。此时用户禁用再放开，合成值一次都没变，
        // 平台不该收到任何 IsEnabled 键 —— 这是"合成值闸门独占下发"的直接证据：
        // 若基类的逐属性转发还留着，这里会冒出两次通知。
        var f = new ButtonFixture();
        f.Command.CanExecuteValue = false;
        f.Button.Command = f.Command;
        var before = f.Handler.PropertyUpdates.Count(k => k == nameof(IButton.IsEnabled));

        f.Button.IsEnabled = false;   // 合成 false → false
        f.Button.IsEnabled = true;    // 合成 false → false

        Assert.AreEqual(before,
            f.Handler.PropertyUpdates.Count(k => k == nameof(IButton.IsEnabled)),
            "合成值没变时，用户意图的来回不该惊动平台");
    }

    // —— 5. 命令订阅的生命周期（2026-09-22 补）——

    [TestMethod]
    public void 设上命令必须订阅CanExecuteChanged()
    {
        var f = new ButtonFixture();
        var command = new SubscriptionCountingCommand();

        f.Button.Command = command;

        Assert.AreEqual(1, command.Subscribers,
            "设上命令就必须订阅 —— 否则命令喊 CanExecuteChanged 时按钮不会刷新启用态");
    }

    [TestMethod]
    public void 换掉命令必须退订旧命令()
    {
        var f = new ButtonFixture();
        var first = new SubscriptionCountingCommand();
        var second = new SubscriptionCountingCommand();

        f.Button.Command = first;
        f.Button.Command = second;

        Assert.AreEqual(0, first.Subscribers, "被换掉的命令必须退订");
        Assert.AreEqual(1, second.Subscribers, "新命令恰好挂一个订阅");
    }

    [TestMethod]
    public void 显式Dispose必须退订命令()
    {
        // 回归护栏（2026-09-22）：订阅原先只在"命令被换掉"时退订，销毁这条路没有退。
        // 命令往往是长命对象（页面级 / 应用级共享命令、ViewModel 上的命令），
        // 于是它替一个已经死掉的按钮保着强引用 —— 按钮连同 Handler 与整棵子树都回收不掉；
        // 而且命令每次喊 CanExecuteChanged，都还会走到已销毁按钮的合成值刷新上。
        var f = new ButtonFixture();
        var command = new SubscriptionCountingCommand();
        f.Button.Command = command;
        Assert.AreEqual(1, command.Subscribers, "前置条件：订阅已建立");

        f.Button.Dispose();

        Assert.AreEqual(0, command.Subscribers,
            "★ 显式销毁必须退订命令的 CanExecuteChanged —— 否则长命命令会一直持有已销毁的按钮。");
    }

    [TestMethod]
    public void 终结器路径不得退订命令()
    {
        // 与 MxObject.Dispose(bool) 的规则同源：终结器跑在 GC 线程上，而 -= 要碰托管对象（命令），
        // 那条路径上禁止触碰托管 / 原生对象。这条测试锁的是"别好心把退订挪到 OnDispose 最前面、
        // 不加 disposing 判断"。
        TestAppContext.EnsureInitialized();
        var probe = new ButtonDisposeProbe();
        var command = new SubscriptionCountingCommand();
        probe.Command = command;
        Assert.AreEqual(1, command.Subscribers, "前置条件：订阅已建立");

        probe.SimulateFinalizer();

        Assert.AreEqual(1, command.Subscribers,
            "★ 终结器路径不得退订：那是 GC 线程上碰托管对象。");
    }
}
