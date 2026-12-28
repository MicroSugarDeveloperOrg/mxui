using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// Wasm 桥的平台元素：<b>持有当前那个隐藏的 <c>&lt;input type="file"&gt;</c> 元素，
/// 并在每次呈现之前把它换成新的</b>。
///
/// <para>
/// <b>为什么需要这个持有物</b>（第三种理由，与前两种都不同）：
/// ① WinForms 是"契约接口 ↔ 多个原生类"；② GTK3 是"某些输入只能构造期给"；
/// 而这里是 —— <b>原生对象本身有寿命，且这个寿命与"一次呈现"一样长</b>：
/// </para>
///
/// <para>
/// ★ <c>&lt;input type="file"&gt;</c> <b>每次选取之后必须重建</b>：同一个元素再点一次
/// 不会触发 <c>change</c>（浏览器记住的"上次选的就是这个文件"不再构成变化），
/// 于是第二次呈现会<b>静默地永远等不到结果</b>。而 <c>PlatformView&lt;T&gt;</c> 建好之后
/// 换不掉（<c>ViewHandler.PlatformView</c> 的 setter 是 <c>private protected</c>），
/// 所以"能装下一个会被换掉的原生对象"必须由本类型承担。
/// </para>
///
/// <para>
/// <b>于是本桥的策略是"每次呈现前一律重建"</b>，而不是"选取之后才重建"：
/// 前者不需要记任何状态（也就没有"忘了标记已用"这种只在第二次呈现时复现的缺陷），
/// 代价只是多建一个元素。重建把<b>写在元素属性上的配置一并抹掉</b>，
/// 所以调用方必须在重建之后<b>重放全部配置键</b>（见
/// <c>FileDialogHandler.KeysReplayedOnRebuild</c>）。
/// </para>
///
/// <para>
/// <b>元素挂到 <c>document.body</c> 上</b>（<c>display:none</c>）而不是游离在外：
/// Safari 上对游离元素调 <c>click()</c> 不弹出选择器。
/// 它是隐藏的、不参与布局的，与"窗口的内容"互不干扰。
/// </para>
///
/// <para>
/// <b>Save 形态不用元素</b>（返回惰性目标，由 PickedFile.SaveAsync 分块提交后请求下载），
/// 所以那个形态下本持有物只出场"记住建议文件名"这一件事 —— 而那件事同样必须记在
/// <b>平台这一侧</b>：它没有元素可写，但它是<b>呈现时必须读到的输入</b>。
/// </para>
/// </summary>
public sealed class FileDialogPlatform : IDisposable
{
    private JSObject? _input;
    private bool _disposed;

    /// <summary>
    /// 当前那个 <c>&lt;input&gt;</c> 元素。<b>首次访问时创建</b>。
    ///
    /// <para>
    /// 已 <see cref="Dispose"/> 后返回 <c>null</c> —— 断开之后拿到 null 是正常的，不是故障。
    /// </para>
    /// </summary>
    public JSObject? Input => _disposed ? null : (_input ??= DomApiInterop.CreateFileInput());

    /// <summary>
    /// 建议的文件名，供 <see cref="FileDialogMode.Save"/> 的下载路径使用。
    ///
    /// <para>
    /// 它<b>不是写进 DOM 的</b>（Save 形态根本没有元素），而是本持有物自己的一个字段：
    /// 映射把它记下来，呈现时读。之所以不让映射"空转"、呈现时直接去读虚拟视图，
    /// 是为了保持全框架一致的那条形状 —— <b>配置总是先落到平台这一侧，呈现只读平台侧</b>。
    /// </para>
    /// </summary>
    public string? SuggestedName { get; set; }

    /// <summary>
    /// 把当前元素换成一个新的（旧元素从文档里摘掉）。
    ///
    /// <para>
    /// 调用方必须紧接着重放全部配置键 —— 新元素是一片空白，属性不会自己搬过去。
    /// 元素还没建过时本方法也会建一个：这样"重建之后一定有元素可用"是个无条件成立的事实，
    /// 调用方不需要再判一次。
    /// </para>
    /// </summary>
    public void Rebuild()
    {
        if (_disposed) return;

        Detach();
        _input = DomApiInterop.CreateFileInput();
    }

    /// <summary>
    /// 摘掉当前元素（幂等）。<b>不会</b>让已经交出去的 <c>File</c> 读不了 ——
    /// 那些对象由 JS 侧的登记表持有，与元素在不在文档里无关（见 <c>mxui.js</c> 的注释）。
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Detach();
    }

    private void Detach()
    {
        var previous = _input;
        _input = null;
        if (previous is null) return;

        DomApiInterop.RemoveFileInput(previous);
        previous.Dispose();
    }
}
