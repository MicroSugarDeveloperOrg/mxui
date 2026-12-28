namespace MicroSugar.Mxui;

/// <summary>
/// <see cref="IWindowManager.Changed"/> 的事件参数：只说"变的是哪一类事"，
/// 不携带变化前后的完整状态。
///
/// <para>
/// <b>为什么信息量刻意这么少</b>：本事件是<b>粗粒度</b>的"有变化，请重新拉取"。
/// 若在这里塞进"新窗口列表"之类的快照，就等于把各平台的信息量差异（有的平台报得出
/// 激活切换、有的报不出）固化进事件契约，应用侧会开始依赖某个平台恰好会填的字段。
/// 现在只给"变化种类 + 涉及哪个窗口"，要完整状态请读
/// <see cref="IWindowManager.All"/> / <see cref="IWindowManager.Active"/> ——
/// 那两条通道各平台都保证正确。
/// </para>
///
/// <para>
/// <b>进程级事件</b>：整个进程只有一份（挂在 <see cref="IWindowManager"/> 上），
/// 不是每个窗口一份。理由与 <see cref="IDisplayProvider.Changed"/> 相同 ——
/// "现在有哪些窗口"是应用级事实，多窗口应用不该收到 N 份重复通知。
/// </para>
/// </summary>
public class WindowCollectionChangedEventArgs : EventArgs
{
    /// <summary>构造事件参数。</summary>
    /// <param name="kind">变化种类。</param>
    /// <param name="window">涉及的窗口；无法确定时为 <c>null</c>。</param>
    public WindowCollectionChangedEventArgs(WindowCollectionChangeKind kind, IWindow? window = null)
    {
        Kind = kind;
        Window = window;
    }

    /// <summary>变化种类。</summary>
    public WindowCollectionChangeKind Kind { get; }

    /// <summary>
    /// 涉及的窗口。对 <see cref="WindowCollectionChangeKind.Opened"/> /
    /// <see cref="WindowCollectionChangeKind.Closed"/> / <see cref="WindowCollectionChangeKind.Activated"/>
    /// 是那个具体窗口；对 <see cref="WindowCollectionChangeKind.Unknown"/> 或平台报不出时是 <c>null</c>。
    ///
    /// <para>
    /// ⚠️ 收到 <see cref="WindowCollectionChangeKind.Closed"/> 时这个引用指向的窗口
    /// <b>已经关闭</b>（它已从登记册移除），只应拿它做身份比较 / 日志，
    /// 不要再调它的方法去操作原生窗口。
    /// </para>
    /// </summary>
    public IWindow? Window { get; }
}

/// <summary>登记册发生的变化种类。刻意粗粒度 —— 见 <see cref="WindowCollectionChangedEventArgs"/>。</summary>
public enum WindowCollectionChangeKind
{
    /// <summary>窗口已显示并登记进册。</summary>
    Opened,

    /// <summary>窗口已关闭并出册。</summary>
    Closed,

    /// <summary>激活（焦点）窗口发生变化。</summary>
    Activated,

    /// <summary>变化种类无法归类（平台事件语义不明时使用，应用侧按"有变化"处理即可）。</summary>
    Unknown,
}
