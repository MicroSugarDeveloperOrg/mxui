namespace MicroSugar.Mxui;

/// <summary>
/// 一块显示器（= 物理输出设备）的<b>快照</b>。
///
/// <para>
/// <b>这个类型只有一面：值对象</b>。它描述"某一块屏长什么样"，本身<b>不提供任何查询能力</b> ——
/// "这台机器有哪几块屏"是<b>操作系统自身的事实</b>，由平台桥接层实现
/// <see cref="IDisplayProvider"/>，挂在应用上：
/// <c>MxuiApplication.SharedApplication.Displays.GetAllDisplays()</c>。
/// 与窗口有关的只有"<b>这个窗口</b>在哪块屏上"，那在 <see cref="IWindow.GetCurrentDisplay"/> 上。
/// </para>
///
/// <para>
/// <b>为什么要这么切</b>：早先这一族 API 做成过 <c>Display</c> 上的静态成员
/// （<c>Display.GetAllDisplays()</c> / <c>Display.FromPoint()</c> / <c>Display.Changed</c>），
/// 但那与 <see cref="IDisplayProvider"/> 是<b>同一件事的两套表达</b>：
/// 静态面需要自己的静态锁、静态事件、以及一个 <c>AttachProvider</c> 才能把平台接进来，
/// 而平台明明已经通过接口接进来了。现在只剩接口这一条路：<c>Display</c> 是值、
/// <see cref="IDisplayProvider"/> 是服务、<c>Displays</c> 是它在应用上的挂载点。
/// </para>
///
/// <para>
/// <b>单位：全部是逻辑像素</b>（与 Core 的坐标约定一致，见 <see cref="Rect"/>）。
/// 各平台原生单位不同，桥接层必须在这里就换算完 —— 这是这个类型唯一的"必须做对"的事：
/// <list type="bullet">
/// <item>WinForms <c>Screen.Bounds</c> / WinUI <c>DisplayArea</c> / Android <c>GetRealSize</c>
/// → <b>物理像素，要除以该屏自己的密度</b>。注意 <c>Screen</c> 不提供 DPI，
/// 要用 <c>MonitorFromPoint</c> + <c>GetDpiForMonitor</c> 另取（见各桥的 <c>Displays</c> 类）。</item>
/// <item>Wasm <c>screen.*</c>（CSS px）/ iOS <c>UIScreen.Bounds</c> / macOS <c>NSScreen.Frame</c>
/// （都是 points）→ <b>原生即逻辑，免换算</b>。</item>
/// <item>GTK3 / GTK4 的 <c>GdkMonitor</c> 几何是 "application pixels, not device pixels"
/// （GDK 文档原文）—— <b>既不是逻辑也不是物理，必须按 GTK 那层
/// <c>osScale / gtkScale</c> 修正</b>，否则报出来的数字会偏。</item>
/// </list>
/// 物理尺寸需要的话由 <see cref="Density"/> 换算：<c>物理 = 逻辑 × Density</c>。
/// </para>
///
/// <para>
/// <b>坐标系：桌面平台的 <see cref="Bounds"/> 用"虚拟桌面"坐标系</b> —— 原点在主屏左上角，
/// 主屏以外的显示器<b>可以带负坐标</b>（副屏在主屏左侧或上方时就是负的）。这是 Windows 的
/// <c>Screen</c>/<c>DisplayArea</c> 与 macOS <c>NSScreen</c>（翻 Y 之后）共同的口径。
/// 移动端与 Wasm <b>没有</b>虚拟桌面概念（只报得出"这一块屏"），此时原点恒为 <c>(0,0)</c>、
/// 不存在跨屏相对位置 —— 所以"把窗口放到另一块屏上"这类代码在那些平台上本来就不成立。
/// </para>
///
/// <para>
/// <b>原点恒为左上角</b>：macOS 的 <c>NSScreen.Frame</c> 原生是左下角原点，
/// 桥接层负责翻 Y，Core 侧永远按左上角理解，不需要应用感知平台差异。
/// </para>
///
/// <para>
/// ⚠️ <b>跨不同缩放的显示器时，这个逻辑坐标系不是刚性的</b>（不知道这条会写出
/// "在这台机器上对、换台机器就错"的定位代码）。每块屏的逻辑矩形都是"它自己的物理矩形
/// ÷ 它自己的密度"，而各屏密度不同 ⇒ 拼起来的虚拟桌面会<b>重叠或留缝</b>。
/// 举例：1080p@100% 在物理 <c>x=0</c>（逻辑 <c>[0, 1920]</c>），旁边 1600p@150%
/// 在物理 <c>x=1920</c>（逻辑 <c>[1280, 2987]</c>）—— 两者在逻辑 <c>[1280, 1920]</c> 上重叠。
/// </para>
///
/// <para>
/// <b>这不是本框架的缺陷，而是"逻辑坐标"在多屏异缩放下的固有代价</b>：
/// Windows 给 DPI-unaware 进程做的坐标虚拟化、以及各家 UI 框架的虚拟桌面坐标，
/// 都有同一个性质（物理坐标系才是刚性的，但那样就违背了 Core 统一逻辑像素的约定）。
/// 实践结论：<b>只在"窗口自己所在那块屏"的范围里运算总是精确的</b>
/// （居中、最大化、躲任务栏都属于这一类，也是绝大部分需求）；只有"跨屏搬运"才需要
/// 容忍这个偏差 —— 而各平台原生 API 对跨屏本来也有自己的口径。
/// </para>
///
/// <para>
/// <b><see cref="WorkArea"/> 可空是刻意的</b>：<c>null</c> 表示"本平台报不出工作区"，
/// 而不是"整块屏都可用"。两者的区别在有人想在任务栏位置弹菜单时才看得出来 ——
/// 把"不知道"伪装成"全屏可用"会让代码以为躲开了任务栏。需要工作区时用
/// <see cref="EffectiveWorkArea"/>（<c>null</c> 时退化为 <see cref="Bounds"/>）。
/// 已知报不出的：<b>GTK4 非 Windows 后端</b>（GDK 无通用工作区 API；Windows 桥补 Win32 查询）、
/// <b>iOS</b>（"可用区域"叫 SafeArea，它是<b>窗口</b>的属性不是屏的）、
/// <b>Android</b>（要按 <c>WindowInsets</c> 算，同样是窗口的属性）。
/// Wasm 报得出（<c>screen.avail*</c> 正是"整屏减掉 OS 常驻 UI"）；
/// WinForms / WinUI / macOS / GTK3 也报得出。
/// </para>
///
/// <para>
/// <b>快照语义</b>：这些值是<b>构造那一刻</b>的读数，不会自己更新。显示器会变（插拔、
/// 改缩放、调分辨率、任务栏挪位置），要"变了就知道"请订阅
/// <see cref="IDisplayProvider.Changed"/> 然后重新枚举 —— 不要缓存本类型的实例指望它跟着变。
/// </para>
/// </summary>
public sealed class Display
{
    /// <summary>
    /// 平台侧稳定标识（WinForms <c>Screen.DeviceName</c> / WinUI <c>DisplayArea.DisplayId</c> /
    /// GTK 显示器序号或 name / macOS <c>LocalizedName</c> 等）。
    /// <b>只保证"同一块屏在同一个进程生命周期内取出同一个值"</b>，不保证跨平台一致、
    /// 也不保证跨会话稳定 —— 用于比较与去重，不要持久化。
    /// </summary>
    public string Id { get; }

    /// <summary>是否已被平台标记为主显示器；没有通用主屏 API 的后端可全部为 false，
    /// 不把列表第一项冒充原生主屏标记。</summary>
    public bool IsPrimary { get; }

    /// <summary>整块显示器的矩形（逻辑像素，虚拟桌面坐标系）。</summary>
    public Rect Bounds { get; }

    /// <summary>
    /// 工作区矩形（逻辑像素，虚拟桌面坐标系）—— 扣掉任务栏 / Dock / 菜单栏之后的可用区域。
    /// <c>null</c> = 本平台报不出（语义见类型注释），用 <see cref="EffectiveWorkArea"/> 取值。
    /// </summary>
    public Rect? WorkArea { get; }

    /// <summary>
    /// 本平台是否报得出工作区。等价于 <c>WorkArea is not null</c>，
    /// 但让调用点读起来是"问能力"而不是"问值"。
    /// </summary>
    public bool HasWorkArea => WorkArea is not null;

    /// <summary>
    /// 本显示器的工作区，取不到时退化为 <see cref="Bounds"/>。
    /// 需要在屏上摆放窗口（居中、最大化、弹菜单）时用这个，不要直接用 <see cref="Bounds"/>。
    /// </summary>
    public Rect EffectiveWorkArea => WorkArea ?? Bounds;

    /// <summary>
    /// 逻辑像素 → 物理像素的因子（<b>本显示器自己的</b>，不是"窗口所在屏"的）。
    /// <c>物理 = 逻辑 × Density</c>；150% 缩放的屏上是 <c>1.5</c>。
    /// 与 <see cref="IWindow.GetDisplayDensity"/> 的关系：后者回答"<b>本窗口</b>所在屏"的这一个值，
    /// 等价于 <c>window.GetCurrentDisplay()?.Density</c>（但那要窗口已上屏才准）。
    ///
    /// <para>
    /// 非法值（<c>&lt;= 0</c> 或 NaN）在构造时<b>钳到 1</b> 而不是抛异常：这个值是下游一切
    /// 换算的乘数/除数，让它带着 0 或 NaN 流下去会污染整条链路；而显示器信息来自平台，
    /// 在拔插的瞬间确实可能短暂报出非法值。钳制并记录，比在用户的窗口事件里炸掉好。
    /// </para>
    /// </summary>
    public float Density { get; }

    /// <summary>人类可读名称（如 "DELL U2720Q"）。取不到时为 <c>null</c>，不要拿它当标识用。</summary>
    public string? Name { get; }

    /// <summary>
    /// 刷新率（Hz）。GTK 报的是毫赫兹（<c>60000</c> = 60Hz），桥接层负责换算成 Hz。
    /// 取不到时为 <c>null</c>。
    /// </summary>
    public double? RefreshRateHz { get; }

    /// <summary>
    /// 构造一块屏的快照。
    /// <paramref name="id"/> 必须非空 —— 它取不到说明桥接层没正确映射，属于代码缺陷，
    /// 当场抛比让它带着 <c>null</c> 进字典/去重逻辑里好。
    /// 几何与密度不做非空校验，非法密度按 <see cref="Density"/> 的说明钳制。
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="id"/> 为 <c>null</c> 或空白。</exception>
    public Display(
        string id,
        bool isPrimary,
        Rect bounds,
        Rect? workArea,
        float density,
        string? name = null,
        double? refreshRateHz = null)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("显示器的 Id 不能为空。", nameof(id));

        Id = id;
        IsPrimary = isPrimary;
        Bounds = bounds;
        WorkArea = workArea;
        Density = float.IsNaN(density) || density <= 0f ? 1f : density;
        Name = name;
        RefreshRateHz = refreshRateHz;
    }

    public override string ToString()
    {
        var primary = IsPrimary ? " primary" : string.Empty;
        var rate = RefreshRateHz is null ? string.Empty : $" @{RefreshRateHz:0.##}Hz";
        var area = WorkArea is null ? " workarea=?" : $" workarea={WorkArea.Value}";
        return $"[{Id}{primary}] {Bounds}{area} x{Density:0.##}{rate}";
    }
}
