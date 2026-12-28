using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「键盘 + 焦点」这一族 API 的契约护栏（2026-09-20 与功能一起落地）。
///
/// <para>
/// 钉住的设计决定：
/// <list type="number">
/// <item><b>Key 数值对齐 Win32 VK</b>：WinForms 桥靠它直接 <c>(Key)keys</c> 换算 ——
/// 谁改了枚举数值就是静默砸掉整张 WinForms 映射表。别名成员必须与主名同值。</item>
/// <item><b>查询与事件是两条通道</b>：IsKeyDown（OS 级查询，挂应用）与
/// KeyDown（窗口事件路由）互不替代；查询兜底永远非 null、不抛。</item>
/// <item><b>焦点迁移的顺序契约</b>：旧视图 LostFocus 先于新视图 GotFocus；
/// 迁移幂等；不可聚焦的视图 Focus() 返回 false 且不产生任何状态变化。</item>
/// <item><b>按键路由次序</b>：焦点视图 → 沿可视树向上 → 窗口级；任一层
/// Handled 即停；Tab 在冒泡之后被遍历消费（消费成功即 Handled，不再落窗口级）。</item>
/// <item><b>Tab 遍历序</b> = Content 子树深度优先的文档序（与绘制层次同一份次序），
/// 循环回绕；无焦点时正向落到第一个。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>本文件验不到的那件事</b>：八个桥有没有真的把原生键盘事件接上
/// <see cref="IView.OnKeyDown"/>、native → Key 映射表译得对不对 ——
/// 那只能靠各桥探针/真机实测（与屏幕信息闸门同一句话）。
/// </para>
/// </summary>
[TestClass]
public class KeyboardFocusContractTests
{
    MxuiApplication _app = default!;

    [TestInitialize]
    public void ResetBefore()
    {
        _app = TestAppContext.EnsureInitialized();
        _app.AttachKeyboardProvider(null);
    }

    [TestCleanup]
    public void ResetAfter() => _app.AttachKeyboardProvider(null);

    // ---- 1. Key 枚举：数值是跨程序集契约 ----

    [TestMethod]
    public void Key_数值对齐Win32VK()
    {
        // WinForms 桥的 Keys 枚举与 Win32 VK 同值，可以直接 (Key)keys 换算。
        // 改任何一个数值 = 静默砸掉整张映射表，所以这里钉一排采样点。
        Assert.AreEqual(0, (int)Key.None);
        Assert.AreEqual(8, (int)Key.Back);
        Assert.AreEqual(13, (int)Key.Return);
        Assert.AreEqual(32, (int)Key.Space);
        Assert.AreEqual(37, (int)Key.Left);
        Assert.AreEqual(65, (int)Key.A);
        Assert.AreEqual(90, (int)Key.Z);
        Assert.AreEqual(112, (int)Key.F1);
        Assert.AreEqual(123, (int)Key.F12);
        Assert.AreEqual(160, (int)Key.LeftShift);
        Assert.AreEqual(165, (int)Key.RightAlt);
        Assert.AreEqual(186, (int)Key.OemSemicolon);
    }

    [TestMethod]
    [DataRow("Return", "Enter")]
    [DataRow("Back", "Backspace")]
    [DataRow("Prior", "PageUp")]
    [DataRow("Next", "PageDown")]
    [DataRow("Snapshot", "PrintScreen")]
    [DataRow("Capital", "CapsLock")]
    public void Key_别名成员必须与主名同值(string primary, string alias)
    {
        Assert.AreEqual(Enum.Parse<Key>(primary), Enum.Parse<Key>(alias));
    }

    // ---- 2. A 通道：查询服务挂在应用上，兜底语义与 Display 一致 ----

    [TestMethod]
    public void Keyboard_未接实现时兜底()
    {
        Assert.IsFalse(_app.Keyboard.IsSupported);
        Assert.IsFalse(_app.Keyboard.IsKeyDown(Key.A)); // 不抛
    }

    [TestMethod]
    public void Keyboard_接上后转发查询()
    {
        var fake = new FakeKeyboardProvider { AnswerFor = Key.F5, Answer = true };
        _app.AttachKeyboardProvider(fake);

        Assert.IsTrue(_app.Keyboard.IsSupported);
        Assert.IsTrue(_app.Keyboard.IsKeyDown(Key.F5));
        Assert.AreEqual(Key.F5, fake.LastQueried); // 请求真的到了平台
        Assert.IsFalse(_app.Keyboard.IsKeyDown(Key.A));

        // 摘掉后回到兜底（TestCleanup 也会做，这里显式钉一遍）。
        _app.AttachKeyboardProvider(null);
        Assert.IsFalse(_app.Keyboard.IsSupported);
        Assert.IsFalse(_app.Keyboard.IsKeyDown(Key.F5));
    }

    sealed class FakeKeyboardProvider : IKeyboardProvider
    {
        public bool IsSupported => true;
        public Key AnswerFor { get; set; }
        public bool Answer { get; set; }
        public Key LastQueried { get; private set; } = Key.None;

        public bool IsKeyDown(Key key)
        {
            LastQueried = key;
            return key == AnswerFor && Answer;
        }
    }

    // ---- 3. 焦点：默认值与迁移语义 ----

    [TestMethod]
    public void Focusable_默认值()
    {
        Assert.IsFalse(new Panel().Focusable, "容器默认不可聚焦");
        Assert.IsTrue(new Button { Content = "b" }.Focusable, "按钮（交互控件）默认可聚焦");
    }

    [TestMethod]
    public void Focusable_每次变化只下发一次平台更新()
    {
        using var panel = new Panel();
        var handler = new FocusableRecordingHandler();
        handler.SetVirtualView(panel);
        panel.Handler = handler;

        panel.Focusable = true;

        CollectionAssert.AreEqual(new[] { nameof(IView.Focusable) }, handler.PropertyUpdates);
    }

    sealed class FocusableRecordingHandler : IViewHandler
    {
        public List<string> PropertyUpdates { get; } = new();
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) => PropertyUpdates.Add(property);
        public bool Invoke(string command, object? args = null) => true;
        public void DisconnectHandler() { }
    }

    [TestMethod]
    public void Focus_不可聚焦时拒绝且不产生状态()
    {
        // The focused view is process-wide, so an earlier test in the same run may still hold it: a refused request
        // must leave whatever is focused unchanged.
        var before = View.CurrentlyFocusedView;
        var panel = new Panel();
        Assert.IsFalse(panel.Focus());
        Assert.IsFalse(panel.IsFocused);
        Assert.AreSame(before, View.CurrentlyFocusedView);
    }

    [TestMethod]
    public void Focus_迁移顺序_旧LostFocus先于新GotFocus()
    {
        var b1 = new Button { Content = "1" };
        var b2 = new Button { Content = "2" };
        var order = new List<string>();
        b1.LostFocus += (_, _) => order.Add("b1.Lost");
        b2.GotFocus += (_, _) => order.Add("b2.Got");

        Assert.IsTrue(b1.Focus());
        Assert.IsTrue(b1.IsFocused);
        Assert.AreEqual(b1, View.CurrentlyFocusedView);

        Assert.IsTrue(b2.Focus());
        CollectionAssert.AreEqual(new[] { "b1.Lost", "b2.Got" }, order);
        Assert.IsFalse(b1.IsFocused);
        Assert.IsTrue(b2.IsFocused);
        Assert.AreEqual(b2, View.CurrentlyFocusedView);
    }

    [TestMethod]
    public void Focus_重复聚焦幂等()
    {
        var b = new Button { Content = "b" };
        int got = 0;
        b.GotFocus += (_, _) => got++;

        Assert.IsTrue(b.Focus());
        Assert.IsTrue(b.Focus()); // 已是焦点：无第二次事件
        Assert.AreEqual(1, got);
    }

    [TestMethod]
    public void OnGotFocus_平台上报走同一迁移()
    {
        var b1 = new Button { Content = "1" };
        var b2 = new Button { Content = "2" };
        b1.Focus();

        int lost = 0;
        b1.LostFocus += (_, _) => lost++;

        b2.OnGotFocus(EventArgs.Empty); // 桥只报"谁获得了焦点"
        Assert.AreEqual(1, lost);       // 旧焦点由 Core 收敛
        Assert.IsFalse(b1.IsFocused);
        Assert.IsTrue(b2.IsFocused);
        Assert.AreEqual(b2, View.CurrentlyFocusedView);

        b2.OnGotFocus(EventArgs.Empty); // 重复上报幂等
        Assert.AreEqual(1, lost);
    }

    [TestMethod]
    public void OnLostFocus_未持有时是安全无操作()
    {
        var b = new Button { Content = "b" };
        int lost = 0;
        b.LostFocus += (_, _) => lost++;

        b.OnLostFocus(EventArgs.Empty);
        Assert.AreEqual(0, lost);
        Assert.IsFalse(b.IsFocused);
    }

    // ---- 4. B 通道：窗口路由 ----

    [TestMethod]
    public void Window_KeyDown_沿焦点链冒泡且Handled即停()
    {
        var (window, stack, b) = SampleTree();

        var hits = new List<string>();
        b.KeyDown += (_, e) => { hits.Add("b"); e.Handled = true; };
        stack.KeyDown += (_, e) => hits.Add("stack");
        window.KeyDown += (_, e) => hits.Add("window");

        b.Focus();
        window.OnKeyDown(new KeyEventArgs(Key.A));

        CollectionAssert.AreEqual(new[] { "b" }, hits, "最内层 Handled 后，外层与窗口级都不应再收到");
    }

    [TestMethod]
    public void Window_KeyDown_无人处理时落窗口级()
    {
        var (window, _, b) = SampleTree();
        b.Focus();

        object? windowSender = null;
        KeyEventArgs? windowArgs = null;
        window.KeyDown += (s, e) => { windowSender = s; windowArgs = e; };

        window.OnKeyDown(new KeyEventArgs(Key.F5));

        Assert.AreSame(window, windowSender);
        Assert.AreEqual(Key.F5, windowArgs!.Key);
        Assert.IsFalse(windowArgs.Handled);
    }

    [TestMethod]
    public void Window_无焦点时按键直接落窗口级()
    {
        var (window, _, _) = SampleTree(); // 没人获得焦点

        int viewHits = 0, windowHits = 0;
        window.KeyDown += (_, _) => windowHits++;
        window.OnKeyDown(new KeyEventArgs(Key.A));

        Assert.AreEqual(0, viewHits);
        Assert.AreEqual(1, windowHits);
    }

    [TestMethod]
    public void Window_Tab遍历_正向_反向_回绕()
    {
        var (window, stack, _) = SampleTree(); // 3 个按钮
        var b = (Button)stack.Children[0]!;
        var b2 = (Button)stack.Children[1]!;
        var b3 = (Button)stack.Children[2]!;

        // 无焦点 → 第一个
        window.OnKeyDown(new KeyEventArgs(Key.Tab));
        Assert.AreEqual(b, window.FocusedView);

        // 正向推进
        window.OnKeyDown(new KeyEventArgs(Key.Tab));
        Assert.AreEqual(b2, window.FocusedView);

        // Shift+Tab 退回
        window.OnKeyDown(new KeyEventArgs(Key.Tab, ModifierKeys.Shift));
        Assert.AreEqual(b, window.FocusedView);

        // 正向到末尾再回绕
        b3.Focus();
        window.OnKeyDown(new KeyEventArgs(Key.Tab));
        Assert.AreEqual(b, window.FocusedView, "末尾回绕到第一个");
    }

    [TestMethod]
    public void Window_Tab消费后不落窗口级事件()
    {
        var (window, _, _) = SampleTree();
        int windowHits = 0;
        window.KeyDown += (_, _) => windowHits++;

        window.OnKeyDown(new KeyEventArgs(Key.Tab)); // 无焦点 → 遍历落到第一个控件
        Assert.AreEqual(0, windowHits, "Tab 被遍历消费，不落窗口级");

        window.OnKeyDown(new KeyEventArgs(Key.Tab)); // 有焦点 → 推进，同样被消费
        Assert.AreEqual(0, windowHits);

        window.OnKeyDown(new KeyEventArgs(Key.F5)); // 非 Tab 键照常落窗口级
        Assert.AreEqual(1, windowHits);
    }

    [TestMethod]
    public void Window_唯一可聚焦时Tab无处可去()
    {
        var window = new Window();
        var b = new Button { Content = "only" };
        window.Content = b;
        b.Focus();

        int windowHits = 0;
        window.KeyDown += (_, _) => windowHits++;
        window.OnKeyDown(new KeyEventArgs(Key.Tab));

        Assert.AreEqual(1, windowHits, "遍历失败 → 按未处理落窗口级");
        Assert.AreEqual(b, window.FocusedView);
    }

    [TestMethod]
    public void Window_KeyUp_同路由但无Tab遍历()
    {
        var (window, stack, b) = SampleTree();
        b.Focus();

        var hits = new List<string>();
        b.KeyUp += (_, _) => hits.Add("b");
        stack.KeyUp += (_, _) => hits.Add("stack");
        window.KeyUp += (_, _) => hits.Add("window");

        window.OnKeyUp(new KeyEventArgs(Key.A));
        CollectionAssert.AreEqual(new[] { "b", "stack", "window" }, hits);

        hits.Clear(); // 第二次调用是独立的一轮路由，计数清零再验
        window.OnKeyUp(new KeyEventArgs(Key.Tab)); // 无遍历语义
        CollectionAssert.AreEqual(new[] { "b", "stack", "window" }, hits);
    }

    [TestMethod]
    public void Window_FocusedView_沿树自查()
    {
        var (window, stack, b) = SampleTree();
        Assert.IsNull(window.FocusedView);

        b.Focus();
        Assert.AreEqual(b, window.FocusedView);

        b.OnLostFocus(EventArgs.Empty);
        Assert.IsNull(window.FocusedView);
    }

    // ---- 键盘成员的"单一声明"闸门（2026-09-20 修 CS0108 时立）----

    /// <summary>
    /// <see cref="IWindow"/> 不得重复声明键盘成员（<c>KeyDown</c>/<c>KeyUp</c>/<c>OnKeyDown</c>/<c>OnKeyUp</c>）。
    ///
    /// <para>
    /// 曾重复声明过：编译器只给一条 <c>CS0108</c> 隐藏警告 —— 而本仓 Release 下
    /// <c>TreatWarningsAsErrors</c> 会让构建直接失败；更坏的是实现类若各写一份事件字段，
    /// 就会出现"经 <see cref="IWindow"/> 引用订阅的处理器永远不触发"这种运行期无从察觉的错。
    /// 与 <c>IWindow_不得再重复声明_Min_Max</c> 是同一条纪律（那边是属性，这边是事件与方法）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void IWindow_不得重复声明键盘成员()
    {
        const System.Reflection.BindingFlags Declared =
            System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.DeclaredOnly;

        var declaredOnWindow = typeof(IWindow).GetMembers(Declared)
            .Select(m => m.Name)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var name in new[] { "KeyDown", "KeyUp", "OnKeyDown", "OnKeyUp" })
        {
            Assert.IsFalse(declaredOnWindow.Contains(name),
                $"IWindow 不得再声明 {name} —— 它继承自 IView 的那一份（见本测试说明）。");
        }
    }

    /// <summary>
    /// 事件存储只有一份：<c>Window</c> 自己不得再声明 <c>KeyDown</c>/<c>KeyUp</c> 事件字段。
    /// </summary>
    [TestMethod]
    public void Window_不得再声明键盘事件字段()
    {
        const System.Reflection.BindingFlags Declared =
            System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.DeclaredOnly;

        var declaredOnWindow = typeof(Window).GetMembers(Declared)
            .Select(m => m.Name)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var name in new[] { "KeyDown", "KeyUp" })
        {
            Assert.IsFalse(declaredOnWindow.Contains(name),
                $"Window 不得再声明 {name} —— 它与 View（IView 那一份）必须是同一份存储。");
        }
    }

    /// <summary>
    /// 上面两条闸门的**行为面**：同一个事件，经 <see cref="IView"/> 引用订阅与经
    /// <see cref="IWindow"/> 引用订阅必须都收得到 —— 这正是"两份存储"会静默砸掉的语义。
    /// </summary>
    [TestMethod]
    public void 键盘事件只有一份存储_经IView订阅照样触发()
    {
        var (window, _, _) = SampleTree();
        int viaView = 0, viaWindow = 0;
        ((IView)window).KeyDown += (_, _) => viaView++;
        window.KeyDown += (_, _) => viaWindow++;

        // 经接口引用派发（桥走的就是这条路：virtualView 是 IView）——
        // 必须落到 Window 覆写的路由上，而不是基类的空实现。
        ((IView)window).OnKeyDown(new KeyEventArgs(Key.A));

        Assert.AreEqual(1, viaView, "经 IView 订阅的处理器没被触发 = 事件被存了两份。");
        Assert.AreEqual(1, viaWindow);
    }

    // ---- 工装 ----

    /// <summary>窗口 → Stack → 3 个按钮的最小树。返回的 window 未 Show（测试不需要平台）。</summary>
    static (Window window, StackPanel stack, Button b1) SampleTree()
    {
        var window = new Window();
        var stack = new StackPanel();
        var b1 = new Button { Content = "1" };
        var b2 = new Button { Content = "2" };
        var b3 = new Button { Content = "3" };
        stack.Children.Add(b1);
        stack.Children.Add(b2);
        stack.Children.Add(b3);
        window.Content = stack;
        return (window, stack, b1);
    }
}

