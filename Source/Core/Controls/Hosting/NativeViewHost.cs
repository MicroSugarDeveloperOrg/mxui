using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui;

/// <summary>
/// 同进程原生视图托管：把一个<b>本进程创建</b>的平台原生视图
/// （WinForms <c>Control</c> / GTK <c>GtkWidget</c> / WinUI <c>FrameworkElement</c> /
/// Wasm DOM 元素 / Android <c>View</c> / iOS <c>UIView</c> / macOS <c>NSView</c>）
/// 放进 mxui 的布局树，参与普通的 Measure / Arrange / SetFrame。
///
/// <para>
/// <b>它是窗口托管三案中的 ①</b>：
/// 服务"平台 SDK 控件进 mxui"——视频输出、平台地图、mxui 未包装的 SDK 控件、
/// 第三方库建好的原生控件。与 ②（<c>ForeignWindowHost</c>，跨进程）的分工：
/// 本控件的视图与 mxui 同进程、同输入管线，<b>没有</b> ② 的会话状态机；
/// 与 ③ 的分工：本控件<b>不解决 airspace</b>，要参与合成（clip / 变换 / 被自绘覆盖）
/// 请等 ③ Drawing 通道。
/// </para>
///
/// <para>
/// <b>用法（标准 <c>NativeControlHost</c> 模式）</b>：应用<b>子类化本控件</b>并覆写
/// <see cref="CreateNativeViewCore"/> 工厂钩子，在里面按平台创建原生视图
///（通常按 <c>OperatingSystem.IsXxx</c> 分支）；框架随 handler 的 Connect/Disconnect
/// 驱动创建与销毁（经 <see cref="INativeViewHost.AttachNativeControl"/> /
/// <see cref="INativeViewHost.DetachNativeControl"/>，桥的 handler 是唯一调用方）。
/// </para>
///
/// <para>
/// <b>⚠️ airspace 规则</b>：
/// <list type="number">
/// <item><b>规则 N-1（z-order 诚实条款）</b>：内嵌视图所在的区域就是一个真实原生视图，
/// 它的上下次序遵循宿主平台的窗口合成规则 —— 自绘（Drawing）内容<b>画在它上面</b>
/// 预期被盖住；对它做 clip-to-bounds / 旋转 / 不透明度 / 任意变换<b>一律不支持</b>；
/// 它滚进 <c>ScrollViewer</c> 后被视口裁掉的行为随平台（部分平台预期溢出可见）。</item>
/// <item><b>规则 N-2（布局条款）</b>：内嵌视图的尺寸由本控件的布局槽驱动
///（每次布局 → 桥同步填充），布局槽为 0（折叠）时视图<b>不销毁</b>，只是没有可见区域。</item>
/// <item><b>规则 N-3（不承诺覆盖）</b>：本控件不解决 airspace，<b>绕开 airspace 的办法是换
/// Drawing 通道（③ CaptureWindowHost）</b>。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>尺寸语义</b>：本控件是布局槽，<b>没有内容固有尺寸</b> —— 不设 Width/Height 时
/// <c>DesiredSize</c> 为 0（与 Canvas 同类），需要它自己撑开时请显式设尺寸或用
/// <c>Min*</c> 兜底。内嵌视图的固有可能尺寸（平台 preferred size）未来可经
/// <c>IIntrinsicSizeReporter</c> 通道接入。
/// </para>
/// </summary>
public class NativeViewHost : View, INativeViewHost
{
    /// <summary>
    /// 工厂钩子：创建平台原生视图。子类覆写（通常按 <c>OperatingSystem.IsXxx</c> 分支）。
    /// 返回 <c>null</c> = 本类没有可托管视图，宿主降级为空占位。
    ///
    /// <para>
    /// <b>只会被调用一次</b>（幂等由 <see cref="AttachNativeControl"/> 保证）；
    /// 返回对象的类型必须与运行桥匹配（WinForms 桥收 <c>Control</c>、GTK 桥收
    /// <c>GtkWidget</c>……），类型不符时桥静默降级为空占位。
    /// </para>
    /// </summary>
    protected virtual object? CreateNativeViewCore() => null;

    /// <summary>
    /// 销毁钩子：<see cref="DetachNativeControl"/> 时以当前视图调用（默认空实现）。
    /// 子类在这里释放自建的原生资源（标准 <c>DestroyNativeControlCore</c> 模式）。
    /// </summary>
    protected virtual void DestroyNativeViewCore(object nativeView)
    {
    }

    /// <summary>当前已创建的内嵌原生视图；<c>null</c> = 未挂接（Attach 前或 Detach 后）。</summary>
    public object? NativeView { get; private set; }

    /// <inheritdoc cref="INativeViewHost.AttachNativeControl" />
    public object? AttachNativeControl()
    {
        if (NativeView is not null) return NativeView;   // 幂等：已挂接原样返回

        NativeView = CreateNativeViewCore();
        return NativeView;
    }

    /// <inheritdoc cref="INativeViewHost.DetachNativeControl" />
    public void DetachNativeControl()
    {
        if (NativeView is not { } nativeView) return;    // 幂等：未挂接即无操作

        NativeView = null;
        DestroyNativeViewCore(nativeView);
    }
}
