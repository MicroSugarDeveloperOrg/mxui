namespace MicroSugar.Mxui;

/// <summary>
/// 对话框的建议起始位置，用<b>抽象位置</b>而不是路径表达。
///
/// <para>
/// <b>为什么需要它（而不是只用 <see cref="IFileDialog.InitialDirectory"/>）</b>：
/// 三个平台的对话框<b>给不了任意路径</b> ——
/// WinUI 的 <c>PickerLocationId</c> 只有一组具名枚举；
/// Android 的 <c>DocumentsContract.ExtraInitialUri</c> 只是一条<b>建议</b>，provider 可以忽略；
/// Wasm 干脆没有初始目录这个概念。
/// 而"我想让用户从下载目录开始"这个意图在八平台上都成立，所以它必须有自己的表达。
/// </para>
///
/// <para>
/// <b>取值集合怎么定的</b>：对齐 WinUI 的 <c>PickerLocationId</c>（它是八平台里
/// 表意最全的一套），再取八平台都能表达的子集 ——
/// <c>DocumentsLibrary</c> / <c>Desktop</c> / <c>Downloads</c> / <c>PicturesLibrary</c> /
/// <c>MusicLibrary</c> / <c>VideosLibrary</c> / <c>ComputerFolder</c> / <c>Unspecified</c>。
/// 刻意<b>不含</b> <c>HomeGroup</c>（无跨平台对应，且已过时）
/// 与 <c>Objects3D</c>（只有 WinUI 有，其余七平台表达不了）。
/// 即 <c>PickerLocationId</c> 的 10 档里取了 8 档（<c>[实测]</c>）。
/// </para>
///
/// <para>
/// <b>实现要求</b>：桥认不出某一档时<b>静默退回自己的默认位置</b>，绝不抛异常 ——
/// 起点是纯建议，让它把一个属性赋值变成崩溃是不可接受的
/// （与 <see cref="IBackgroundSetter.SetBackground"/> 同一硬约束）。
/// </para>
/// </summary>
public enum FilePickerLocation
{
    /// <summary>不给建议，由平台自己决定（通常是上次位置或用户主目录）。</summary>
    Unspecified,

    /// <summary>文档库 / Documents。</summary>
    Documents,

    /// <summary>桌面 / Desktop。</summary>
    Desktop,

    /// <summary>下载 / Downloads。</summary>
    Downloads,

    /// <summary>图片库 / Pictures。</summary>
    Pictures,

    /// <summary>音乐库 / Music。</summary>
    Music,

    /// <summary>视频库 / Videos。</summary>
    Videos,

    /// <summary>本机 / 计算机根（枚举驱动器或卷的入口）。</summary>
    Computer,
}
