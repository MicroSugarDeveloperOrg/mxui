using System;

using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 手势事件接收接口（预留，当前无实现）。
///
/// <para>
/// <b>为什么是独立通道而非从 Pointer 事件合成</b>：手势（pinch/rotate/pan/long press）
/// 是<b>多指复合事件</b> —— pinch 需要两根手指的距离变化，rotate 需要两指的夹角变化。
/// 从多条 <see cref="IPointerTarget.OnPointerMoved"/> 调用里合成手势 = "补全"，
/// 与"不在 Pressed/Released 上合成 Click"是同一个立场。
/// </para>
///
/// <para>
/// <b>手势来源</b>：平台原生手势识别器已经替你合成好了 ——
/// iOS <c>UIGestureRecognizer</c>、Android <c>GestureDetector</c> / <c>ScaleGestureDetector</c>、
/// macOS <c>NSEvent.magnification</c> / <c>rotation</c>、Wasm <c>MSGestureChange</c>、
/// WinUI <c>ManipulationDelta</c>、GTK <c>Gtk.GestureZoom</c> / <c>Gtk.GestureRotate</c>。
/// 平台"转述"已合成的手势，Core"透传"——与 <see cref="IButton.OnClick"/>
/// 由平台原生"语义点击"触发是同一个模式。
/// </para>
///
/// <para>
/// <b>三条并行通道</b>：
/// <list type="bullet">
/// <item><see cref="IPointerTarget"/> — 原始指针事件（按下/移动/抬起/悬停/滚轮）</item>
/// <item><see cref="IButton"/> — 语义点击（平台已合成）</item>
/// <item><see cref="IGestureTarget"/> — 手势（平台已合成）</item>
/// </list>
/// 三者互不取代：一个视图可以同时实现多个，按需订阅。
/// </para>
///
/// <para>
/// <b>与 IPointerTarget 的关系</b>：同形设计 —— <c>event</c> + <c>OnXxx(Args?)</c>
/// 虚方法成对出现，平台桥调用 <c>OnXxx</c>，实现方决定后续。
/// 平台不支持的手势就永不触发（与 iOS 不报 hover 同立场）。
/// </para>
///
/// <para>
/// <b>设备覆盖</b>：触摸/触控板是手势的主要来源。鼠标通常无 pinch/rotate
/// （macOS 触控板例外）。平台不支持的 gesture 永不上报。
/// </para>
/// </summary>
public interface IGestureTarget
{
    /// <summary>
    /// 缩放手势（两指捏合/张开）。<see cref="GestureEventArgs.Scale"/> 为缩放因子
    /// （&gt;1 放大，&lt;1 缩小，1.0 无变化）。平台不支持时永不触发。
    /// </summary>
    event EventHandler<GestureEventArgs>? Pinch;

    /// <summary>
    /// 旋转手势（两指旋转）。<see cref="GestureEventArgs.Rotation"/> 为旋转角度（度）。
    /// 平台不支持时永不触发。
    /// </summary>
    event EventHandler<GestureEventArgs>? Rotate;

    /// <summary>
    /// 平移手势（多指拖动）。<see cref="GestureEventArgs.DeltaX"/> / <see cref="GestureEventArgs.DeltaY"/>
    /// 为本次增量。平台不支持时永不触发。
    /// </summary>
    event EventHandler<GestureEventArgs>? Pan;

    /// <summary>
    /// 长按手势。<see cref="GestureEventArgs.X"/> / <see cref="GestureEventArgs.Y"/> 为按住位置。
    /// 平台不支持时永不触发。
    /// </summary>
    event EventHandler<GestureEventArgs>? LongPress;

    /// <summary>平台桥在原生缩放手势里调用。参数可空，实现方必须容错。</summary>
    void OnPinch(GestureEventArgs? e = null);

    /// <summary>平台桥在原生旋转手势里调用。参数可空，实现方必须容错。</summary>
    void OnRotate(GestureEventArgs? e = null);

    /// <summary>平台桥在原生平移手势里调用。参数可空，实现方必须容错。</summary>
    void OnPan(GestureEventArgs? e = null);

    /// <summary>平台桥在原生长按手势里调用。参数可空，实现方必须容错。</summary>
    void OnLongPress(GestureEventArgs? e = null);
}
