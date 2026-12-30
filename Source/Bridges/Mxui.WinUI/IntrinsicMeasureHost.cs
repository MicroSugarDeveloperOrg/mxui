using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// <see cref="IIntrinsicSizeReporter"/> 在 WinUI 上的测量装置：把测量用的
/// <see cref="Button"/> 挂进**活跃的可视树**，再对它 <c>Measure(∞)</c> 取 <c>DesiredSize</c>。
///
/// <para>
/// <b>为什么不能量离场副本</b>（本桥原先的写法）：没有 <c>XamlRoot</c> 的
/// <see cref="Button"/> 里那个内容呈现器量不出宽度 —— 离场 Button 对段落内容
/// <b>恒报宽 0</b>（有限约束、<c>ApplyTemplate()</c>、复用副本、直接量 <c>ContentPresenter</c>
/// 全都一样；同一条件下的离场 <see cref="TextBlock"/> 却正常，所以问题不在"离场"本身）。
/// </para>
///
/// <para>
/// <b>宿主长什么样</b>：一个 <c>0×0</c> + <c>Opacity=0</c> + 不参与命中测试的
/// <see cref="Canvas"/>（下称"容器"），里面一个挪到屏幕外 <c>(-10000,-10000)</c> 的探针
/// <see cref="Button"/>。实测：宿主对父级布局与输入<b>零影响</b>（兄弟节点与祖先尺寸逐位不变）。
/// <b>每个 <c>XamlRoot</c>（= 每个窗口）一份</b>，挂在
/// <c>XamlRoot.Content</c> ——也就是本桥窗口内容根（正常是根 <c>Canvas</c>；
/// 用了自定义标题栏时是那层包裹 <c>Grid</c>）。
/// </para>
///
/// <para>
/// ★★ <b>测量侧绝不写探针的 <c>Width</c> / <c>Height</c></b>。XAML 家族里显式的宽高会
/// <b>夹住</b> <c>Measure</c> 的结果，而本桥落帧走的正是 <c>Width</c> / <c>Height</c>
/// （见 <c>ButtonHandler.MapSetFrame</c>）—— 一旦这个探针被落帧逻辑碰到，"量"就会回声成
/// "上一次画的结果"，尺寸自我固化。这正是 WinForms 桥 <c>PreferredSize</c> 实测栽过的坑。
/// 实测：给探针写 <c>Width=300</c> 之后它立刻答 <c>300×32</c>（真值 52.667×32）。
/// </para>
///
/// <para>
/// <b>只复制影响尺寸的输入</b>：目前是 <c>Content</c> 与<b>字体</b>
/// （<c>Foreground</c> / <c>Background</c> / <c>IsEnabled</c> 都不改变内容尺寸）。
/// <b>2026-09-30 补上字体</b>：<c>Button.TextStyle</c> 落地后，字号/字重会改变内容尺寸，
/// 探针必须带同样的字体 —— 落地走 <see cref="WinUIFonts.Apply"/>，与
/// <c>ButtonHandler.MapTextStyle</c> <b>共用同一个方法</b>（各写一遍就会长歪）。
/// ⚠️ 将来若再给按钮映射内边距 / 最小尺寸，<b>这里同样必须同步</b> —— 与
/// <c>TextMeasurer</c> 那条"改一边必须同步另一边"是同一条约定。
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（在 Core 布局链上被调用，失败按"答不出"返回 <see langword="false"/>，
/// Core 退回缺省 0）。只能在 UI 线程用 —— Core 布局本来就跑在 UI 线程上。
/// </para>
/// </summary>
static class IntrinsicMeasureHost
{
    /// <summary>
    /// 每个 <see cref="XamlRoot"/> 一份宿主。
    ///
    /// <para>
    /// ★ 键取 <b>引用相等性</b>，这依赖"同一窗口里两次取 <c>XamlRoot</c> 拿到同一个 .NET 对象"
    /// —— 已实测（同一窗口内两个不同元素、以及同一元素两次读取，<c>ReferenceEquals</c> 均为
    /// <see langword="true"/> 且哈希相等）。不成立的话每次测量都会新建一份宿主，所以这条前提
    /// 变化时必须换查找方式（改成"在内容根里按标记找"）。
    /// </para>
    ///
    /// <para>
    /// 用弱键还有一层好处：窗口关掉后 <see cref="XamlRoot"/> 可回收，宿主随之一起走，
    /// <b>不需要窗口侧的注销钩子</b>（本类因此不依赖 <c>WindowHandler</c>）。
    /// </para>
    /// </summary>
    static readonly ConditionalWeakTable<XamlRoot, Host> Hosts = new();

    /// <summary>探针在容器里的坐标（挪出屏幕外，纯粹为了"不看它"）。</summary>
    const double OffScreen = -10000;

    /// <summary>
    /// 量出 <paramref name="content"/> 在 WinUI 按钮上、以 <paramref name="style"/> 为字体时的
    /// 真实内容尺寸（DIP，与 Core 同单位）。
    ///
    /// <para>
    /// <paramref name="anchor"/> 用**活跃按钮自己**（拿它的 <c>XamlRoot</c> 与宿主所在窗口）——
    /// 量的却是宿主里那个干净的探针，所以落帧写到活跃按钮上的宽高不会回声进来。
    /// </para>
    /// </summary>
    public static bool TryMeasure(FrameworkElement anchor, object? content, FontDescriptor style, out Size size, out bool missingRoot)
    {
        size = Size.Zero;
        missingRoot = false;

        try
        {
            // 没有窗口 / 尚未进树 ⇒ 答"答不出"。行为与上一版（离场副本恒失败）一致：
            // Core 退回 0，不抛。
            if (anchor.XamlRoot is not { } xamlRoot)
            {
                missingRoot = true;
                return false;
            }

            // 内容根不是 Panel 就挂不上宿主（本桥的两种情形都是 Panel：根 Canvas、
            // 或自定义标题栏那层包裹 Grid）。真的挂不上时也只能答"答不出"，
            // 不去改别人的窗口内容结构。
            if (xamlRoot.Content is not Panel root) return false;

            var host = Hosts.GetValue(xamlRoot, static _ => new Host());
            host.AttachTo(root);

            // ★ 影响内容尺寸的输入必须**逐一同源复制**（当前是 Content + 字体）。
            //   漏掉字体的话，设了字号的按钮报出来的还是默认字号的尺寸 ——
            //   而本桥的落帧只写宽高、不写字体，所以那边不会回声进来。
            if (!Equals(host.Probe.Content, content)) host.Probe.Content = content;
            WinUIFonts.Apply(host.Probe, style);

            host.Probe.Measure(new Windows.Foundation.Size(
                double.PositiveInfinity, double.PositiveInfinity));
            var desired = host.Probe.DesiredSize;

            double w = desired.Width;
            double h = desired.Height;
            // !(x > 0) 同时挡住 0 与 NaN。
            if (!(w > 0) || !(h > 0) || double.IsInfinity(w) || double.IsInfinity(h)) return false;

            size = new Size(w, h);
            return true;
        }
        catch
        {
            // 量不出来按"答不出"处理（本接口在 Core 的 Measure 同步链上）。
            return false;
        }
    }

    /// <summary>一个窗口的测量宿主：容器 + 探针。见类型注释。</summary>
    sealed class Host
    {
        /// <summary>
        /// 宿主容器。<b><c>0×0</c> 是硬要求</b> —— 它保证父级（往往就是框架自己的根
        /// <c>Canvas</c>）永远不因为多了一个探针而改变尺寸；<c>Opacity=0</c> 保证看不见；
        /// <c>IsHitTestVisible=false</c> 保证不参与命中测试（不抢指针，也不影响别人命中）。
        /// </summary>
        public Canvas Container { get; } = new()
        {
            Width = 0,
            Height = 0,
            Opacity = 0,
            IsHitTestVisible = false,
        };

        /// <summary>探针按钮。★ <b>绝不写它的 <c>Width</c> / <c>Height</c></b>（见类型注释）。</summary>
        public Button Probe { get; } = new();

        public Host()
        {
            Container.Children.Add(Probe);
            Canvas.SetLeft(Probe, OffScreen);
            Canvas.SetTop(Probe, OffScreen);
        }

        /// <summary>
        /// 把容器挂到**当前**的内容根上（已经在上面就什么都不做）。
        ///
        /// <para>
        /// ★★ <b>判据必须是"父级是不是当前根"，不能是"<c>XamlRoot</c> 是不是 null"</b>：
        /// 实测元素被摘出树之后 <c>XamlRoot</c> <b>依旧非 null</b>（宿主被摘掉时
        /// <c>Container.Parent</c> 变 null、而探针的 <c>XamlRoot</c> 仍然"有"）。
        /// </para>
        ///
        /// <para>
        /// 失联有两种真实成因，都在本仓代码里：① 窗口内容被整个换掉（<c>WindowHandler.MapContent</c>
        /// 直接写 <c>w.Content</c>）；② 根容器被清空（<c>PanelHandler.MapClear</c> 的
        /// <c>Children.Clear()</c> —— 该文件里连自己的填充/描边叠加层都要在清空后按需重建）。
        /// 这与 Wasm 桥那个"测量宿主被 <c>clearChildren</c> 摘掉后 <c>offsetWidth</c> 恒 0"
        /// 是同一类陷阱，处置也一样：<b>发现失联就重新挂上</b>。
        /// </para>
        ///
        /// <para>
        /// 内容根换掉时旧根未必被回收（只是不再受窗口管），所以是"先摘后挂"，
        /// 否则会有两个宿主同时留在树上。
        /// </para>
        /// </summary>
        public void AttachTo(Panel root)
        {
            if (ReferenceEquals(Container.Parent, root)) return;

            if (Container.Parent is Panel old && !ReferenceEquals(old, root))
                old.Children.Remove(Container);

            root.Children.Add(Container);
        }
    }
}
