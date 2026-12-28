using Android.Content;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 桥的平台元素：<b>持有"当前模式对应的那个 <c>Intent</c>"，并在模式切换时换掉它</b>。
///
/// <para>
/// <b>为什么需要这个持有物</b>：三个形态对应三个<b>不同的 action</b>
/// （<c>ACTION_OPEN_DOCUMENT</c> / <c>ACTION_OPEN_DOCUMENT_TREE</c> / <c>ACTION_CREATE_DOCUMENT</c>），
/// 而 action 是 <c>Intent</c> 的<b>构造期输入</b>（<c>SetAction</c> 虽然存在，但那是在改写一个
/// 已经按别的意图建好的对象，遗留的 extras 会让结果难以解释）。
/// 更关键的是 <see cref="PlatformView{T}"/> <b>换不掉</b>（<c>ViewHandler.PlatformView</c>
/// 的 setter 是 <c>private protected</c>），所以"能装下三个形态"必须由本类型承担
/// —— 与 WinForms / WinUI 两桥同因。
/// </para>
///
/// <para>
/// <b>它是什么东西的"平台元素"</b>：Android 上"文件对话框"不是一个窗口对象，而是
/// <b>交给系统的另一个应用（DocumentsUI）的一个 Intent</b>。
/// 所以本桥的"原生对象"就是一个 <c>Intent</c> —— 这句话不是比方，是平台事实。
/// </para>
///
/// <para>
/// ⚠️ <b><see cref="Dispose"/> 只断开引用</b>：<c>Intent</c> 是托管在 Java 堆上的对象，
/// 它持有的只是几个 action / extras 字符串，没有需要显式释放的原生缓冲
/// （<c>Dispose</c> 会走 <c>Java.Lang.Object</c> 的引用释放，那是既有约定）。
/// </para>
/// </summary>
public sealed class FileDialogPlatform : IDisposable
{
    // 当前 Intent 是按哪个模式建的。它不等于虚拟视图的 Mode ——
    // 后者归 Core 所有，本类型只记"我手上这个对象是按哪个模式建的"。
    private FileDialogMode _mode = FileDialogMode.Open;

    private Intent? _native;
    private bool _disposed;

    /// <summary>
    /// 当前模式对应的 <c>Intent</c>。<b>首次访问时按 <see cref="_mode"/> 创建</b>。
    ///
    /// <para>
    /// <b>为什么是懒创建而不是在构造函数里建</b>：这样"总是先有 Mode，后有对象"，
    /// 一个 <c>Mode = Save</c> 的虚拟视图不会先白建一个 <c>ACTION_OPEN_DOCUMENT</c> 再换掉。
    /// （与 WinForms / WinUI 同一处置，理由也同一份。）
    /// </para>
    ///
    /// <para>已 <see cref="Dispose"/> 后返回 <c>null</c> —— 断开之后拿到 null 是正常的，不是故障。</para>
    /// </summary>
    public Intent? Native => _disposed ? null : (_native ??= Create(_mode));

    /// <summary>
    /// 把原生对象对齐到 <paramref name="mode"/>。
    /// <b>返回 <c>true</c> 表示"换了对象"，调用方必须把全部配置属性重放一遍</b> ——
    /// 旧对象上写过的值不会自己搬到新对象上，而属性映射只在属性<b>变化</b>时才跑。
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

    /// <summary>断开当前 <c>Intent</c> 的引用（幂等）。由 <c>PlatformView</c> 的释放动作调用。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _native?.Dispose();
        _native = null;
    }

    /// <summary>
    /// 按模式建 <c>Intent</c>。这是"一个契约接口 ↔ 三个系统 action"的唯一映射点。
    ///
    /// <para>
    /// 这里只定 <b>action</b>，不写任何 extras —— 那些全部由属性映射负责
    /// （模式切换时会被重放一遍，见 <c>FileDialogHandler.KeysReplayedOnModeSwitch</c>）。
    /// </para>
    /// </summary>
    private static Intent Create(FileDialogMode mode) => mode switch
    {
        // 选目录：SAF 的"选一棵树"入口，返回一个 tree Uri（本来就是目录）。
        FileDialogMode.SelectFolder => new Intent(Intent.ActionOpenDocumentTree),

        // 保存：让用户在系统界面里<b>新建</b>一个文档，provider 会把空文档建出来再把 Uri 交回来。
        FileDialogMode.Save => new Intent(Intent.ActionCreateDocument),

        // 默认落到"打开文档"。枚举将来若加了值，"没覆盖到"也不该变成崩溃
        // （契约接口一律绝不抛，这里按"不给就当作打开"降级）。
        _ => new Intent(Intent.ActionOpenDocument),
    };
}
