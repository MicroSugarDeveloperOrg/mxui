using MicroSugar.Mxui;
using WinFormsColor = System.Drawing.Color;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// WinForms 平台专用浮层扩展方法。与 <see cref="WindowExtensions"/> 同一先例：
/// 平台特有能力不进 Core 层接口，使用前引入命名空间 MicroSugar.Mxui.WinForms。
/// </summary>
public static class PopupExtensions
{
    /// <summary>
    /// 设置浮层的透明色键（<b>有损的 opt-in 机制</b>，2026-09-18）：
    /// 浮层表面画成键色的像素被抠成透明（且点击穿透），内容根像素原样保留 ——
    /// 即"背景透明、内容不透明"。本扩展仅适用于普通原生控件的 <c>ToolStripDropDown</c>
    /// 承载；自绘 Popup 使用独立的逐像素 Alpha 承载，不使用色键。
    /// 普通 ToolStrip 浮层默认保留平台背景，显式色键可有损移除它；
    /// 与窗口侧 <c>WindowExtensions.SetTransparencyKey</c> 同一条先例：
    /// 框架不擅自启用，用与不用由调用方显式决定。
    ///
    /// <para>
    /// <b>损失边界（务必读完再用）</b>：
    /// <list type="bullet">
    /// <item>内容里所有与键色相同的像素<b>一起被挖掉</b> —— 键色要选内容绝不会用的
    ///   颜色（半透明键色无意义：色键只认 RGB，键色像素是"全透明"而非半透明）。</item>
    /// <item>内容边缘的抗锯齿像素是"内容色与键色的混合"，不会被键中，
    ///   透明边界会有一圈键色色边；圆角浮层会有轻微锯齿。</item>
    /// <item>键色被本浮层<b>独占占用</b>：设置期间浮层背景渲染器全部画键色。</item>
    /// <item>系统阴影会被关掉（影子跟窗口矩形走，透明后会在看不见的区域外画影子），
    ///   清除色键时恢复。</item>
    /// <item>与 <c>ToolStripDropDown.Opacity</c>（整窗统一半透明）同用：
    ///   两者都动分层窗口属性，清除色键时会连 <c>WS_EX_LAYERED</c> 一起撤 ——
    ///   同用了就请清除后重设一次 <c>Opacity</c>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// key 为 <c>null</c> 表示清除：恢复默认渲染器与阴影、撤掉分层样式。
    /// </para>
    /// </summary>
    public static void SetTransparencyKey(this IPopup popup, WinFormsColor? key)
    {
        if (popup is null) throw new ArgumentNullException(nameof(popup));
        if (popup.Handler is not PopupHandler handler
            || handler.PlatformView?.View is not ToolStripDropDown)
        {
            var actual = popup.Handler?.PlatformView?.View?.GetType().FullName ?? "(no platform view)";
            throw new InvalidOperationException(
                "SetTransparencyKey is only valid on popups backed by the WinForms bridge "
                + "(ToolStripDropDown). Actual: " + actual);
        }
        handler.SetTransparencyKey(key);
    }
}
