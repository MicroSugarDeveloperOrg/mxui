namespace MicroSugar.Mxui;

/// <summary>
/// 窗口形状能力的档位枚举（跨平台抽象）。
/// 异形窗口有三条技术路线（见 IWindow.CornerRadius 的长注释），档位按路线划分，
/// 让应用能针对"我要的那条路"查询支持度，而不是笼统地问"能不能异形"。
/// 可用 window.IsShapeSupported(kind) 在运行时查询当前环境支持度。
/// </summary>
public enum WindowShapeKind
{
    /// <summary>
    /// 几何区域裁剪：给窗口设置任意轮廓（Win32 的 SetWindowRgn 一族）。
    /// 优点是输入区域自动跟随轮廓；缺点是<b>硬边无抗锯齿</b>。
    /// Core 的承载属性是 <see cref="IWindow.Shape"/>（基本形状并集，见其注释）。
    /// 目前仅 WASM 桥接落地（CSS clip-path，且借助 CSS 命中裁剪拿到了 AA），
    /// 其余平台按各自路线跟进（GTK3 region 管线现成、Win32 SetWindowRgn 全版本
    /// 可用），未落地的桥接对该档位如实报不支持。
    /// </summary>
    Region,

    /// <summary>
    /// 圆角：系统合成器圆角（Win11 DWM corner preference）或等效的内容层裁剪
    /// （macOS layer cornerRadius / GTK3 region 近似 / CSS border-radius）。
    /// 注意平台间实现差异（见 IWindow.CornerRadius 的平台注释）——
    /// Win11 DWM 的圆角半径由系统决定，<see cref="IWindow.CornerRadius"/> 会被量化；
    /// GTK3 走 region 近似，边缘硬而无 AA。
    /// </summary>
    RoundedCorners,
    /// <summary>Explicit input geometry independent of visual shape and render backend.</summary>
    InputRegion,
}
