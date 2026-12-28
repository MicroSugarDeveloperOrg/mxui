namespace MicroSugar.Mxui.Hosting;

/// <summary>
/// 同进程原生视图托管的桥消费契约（标准 <c>NativeControlHost</c> 模式）。
///
/// <para>
/// <b>分层归属</b>：本接口是 Core 的接口约束（<c>Core/Core/Hosting/</c>，
/// 与 <c>IForeignWindowHost</c> 同目录）；前台统一实现在
/// <c>Source/Core/Controls/NativeViewHost.cs</c>（应用子类化它并覆写
/// <c>CreateNativeViewCore</c> 工厂钩子）；平台后端（原生容器 + 嵌入 + 填充同步）
/// 在各桥的 <c>NativeViewHostHandler</c>。
/// </para>
///
/// <para>
/// <b>驱动时序（随 handler Connect/Disconnect，标准 attach/detach 生命周期）</b>：
/// 桥的 handler 在 <c>ConnectHandler</c> 里调 <see cref="AttachNativeControl"/> ——
/// 宿主控件此时才跑 <c>CreateNativeViewCore</c> 工厂钩子创建平台原生视图；
/// 桥把返回的视图嵌进自己的原生容器（SetParent / Add / Append）；
/// 在 <c>DisconnectHandler</c> 里调 <see cref="DetachNativeControl"/> ——
/// 宿主控件跑 <c>DestroyNativeViewCore</c> 销毁钩子。两方法都幂等。
/// </para>
///
/// <para>
/// <b>填充同步是桥的义务</b>：宿主控件只是布局槽（<c>SetFrame</c> 的接收方），
/// 内嵌的原生视图必须由桥同步填满槽位（WinForms Bounds / GTK SetSizeRequest /
/// Wasm 100% / Android MATCH_PARENT / iOS-macOS Frame）—— 对齐常见 XAML 框架的平台侧
/// <c>INativeControlHostImpl</c> 的 bounds 更新职责。
/// </para>
///
/// <para>
/// <b>airspace 规则</b>
/// 自绘内容<b>画不上</b>内嵌视图所在的区域、对它做 clip / 旋转 / 不透明度一律不支持；
/// 规则 N-2 内嵌视图的尺寸由布局槽驱动；规则 N-3 <b>本通道不解决 airspace ——
/// 绕开的办法是换 Drawing 通道（③ CaptureWindowHost）</b>。
/// </para>
/// </summary>
public interface INativeViewHost : IView, IVirtualView
{
    /// <summary>当前已创建的内嵌原生视图；<c>null</c> = 未挂接（Attach 前或 Detach 后）。</summary>
    object? NativeView { get; }

    /// <summary>
    /// 确保原生视图已创建并返回（幂等）。由桥的 handler 在 <c>ConnectHandler</c> 里调用；
    /// 内部跑子类的 <c>CreateNativeViewCore</c> 工厂钩子。返回 <c>null</c> 表示子类
    /// 没有提供视图 —— 桥降级为空占位（布局面照常参与）。
    /// </summary>
    object? AttachNativeControl();

    /// <summary>
    /// 销毁当前原生视图（幂等）：内部跑子类的 <c>DestroyNativeViewCore</c> 销毁钩子。
    /// 由桥的 handler 在 <c>DisconnectHandler</c> 里调用（标准 detach 语义）。
    /// </summary>
    void DetachNativeControl();
}
