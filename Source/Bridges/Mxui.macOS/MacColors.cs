namespace MicroSugar.Mxui.macOS;

/// <summary>
/// Mxui 颜色到 AppKit 颜色的唯一入口。
///
/// <para>
/// Mxui 的颜色值都是 sRGB（与 Windows、GTK、Android、iOS、Skia 一致）。AppKit 的
/// <c>colorWithCalibratedRed:</c>（<c>NSColor.FromCalibratedRgba</c>）会把同样的分量按 Generic RGB 解释，显示时被转换成另一种颜色（例如 <c>#005C8B</c> 显示成
/// <c>#00709D</c>）。所有原生控件、图层与拖放预览都走这里，按 sRGB 构造，
/// 与 <c>MacOSDrawingSession</c>、<c>AppleTextLayout</c> 的 <c>CGColor.CreateSrgb</c> 保持同一颜色空间。
/// （<c>NSColor.FromRgba</c> 即 <c>colorWithRed:</c>，本身就是 sRGB；这里显式写 <c>FromSrgb</c>，不依赖这一约定。）
/// </para>
/// </summary>
internal static class MacColors
{
    public static NSColor ToNSColor(this Media.Color color) =>
        NSColor.FromSrgb(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
}
