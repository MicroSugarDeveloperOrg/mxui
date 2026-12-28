using System.IO;
using System.Threading.Tasks;
using System.Threading;

namespace MicroSugar.Mxui;

/// <summary>
/// 用户在文件对话框里选中的一项。
///
/// <para>
/// <b>为什么"路径"不能当最小公约数</b>（这是本类型存在的全部理由）：
/// 八平台选中之后拿到的东西<b>根本不是同一类</b> ——
/// </para>
/// <list type="table">
/// <item><term>真实文件系统路径</term>
/// <description>WinForms / GTK3 / GTK4 / macOS（security-scoped）</description></item>
/// <item><term>可能为空字符串的路径</term>
/// <description>WinUI 的 <c>StorageFile.Path</c></description></item>
/// <item><term>不是路径</term>
/// <description>Android 的 <c>content://</c> URI</description></item>
/// <item><term>永远没有路径</term>
/// <description>Wasm 的 <c>File</c> 对象</description></item>
/// </list>
///
/// <para>
/// 所以契约必须<b>能表达"拿不到路径"</b>，同时给一条<b>八平台都通</b>的取内容通道 ——
/// 那就是 <see cref="OpenReadAsync"/>。
/// </para>
/// </summary>
public sealed class PickedFile
{
    private readonly Func<Task<Stream?>> _openRead;
    private readonly Func<Stream, CancellationToken, Task<PickedFileSaveStatus>>? _save;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    public PickedFileStorageAccess? StorageAccess { get; }

    /// <param name="path">
    /// 真实路径，拿不到时传 <c>null</c>。语义见 <see cref="Path"/>。
    /// </param>
    /// <param name="name">文件名（不含目录），见 <see cref="Name"/>。</param>
    /// <param name="size">字节数，拿不到时传 <c>null</c>。语义见 <see cref="Size"/>。</param>
    /// <param name="contentType">
    /// 平台给出的内容类型，给不出时传 <c>null</c>。语义见 <see cref="ContentType"/>。
    /// </param>
    /// <param name="openReadAsync">
    /// 打开只读流的实现，见 <see cref="OpenReadAsync"/>。
    /// <b>可能被调用多次</b>（每次都必须返回一条新流），所以这里收的是工厂而不是流本身。
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="name"/> 或 <paramref name="openReadAsync"/> 为 <c>null</c>。
    /// </exception>
    public PickedFile(
        string? path,
        string name,
        long? size,
        string? contentType,
        Func<Task<Stream?>> openReadAsync)
        : this(path, name, size, contentType, openReadAsync, null)
    {
    }

    /// <summary>
    /// 创建具有可选保存授权的结果。不得仅凭 Path 推断权限；Save 模式的桥显式提供提交委托。
    /// 委托从 source 的当前位置读取，不释放 source；成功必须在输出流关闭/提交之后报告。
    /// </summary>
    public PickedFile(
        string? path, string name, long? size, string? contentType,
        Func<Task<Stream?>> openReadAsync,
        Func<Stream, CancellationToken, Task<PickedFileSaveStatus>>? saveAsync)
        : this(path, name, size, contentType, openReadAsync, saveAsync, null) { }

    public PickedFile(
        string? path, string name, long? size, string? contentType,
        Func<Task<Stream?>> openReadAsync,
        Func<Stream, CancellationToken, Task<PickedFileSaveStatus>>? saveAsync,
        PickedFileStorageAccess? storageAccess)
    {
        Path = path;
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Size = size;
        ContentType = contentType;
        _openRead = openReadAsync ?? throw new ArgumentNullException(nameof(openReadAsync));
        _save = saveAsync;
        StorageAccess = storageAccess;
    }

    /// <summary>
    /// 真实路径。<b>可能为 <c>null</c></b>。
    ///
    /// <para>
    /// <b>语义随平台不同，不要假设它能被 <c>File.Open</c> 打开</b>：
    /// </para>
    /// <list type="bullet">
    /// <item>Wasm：<b>恒为 <c>null</c></b>（浏览器不给路径）。</item>
    /// <item>Android：恒为 <c>content://</c> 形式，<b>不是文件系统路径</b>。</item>
    /// <item>WinUI：<c>StorageFile.Path</c> 可能为空字符串 —— 那种情况桥会收敛成 <c>null</c>。</item>
    /// <item>其余五个平台：正常的文件系统路径。</item>
    /// </list>
    ///
    /// <para>
    /// 它只适合做<b>展示、记录、拼参数</b>。要读内容一律走 <see cref="OpenReadAsync"/>。
    /// </para>
    /// </summary>
    public string? Path { get; }

    /// <summary>
    /// 文件名（不含目录）。<b>八平台都能给</b>（Wasm 取 <c>File.name</c>）。
    ///
    /// <para>
    /// <b>为什么和 <see cref="Path"/> 分开</b>：Android 与 Wasm 没有路径但有文件名。
    /// 应用要做"显示用户选了什么"时，不该被迫去解析一条 URI 或处理 <c>null</c>。
    /// </para>
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// 字节数。<b>可能为 <c>null</c></b>，而 <c>null</c> 的含义是"这个值不可用"。
    ///
    /// <para>
    /// <b>什么时候拿不到</b>：
    /// </para>
    /// <list type="bullet">
    /// <item><b>选中的是目录</b>（<see cref="FileDialogMode.SelectFolder"/>）——
    /// 目录没有"文件字节数"这个概念。各平台在这个位置给的东西并不一致
    /// （实测：GLib 给目录项自身的大小、有的平台给 <c>0</c>），
    /// 那些都不是调用方要的数，所以统一收敛成 <c>null</c>。</item>
    /// <item><b>Save 模式下目标还不存在</b>（新建文件，这正是常见情形）。</item>
    /// <item><b>平台不提供</b>：WinForms 的 shell 对话框只回路径，本桥不做额外查询。</item>
    /// <item>根本没有路径可取（Wasm 恒无路径；Android 给的是 <c>content://</c>）。</item>
    /// </list>
    ///
    /// <para>
    /// <b>它是"选中那一刻的快照"，不是内容长度</b>：文件随时可能被改动。
    /// 要按长度读，以 <see cref="OpenReadAsync"/> 返回的流为准 ——
    /// <b>不要</b>拿这个值去预分配缓冲。
    /// </para>
    /// </summary>
    public long? Size { get; }

    /// <summary>
    /// 内容类型（MIME 形式，如 <c>image/png</c>）。<b>可能为 <c>null</c></b>。
    ///
    /// <para>
    /// <b>它是平台给出的答案，不是由扩展名推出来的。</b>
    /// 本框架不维护"扩展名 → MIME"的镜像表 ——
    /// 与 <c>FileTypeFilter.FromExtensions</c> 那段同一理由：那必然是一份会过期的知识。
    /// 于是同一个文件在不同平台上可能得到不同结果，甚至一边有一边没有：
    /// </para>
    /// <list type="bullet">
    /// <item>Android：<c>ContentResolver</c> 的平台原生值；Wasm：<c>File.type</c>。</item>
    /// <item>WinUI / macOS / iOS：<c>StorageFile</c> / <c>NSUrl</c> 的资源值。</item>
    /// <item>GTK3 / GTK4：取 GLib 的内容类型，再换算成 MIME。
    ///   ⚠️ Linux 上 GLib 的内容类型<b>本来就是</b> MIME，Windows 上则是
    ///   <c>.png</c> 这类 GLib 自己的词汇 —— 两桥都按各自绑定做了那一次换算。</item>
    /// <item>WinForms：<b>恒为 <c>null</c></b>（shell 对话框只回路径，没有内容类型可给）。
    ///   这是"如实无落地位"，不是漏实现。</item>
    /// </list>
    ///
    /// <para>
    /// <b>目录</b>（<see cref="FileDialogMode.SelectFolder"/>）一律 <c>null</c>：
    /// 连"这是个目录"都没有统一的词（GLib 给 <c>inode/directory</c>，Windows 给不出），
    /// 与其让调用方见到两套词汇，不如如实给 <c>null</c>。
    /// </para>
    /// </summary>
    public string? ContentType { get; }

    /// <summary>
    /// 打开只读流。<b>这是八平台唯一都通的取内容方式。</b>
    ///
    /// <para>
    /// <b>契约：绝不抛</b> —— 打不开时返回 <c>null</c>
    /// （同 <see cref="IBackgroundSetter"/> 的硬约束）。返回的 <c>Task</c>
    /// <b>不得</b>以异常收场（faulted）。
    /// </para>
    /// <para>
    /// <b>为什么是"方法"而不是"属性"</b>：它不是一次取值。
    /// 各平台都要为这条流做真实的准备工作（打开文件 / 走 ContentResolver /
    /// 从浏览器 <c>Blob</c> 里取），而且<b>可以重复打开</b> ——
    /// 调用方读完第一条流后想再读一遍是合理需求，所以每次调用都必须返回一条<b>新流</b>，
    /// 由调用方各自 <c>Dispose</c>。
    /// </para>
    ///
    /// <para>
    /// <b>Apple 平台的 security-scoped 资源由本方法内部配对，不由调用方管</b>。理由：
    /// <c>StartAccessingSecurityScopedResource</c> / <c>StopAccessing...</c>
    /// 必须成对，而 <see cref="PickedFile"/> 是一个普通对象、<b>没有 <c>IDisposable</c></b> ——
    /// "等它被释放时再 Stop"是一条<b>没有触发点</b>的约定，靠 GC 更是不可接受
    /// （安全作用域的配额是有限的，泄漏会耗尽）。
    /// 所以配对就在本方法内部完成：进入时 Start、返回的流被 <c>Dispose</c> 时 Stop。
    /// 这条约定同时解释了为什么"重复调用"必须是安全的 ——
    /// 每次调用各自配对，互不影响。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>一个尚未定论的桥内实现细节（<c>[待验]</c>）</b>：Wasm 的 <c>File</c> 对象来自
    /// <c>&lt;input type="file"&gt;</c>，而该元素<b>每次选取后必须重建</b>。
    /// 把旧元素从 DOM 上摘掉之后，它交出的 <c>File</c>/<c>Blob</c> 是否仍可读，
    /// 需要实测。在结论出来之前，Wasm 桥必须保证返回的流<b>独立于 input 元素的 DOM 生命周期</b>。
    /// </para>
    /// </summary>
    public Task<Stream?> OpenReadAsync() => _openRead();

    /// <summary>是否提供保存通道；不是“权限永不失效”或“保存必定成功”的保证。</summary>
    public bool CanSave => _save is not null;

    /// <summary>
    /// 将 source 从当前位置到结尾的内容替换到选中的目标；不重置或释放调用方的流。
    /// 同一对象的提交串行执行。失败/取消以结果报告，不产生 faulted Task。
    /// 预取消不打开目标；开始写入后的失败/取消可能留下部分内容（不承诺原子替换或回滚）。
    /// 浏览器仅报告 DownloadRequested，不能确认用户是否最终保存到磁盘。
    /// </summary>
    public async Task<PickedFileSaveResult> SaveAsync(Stream source, CancellationToken cancellationToken = default)
        => await SaveCoreAsync(source, cancellationToken, false);
    /// <summary>No silent non-atomic fallback; the old file is preserved on pre-commit cancellation/failure.</summary>
    public async Task<PickedFileSaveResult> SaveAtomicallyAsync(Stream source, CancellationToken cancellationToken = default)
        => await SaveCoreAsync(source, cancellationToken, true);
    private async Task<PickedFileSaveResult> SaveCoreAsync(Stream source, CancellationToken cancellationToken, bool atomic)
    {
        if (atomic ? StorageAccess?.CanSaveAtomically != true : _save is null) return new(PickedFileSaveStatus.Unsupported);
        var entered = false;
        try
        {
            if (source is null) throw new ArgumentNullException(nameof(source));
            if (!source.CanRead) throw new ArgumentException("Source must be readable.", nameof(source));
            await _saveGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            entered = true;
            cancellationToken.ThrowIfCancellationRequested();
            var status = await (atomic ? StorageAccess!.SaveAtomicallyAsync(source, cancellationToken) : _save!(source, cancellationToken)).ConfigureAwait(false);
            if (!Enum.IsDefined(typeof(PickedFileSaveStatus), status))
                throw new InvalidOperationException("The save provider returned an invalid status.");
            return new(status);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(PickedFileSaveStatus.Canceled);
        }
        catch (Exception error)
        {
            return new(PickedFileSaveStatus.Failed, error);
        }
        finally
        {
            if (entered) _saveGate.Release();
        }
    }
}
