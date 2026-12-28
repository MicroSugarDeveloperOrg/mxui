using Windows.Storage.Pickers;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// WinUI 桥的平台元素：<b>持有"当前模式对应的那个选择器"，并在模式切换时换掉它</b>。
///
/// <para>
/// <b>为什么需要这个持有物</b>：与 WinForms 桥同因，但成因不同 ——
/// WinUI 的三种模式同样是<b>三个互不继承的类</b>
/// （<c>FileOpenPicker</c> / <c>FolderPicker</c> / <c>FileSavePicker</c>），
/// 而 <see cref="PlatformView{T}"/> 是<b>不可换的</b>（<c>ViewHandler.PlatformView</c> 的
/// setter 是 <c>private protected</c>，桥改不了它）。
/// 于是"能装下三种模式"必须由<b>内容可变的持有物</b>承担。
/// </para>
///
/// <para>
/// ⚠️ <b>本类型的 <see cref="Native"/> 是 <c>object</c>，这不是偷懒</b>：
/// WinRT 的这三个选择器<b>没有任何共同基类、也没有共同的 WinRT 接口</b>
/// （<c>FileOpenPicker</c> 与 <c>FileSavePicker</c> 连继承树都是各自独立的）。
/// WinForms 那边能写 <c>CommonDialog</c> 是因为它真有这个基类；
/// WinUI 这边<b>客观不存在</b>可用的公共类型，硬造一个空接口只是为了好看。
/// 消费方按<b>具体类型</b>分流（<c>is FileOpenPicker</c> …），
/// 这也正是"三模式是三个类"这条平台事实向上冒泡的地方。
/// </para>
///
/// <para>
/// Native 保留目录模式的旧版 WinRT 投影及其映射。实际呈现目录时，
/// FileDialogHandler 为当前 WindowId 创建 Windows App SDK FolderPicker。
/// </para>
/// <para>
/// <b>复用策略</b>：选择器<b>一次创建、反复 <c>Pick*Async</c></b>；
/// 只有 <see cref="FileDialogMode"/> 变化才换对象 —— 那是"模式换了"，不是"用旧了"。
/// 换对象时旧对象<b>直接断开引用</b>。
/// </para>
///
/// <para>
/// ⚠️ <b><see cref="Dispose"/> 只是断开引用，不是释放原生资源</b>：
/// WinRT 的投影对象<b>没有实现 <c>IDisposable</c></b>（CsWinRT 用终结器回收 COM 引用），
/// 所以这里没有"必须显式释放的非托管缓冲"这回事 —— 与 WinForms 的
/// <c>CommonDialog</c>（真有 <c>OPENFILENAME</c> 缓冲、必须显式 <c>Dispose</c>）不同。
/// 写成 <c>IDisposable</c> 是为了与其余桥的持有物<b>形态一致</b>
/// （<c>PlatformView</c> 的释放动作签名要求一个 <c>Action</c>）。
/// </para>
/// </summary>
public sealed class FileDialogPlatform : IDisposable
{
    // 当前原生对象"应当是哪个类"的依据。它不等于虚拟视图的 Mode ——
    // 后者归 Core 所有，本类型只记"我手上这个对象是按哪个模式建的"。
    private FileDialogMode _mode = FileDialogMode.Open;

    private object? _native;
    private bool _disposed;

    /// <summary>
    /// 选择器创建失败的记忆位。
    ///
    /// <para>
    /// <b>为什么会失败</b>：WinRT 的三个 picker 都要求进程有 <b>package identity</b>。
    /// 以 unpackaged 方式运行的 WinUI 3 应用（直接跑 exe，不经 MSIX 部署）没有 identity，
    /// <c>new FileOpenPicker()</c> 当场抛 <c>COMException 0x80070490</c>（Element not found）——
    /// 报文同样不指向真正原因。此时"起不来"是平台事实，不是本桥的 bug。
    /// </para>
    ///
    /// <para>
    /// <b>为什么必须记下来</b>：<see cref="Native"/> 是懒创建，而懒创建的触发点是
    /// <b>构造期的第一条属性映射</b>（示例页在构造函数里配过滤器就会走到）——
    /// 如果失败后不记，下一个映射又会在 <c>??=</c> 上重试一次，把同一颗雷反复引爆。
    /// 记下之后，后续映射全部看到 <c>null</c>、如实落空（映射都是 switch 不命中即跳过），
    /// 呈现侧的契约出口是"native 为 null → <c>ShowAsync</c> 返回 null（这次起不来）"——
    /// 正是契约设计好的那条路，而不是"启动序列当场炸掉"。
    /// </para>
    /// </summary>
    private bool _creationFailed;

    /// <summary>
    /// 当前模式对应的选择器。<b>首次访问时按 <see cref="_mode"/> 创建</b>。
    ///
    /// <para>
    /// <b>为什么是懒创建而不是在构造函数里建</b>：<c>new FileOpenPicker()</c> 在
    /// <c>Mode</c> 属性映射跑之前就执行的话，一个 <c>Mode = Save</c> 的虚拟视图会先白建一个
    /// <c>FileOpenPicker</c> 再立刻换掉。懒创建把这件事收敛成"总是先有 Mode，后有对象"，
    /// 于是"配置属性 → 映射到原生对象"的链路一次成型，没有中间的废对象。
    /// （这与 WinForms 桥同一处置，理由也同一份。）
    /// </para>
    ///
    /// <para>
    /// <b>创建抛异常时返回 <c>null</c> 而不是让异常冒出去</b>（见 <see cref="_creationFailed"/>）：
    /// 这个属性的读点在属性映射里，映射的触发点是<b>构造期</b>的配置赋值 ——
    /// 让异常从这里冒出去，一个"平台起不来对话框"就会把<b>整个窗口的构造</b>
    /// 连同应用启动序列一起炸掉（实机：unpackaged Sample.WinUI 卡死在无界面状态）。
    /// 契约里"起不来"有自己的出路（呈现返回 null），不需要借道异常。
    /// </para>
    ///
    /// <para>已 <see cref="Dispose"/> 后返回 <c>null</c> —— 断开之后拿到 null 是正常的，不是故障。</para>
    /// </summary>
    public object? Native
    {
        get
        {
            if (_disposed || _creationFailed) return null;
            if (_native is null)
            {
                try
                {
                    _native = Create(_mode);
                }
                catch (Exception)
                {
                    // 无 package identity（unpackaged 直跑）、无交互式桌面等平台事实。
                    // 记住失败：既不让本属性反复重试，也让后续所有映射拿到 null 如实落空。
                    _creationFailed = true;
                }
            }
            return _native;
        }
    }

    /// <summary>
    /// 把原生对象对齐到 <paramref name="mode"/>。
    /// <b>返回 <c>true</c> 表示"换了对象"，调用方必须把全部配置属性重放一遍</b> ——
    /// 旧对象上写过的值不会自己搬到新对象上，而属性映射只在属性<b>变化</b>时才跑。
    /// </summary>
    /// <param name="mode">虚拟视图当前的模式。</param>
    public bool AlignTo(FileDialogMode mode)
    {
        if (_disposed) return false;

        // 还没建过对象：改个记账值就够了，没有旧对象需要重放（返回 false 是准确的 ——
        // "换了对象"这件事没有发生）。之前创建失败过的也要清掉记忆位 ——
        // 新模式对应的是另一个类，给它一次自己的创建机会。
        if (_native is null)
        {
            _mode = mode;
            _creationFailed = false;
            return false;
        }

        if (_mode == mode) return false;

        _mode = mode;
        _native = null;
        _creationFailed = false;
        return true;
    }

    /// <summary>
    /// 断开当前选择器的引用（幂等）。由 <c>PlatformView&lt;FileDialogPlatform&gt;</c> 的
    /// 释放动作在 <c>DisconnectHandler</c> 时调用。
    ///
    /// <para>⚠️ 这里<b>没有</b>"释放非托管缓冲"这回事 —— 理由见类型注释。</para>
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _native = null;
    }

    /// <summary>
    /// 按模式建选择器。这是"一个契约接口 ↔ 三个原生类"的<b>唯一</b>映射点。
    /// </summary>
    private static object Create(FileDialogMode mode) => mode switch
    {
        FileDialogMode.SelectFolder => new FolderPicker(),
        FileDialogMode.Save => new FileSavePicker(),
        // 默认落到 Open：枚举将来若加了值，"没覆盖到"也不该变成崩溃
        // （契约接口一律绝不抛，这里按"不给就当作打开"降级）。
        _ => new FileOpenPicker(),
    };
}
