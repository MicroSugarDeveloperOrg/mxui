using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// WinForms 桥的平台元素：<b>持有"当前模式对应的那个原生对话框"，并在模式切换时换掉它</b>。
///
/// <para>
/// <b>为什么需要这个持有物，而不能直接用 <c>PlatformView&lt;OpenFileDialog&gt;</c></b>
/// （示意写法在 WinForms 上落不了地）：
/// WinForms 的三种模式是<b>三个互不继承的类</b> ——
/// <c>OpenFileDialog</c> / <c>SaveFileDialog</c>（同 inherit <c>FileDialog</c>）
/// 与 <c>FolderBrowserDialog</c>（直接继承 <c>CommonDialog</c>，<b>不是</b> <c>FileDialog</c>）。
/// 而 <see cref="PlatformView{T}"/> 是<b>不可换的</b>（<c>ViewHandler.PlatformView</c> 的 setter
/// 是 <c>private protected</c>，桥根本改不了它）。
/// 于是"能装下三种模式"这件事必须由<b>内容可变的持有物</b>承担 ——
/// 这与 Android 桥用 <c>TrayNotificationPlatform</c> 当平台元素是同一个手法。
/// </para>
///
/// <para>
/// <b>复用策略</b>：原生对象<b>一次创建、反复 <c>ShowDialog</c></b>
/// （WinForms 的 <c>CommonDialog</c> 就是这么设计的）；
/// 只有 <see cref="FileDialogMode"/> 变化才换对象 —— 那是"模式换了"，不是"用旧了"。
/// 换对象时旧对象<b>直接 <c>Dispose</c>，不留着备用</b>：一个虚拟视图同一时刻只对应一个模式，
/// 留着的那个没有去处，而重建它的代价只是一个 <c>new</c>。
/// </para>
/// </summary>
public sealed class FileDialogPlatform : IDisposable
{
    // 当前原生对象"应当是哪个类"的依据。它不等于虚拟视图的 Mode ——
    // 后者归 Core 所有，本类型只记"我手上这个对象是按哪个模式建的"。
    private FileDialogMode _mode = FileDialogMode.Open;

    private CommonDialog? _native;
    private bool _disposed;

    /// <summary>
    /// 当前模式对应的原生对话框。<b>首次访问时按 <see cref="_mode"/> 创建</b>。
    ///
    /// <para>
    /// <b>为什么是懒创建而不是在构造函数里建</b>：<c>new OpenFileDialog()</c> 在
    /// <c>Mode</c> 属性映射跑之前就执行的话，一个 <c>Mode = Save</c> 的虚拟视图会先白建一个
    /// <c>OpenFileDialog</c> 再立刻换掉。懒创建把这件事收敛成"总是先有 Mode，后有对象"，
    /// 于是 那条"配置属性 → 映射到原生对象"的链路一次成型，没有中间的废对象。
    /// </para>
    ///
    /// <para>已 <see cref="Dispose"/> 后返回 <c>null</c> —— 断开之后拿到 null 是正常的，不是故障。</para>
    /// </summary>
    public CommonDialog? Native => _disposed ? null : (_native ??= Create(_mode));

    /// <summary>
    /// 把原生对象对齐到 <paramref name="mode"/>。
    /// <b>返回 <c>true</c> 表示"换了对象"，调用方必须把全部配置属性重放一遍</b> ——
    /// 旧对象上写过的值不会自己搬到新对象上，而属性映射只在属性<b>变化</b>时才跑。
    /// 这正是"WinForms 的三模式是三个类"这条平台事实向上冒泡的地方。
    /// </summary>
    /// <param name="mode">虚拟视图当前的模式。</param>
    public bool AlignTo(FileDialogMode mode)
    {
        if (_disposed) return false;

        // 还没建过对象：改个记账值就够了，没有旧对象需要重放（返回 false 是准确的 ——
        // "换了对象"这件事没有发生）。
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
    /// 释放当前原生对象（幂等）。由 <c>PlatformView&lt;FileDialogPlatform&gt;</c> 的
    /// 释放动作在 <c>DisconnectHandler</c> 时调用。
    ///
    /// <para>
    /// <b>必须显式释放</b>：<c>CommonDialog</c> 继承 <c>Component</c>，它持有
    /// <c>OPENFILENAME</c> 一类非托管缓冲，靠 GC 收尾太晚也不确定。
    /// </para>
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _native?.Dispose();
        _native = null;
    }

    /// <summary>
    /// 按模式建原生对话框。这是"一个契约接口 ↔ 三个原生类"的<b>唯一</b>映射点。
    /// </summary>
    private static CommonDialog Create(FileDialogMode mode) => mode switch
    {
        FileDialogMode.SelectFolder => new FolderBrowserDialog(),
        FileDialogMode.Save => new SaveFileDialog(),
        // 默认落到 Open：枚举将来若加了值，"没覆盖到"也不该变成崩溃
        // （契约接口一律绝不抛，这里按"不给就当作打开"降级）。
        _ => new System.Windows.Forms.OpenFileDialog(),
    };
}
