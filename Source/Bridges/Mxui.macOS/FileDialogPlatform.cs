using AppKit;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// macOS 桥的平台元素：<b>持有"当前模式对应的那个面板"，并在模式切换时换掉它</b>。
///
/// <para>
/// <b>为什么需要这个持有物</b>：三个形态里有两个共用一个类、一个另起一类 ——
/// </para>
/// <list type="table">
/// <item><term>Open / SelectFolder</term><description>都用 <c>NSOpenPanel</c>，
/// 差别只在 <c>CanChooseFiles</c> / <c>CanChooseDirectories</c> 两个开关上。</description></item>
/// <item><term>Save</term><description>用 <c>NSSavePanel</c>（<c>NSOpenPanel</c> 的下游才对 ——
/// 继承方向是 <c>NSOpenPanel : NSSavePanel</c>，所以反过来是拿不到的）。</description></item>
/// </list>
///
/// <para>
/// 而 <see cref="PlatformView{T}"/> <b>换不掉</b>（<c>ViewHandler.PlatformView</c> 的 setter 是
/// <c>private protected</c>），所以"能装下三个形态"必须由本类型承担 ——
/// 与 WinForms / WinUI / Android 三桥同因。
/// </para>
///
/// <para>
/// ★ <b>为什么 Open ↔ SelectFolder 之间也要换对象（哪怕类是一样的）</b>：
/// 那两个开关是<b>写在原生对象上的状态</b>，而属性映射只在属性<b>变化</b>时才跑。
/// 若"换了模式但留着同一个对象"，那两个开关就停在<u>上一个形态</u>的值上 ——
/// 于是"选了文件夹却只能选文件"这类半死状态就出现了。
/// 本桥的选择是<b>模式一变就整只重建</b>，让"换对象 ⇒ 重放全部配置"这条既有规则原样成立
/// （重放键清单见 <c>FileDialogHandler.KeysReplayedOnModeSwitch</c>），
/// 而不是去发明第二种"只重放一部分"的机制。
/// </para>
///
/// <para>
/// ⚠️ <b><see cref="Dispose"/> 会释放当前面板</b>：<c>NSSavePanel</c> 是 <c>NSWindow</c> 的下游
/// （<c>NSSavePanel : NSPanel : NSWindow : NSResponder : NSObject</c>），
/// 持有它就会持有它引用的原生窗口资源，所以要显式 <c>Dispose</c>
/// —— 与 <c>WindowHandler</c> 对 <c>NSWindow</c> 的处置一致。
/// </para>
/// </summary>
public sealed class FileDialogPlatform : IDisposable
{
    // 当前面板是按哪个模式建的。它不等于虚拟视图的 Mode ——
    // 后者归 Core 所有，本类型只记"我手上这个对象是按哪个模式建的"。
    private FileDialogMode _mode = FileDialogMode.Open;

    private NSSavePanel? _native;
    private bool _disposed;

    /// <summary>
    /// 当前模式对应的面板。<b>首次访问时按 <see cref="_mode"/> 创建</b>。
    ///
    /// <para>
    /// <b>为什么是懒创建而不是在构造函数里建</b>：这样"总是先有 Mode，后有对象"，
    /// 一个 <c>Mode = Save</c> 的虚拟视图不会先白建一个 <c>NSOpenPanel</c> 再换掉。
    /// （与 WinForms / WinUI / Android 同一处置，理由也同一份。）
    /// </para>
    ///
    /// <para>已 <see cref="Dispose"/> 后返回 <c>null</c> —— 断开之后拿到 null 是正常的，不是故障。</para>
    /// </summary>
    public NSSavePanel? Native => _disposed ? null : (_native ??= Create(_mode));

    /// <summary>
    /// 把原生对象对齐到 <paramref name="mode"/>。
    /// <b>返回 <c>true</c> 表示"换了对象"，调用方必须把全部配置属性重放一遍</b> ——
    /// 旧对象上写过的值不会自己搬到新对象上，而属性映射只在属性<b>变化</b>时才跑。
    ///
    /// <para>三个形态之间<b>两两都要换</b>（连 Open ↔ SelectFolder 也是），理由见类注释。</para>
    /// </summary>
    public bool AlignTo(FileDialogMode mode)
    {
        if (_disposed) return false;

        // 还没建过对象：改个记账值就够了，没有旧对象需要重放。
        if (_native is null)
        {
            _mode = mode;
            return false;
        }

        if (_mode == mode) return false;

        _mode = mode;
        _native.Dispose();
        _native = null;
        return true;
    }

    /// <summary>
    /// 强制重建原生面板（幂等）。
    ///
    /// <para>
    /// <b>为什么需要</b>：同一个 <c>NSSavePanel</c> 实例做 sheet 时，
    /// 第一次 <c>BeginSheet</c> 完成后，面板可能仍附着于宿主窗口；
    /// 第二次在同一实例上调用 <c>BeginSheet</c> 会<b>静默失败</b>
    /// （回调永不触发，调用方的 TCS 永远不完成）。
    /// 所以每次呈现前都把旧面板扔掉、重新创建一个干净的实例。
    /// </para>
    ///
    /// <para>
    /// <b>配置不丢</b>：配置存在 <c>IFileDialog</c> 上，不在面板上。
    /// 调用方拿到 <c>true</c> 后重放全部映射键即可恢复配置。
    /// 与 <see cref="AlignTo"/> 返回 true 时的处置完全相同。
    /// </para>
    ///
    /// <para>
    /// <b>返回值</b>：<c>true</c> 表示换了对象（调用方需重放配置）；
    /// <c>false</c> 表示本来就没有旧对象（无需重放）。
    /// </para>
    /// </summary>
    public bool ResetForReuse()
    {
        if (_disposed) return false;
        if (_native is null) return false;

        _native.Dispose();
        _native = null;
        return true;
    }

    /// <summary>释放当前面板（幂等）。由 <c>PlatformView</c> 的释放动作调用。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _native?.Dispose();
        _native = null;
    }

    /// <summary>
    /// 按模式建面板。这是"一个契约接口 ↔ 两套原生类"的唯一映射点，
    /// 也是<b>形态特有开关</b>（<c>CanChooseFiles</c> / <c>CanChooseDirectories</c>）
    /// 唯一的落地点 —— 它们只在 <c>NSOpenPanel</c> 上存在，
    /// 所以不能由属性映射统一写（那要求三种模式都有这个成员）。
    ///
    /// <para>
    /// 这里只写**形态固有**的东西，不碰任何来自契约的配置项 ——
    /// 那些全部由属性映射负责，模式切换时会被重放一遍。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>用 <c>OpenPanel</c> / <c>SavePanel</c> 这两个工厂，而不是 <c>new</c></b>：
    /// 绑定里 <c>NSOpenPanel()</c> / <c>NSSavePanel()</c> 这两个构造函数被标成
    /// <b>自 macOS 10.15 起过时</b>（<c>[实测]</c>，报文是
    /// "All open panels now run out-of-process, use 'OpenPanel' method instead"）
    /// —— 也就是"面板改成进程外绘制"之后官方指定的入口。
    /// 两个工厂各自<b>返回一个新的面板对象</b>（不是共享实例），所以与"每次换对象"的用法相容。
    /// </para>
    /// </summary>
    private static NSSavePanel Create(FileDialogMode mode) => mode switch
    {
        // 选目录：还是那个 NSOpenPanel，"能不能选"的两个开关翻转过来。
        FileDialogMode.SelectFolder => Configure(NSOpenPanel.OpenPanel, canChooseFiles: false, canChooseDirectories: true),

        // 保存：换类。NSSavePanel 上根本没有 CanChooseFiles 这类成员 —— 它的语义就是"选一个落点"。
        FileDialogMode.Save => NSSavePanel.SavePanel,

        // 默认落到"打开文件"。枚举将来若加了值，"没覆盖到"也不该变成崩溃。
        _ => Configure(NSOpenPanel.OpenPanel, canChooseFiles: true, canChooseDirectories: false),
    };

    /// <summary>把"能不能选文件 / 能不能选目录"这两个开关一次写完（它们只在打开面板上有）。</summary>
    private static NSOpenPanel Configure(NSOpenPanel panel, bool canChooseFiles, bool canChooseDirectories)
    {
        panel.CanChooseFiles = canChooseFiles;
        panel.CanChooseDirectories = canChooseDirectories;
        return panel;
    }
}
