namespace MicroSugar.Mxui;

/// <summary>
/// 应用级窗口登记册：跟踪本进程里还活着哪些窗口，并据此决定生命周期动作
/// （级联关闭、按 <see cref="AppExitMode"/> 决定进程是否收摊）。
///
/// <para>
/// <b>为什么需要它（要解决的问题）</b>：在本类型出现之前，"谁持有窗口引用"是应用自己的事。
/// 于是两件事必然出错：
/// <list type="bullet">
/// <item><b>孤儿窗口</b>：主窗口关了，附属窗口还在 —— 它们往往 <c>ShowInTaskbar = false</c>，
/// 既没有任务栏入口也没有父窗口，用户只能靠任务管理器结束进程。修法只能是手写
/// <c>main.Closed += (_, _) =&gt; { child?.Close(); }</c>，而这个补丁<b>每开一个附属窗口就要记得补一次</b>，
/// 忘了就漏。</item>
/// <item><b>进程不收摊</b>：全部窗口都关了、界面什么都不剩，进程却还在跑 ——
/// 因为没有任何东西在"窗口全没了"这个时刻做事。</item>
/// </list>
/// 两者都是<b>平台无关的策略</b>：八个桥各写一遍必然写成八份不一致的实现。所以它跟
/// <see cref="IMxuiApplication.Displays"/> 一样挂在应用上，由 Core 实现一次。
/// </para>
///
/// <para>
/// <b>登记是自动的，不需要应用手动 Register</b>。这是本设计的核心取舍：如果登记要靠应用
/// 显式调用，那"忘了登记"就成了新的孤儿来源 —— 等于用手写 <c>Register()</c> 替换手写
/// <c>Closed += ...</c>，错误照犯。所以登记发生在 <see cref="IWindow.Show"/> 内部，
/// <b>登记册与平台真相天然一致</b>：窗口真的显示出来了，就真的在册；真的关闭了，就真的出册。
/// 应用侧只需要<b>声明归属</b>（设 <see cref="IWindow.Owner"/>），不需要搬运生命周期。
/// </para>
///
/// <para>
/// <b>永远非 <c>null</c></b>：<see cref="IMxuiApplication.Windows"/> 从应用构造起就存在
/// （与 <c>Displays</c> 同一条兜底规则），"还没 Build()"只表现为登记册为空，
/// 而不是调用点上的 <c>NullReferenceException</c>。判断"本平台支不支持多窗口"
/// 请看 <see cref="IsMultiWindowSupported"/>，<b>不要</b>靠"册子里只有一项"去猜 ——
/// 那在"桌面平台只开了一个窗口"时会把结论搞反。
/// </para>
///
/// <para>
/// <b>线程约定</b>：窗口的创建 / 显示 / 关闭必须在 UI 线程上（各平台的原生窗口 API 都要求如此）。
/// 本登记册因此不保证线程安全，也不做跨线程封送 —— 从后台线程碰它属于用法错误
/// （要动窗口请走 <see cref="IMxuiApplication.Dispatcher"/>）。
/// </para>
///
/// <para>
/// <b>本接口<b>不</b>由桥接层实现</b>：这与 <see cref="IDisplayProvider"/> 的形态不同
/// （那个是双向契约、桥接层实现一半）。窗口登记册里没有一行代码需要问操作系统 ——
/// "哪些窗口活着"由 Core 自己记账就够，"进程要不要退出"也由 Core 的退出模式决定。
/// 唯一需要平台的地方是"让进程退出"这个动作，那走既有的 <see cref="IApplicationLifeCycle"/>。
/// 所以本接口是<b>纯 Core 契约</b>，八个桥不需要为它写任何东西。
/// </para>
/// </summary>
public interface IWindowManager
{
    /// <summary>
    /// 当前登记在册的窗口（按显示顺序）。
    ///
    /// <para>
    /// <b>每次访问都返回当下的快照</b>，不是活视图 —— 拿到之后窗口又开关了不会反映到这个列表上。
    /// 想"变了就知道"就订阅 <see cref="Changed"/>。
    /// </para>
    ///
    /// <para>
    /// <b>不含已关闭的窗口</b>：窗口一旦关闭即出册（这也是"孤儿"不存在的意义所在）。
    /// 单窗口平台（移动端 / Wasm）最多一项。
    /// </para>
    /// </summary>
    IReadOnlyList<IWindow> All { get; }

    /// <summary>
    /// 当前处于激活（获得焦点）状态的窗口；没有窗口、或平台报不出焦点时返回 <c>null</c>。
    ///
    /// <para>
    /// <b>靠 <see cref="IWindow.Activated"/> / <see cref="IWindow.Deactivated"/> 维护</b>，
    /// 因此它的精度取决于平台的事件质量 —— 只当参考，不要当作权限判据。
    /// </para>
    /// </summary>
    IWindow? Active { get; }

    /// <summary>
    /// 本平台是否支持"同时存在多个窗口"。
    ///
    /// <para>
    /// 桌面四平台（Windows / macOS / Linux）为 <c>true</c>；
    /// <b>移动端与 Wasm 为 <c>false</c></b> —— Android 一个 Activity、
    /// iOS 一个 <c>UIWindow</c> 层次、浏览器一个页面，都放不下第二个顶层窗口。
    /// 由平台侧启动代码经 <c>ApplicationBuilder.UseSingleWindow()</c> 声明。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>"不支持"不等于"登记册不可用"</b>：这些平台上本登记册照样工作，
    /// <see cref="All"/> 就是那个唯一窗口的列表（长度 0 或 1）、级联关闭也照常成立
    /// （虽然没什么可级联的）。之所以要这一位，是为了让调用方能<b>明确分支</b> ——
    /// 比如"要不要画一个'新建窗口'按钮"，而不是去猜"为什么 Open 没反应"。
    /// </para>
    ///
    /// <para>
    /// 注意 <b><see cref="All"/>.Count == 1 不能反推出本值为 <c>true</c></b>
    /// （桌面平台只开一个窗口时正是这个状态）。
    /// </para>
    /// </summary>
    bool IsMultiWindowSupported { get; }

    /// <summary>
    /// 登记册内容变化（窗口显示 / 关闭 / 激活切换）时触发。
    ///
    /// <para>
    /// <b>这是进程级事件</b>，不是每个窗口一份 —— 与 <see cref="IDisplayProvider.Changed"/>
    /// 同一条理由：窗口数量是应用级事实。多窗口应用因此不会收到 N 份重复通知。
    /// </para>
    ///
    /// <para>
    /// 触发时机既包括"窗口增删"，也包括"激活窗口换了" —— 后者会改变 <see cref="Active"/>。
    /// 所以本事件是<b>粗粒度</b>的"有变化，请重新拉取"，不要试图从参数里读细节
    /// （那会让各平台的信息量差异泄漏到应用侧）。收到就重新读 <see cref="All"/> /
    /// <see cref="Active"/>。
    /// </para>
    /// </summary>
    event EventHandler<WindowCollectionChangedEventArgs>? Changed;

    /// <summary>
    /// 关闭全部在册窗口（按"先子后父"的顺序，即 owner 链的叶子优先）。
    ///
    /// <para>
    /// 这是"应用要收摊了"的显式入口，也是 <see cref="AppExitMode"/> 命中退出条件时
    /// Core 内部走的那条路。注意<b>它可能与用户逐个点关闭的结果不同</b>：
    /// 本方法不理会 <see cref="IWindow.Closing"/> 里的取消请求之外的东西 —— 具体说，
    /// 若某个窗口在 Closing 里 <c>Cancel = true</c>，<b>它会留在册子里</b>，
    /// 除非调用方传 <paramref name="force"/>。
    /// </para>
    /// </summary>
    /// <param name="force">
    /// <c>true</c> 时无视 <see cref="IWindow.Closing"/> 的取消请求（用于应用退出这类
    /// 用户无法拒绝的场景）；<c>false</c> 时尊重取消。
    /// </param>
    void CloseAll(bool force = false);

    // ========================================================================
    //  基础设施成员：由框架调用，应用代码不该碰
    // ========================================================================
    //
    // 下面四个方法暴露在公共接口上，是因为 Window（在 Controls 程序集里）需要驱动登记册，
    // 而 Controls 只能看到 Core 的 public 表面。它们是"程序集之间的内部管道"，
    // 不是给应用用的 API —— 所以刻意加了 Register 这种不好听的直白名字，
    // 让人一眼看出"这不是你该调的东西"，而不是起个像业务 API 的名字诱导误用。
    //
    // 应用要"关掉所有窗口"请用 CloseAll，要"打开窗口"就 new + Show()，
    // 都不需要手动登记（见本接口顶部的说明）。

    /// <summary>
    /// [框架内部] 窗口显示后登记进册。<b>应用不要直接调用</b> —— 写 <c>window.Show()</c>
    /// 即可，登记是自动的。幂等。
    /// </summary>
    void Register(IWindow window);

    /// <summary>
    /// [框架内部] 窗口关闭后出册，并触发级联关闭与退出判定。<b>应用不要直接调用</b>。
    /// </summary>
    void Unregister(IWindow window);

    /// <summary>
    /// [框架内部] 记录窗口获得焦点。<b>应用不要直接调用</b>。
    /// </summary>
    void SetActive(IWindow window);

    /// <summary>
    /// [框架内部] 记录窗口失去焦点。<b>应用不要直接调用</b>。
    /// </summary>
    void ClearActive(IWindow window);
}
