namespace MicroSugar.Mxui;

/// <summary>
/// 窗口背景材质的视觉意图枚举（跨平台抽象）。
/// 枚举值表示用户想要的视觉效果，不承诺不同平台上像素完全一致。
/// 桥接层将其翻译为对应平台的材质实现，并在不支持时降级。
/// 可用 window.IsBackdropSupported(kind) 在运行时查询当前环境支持度。
/// </summary>
public enum WindowBackdropKind
{
    /// <summary>不使用任何材质。</summary>
    None,
    /// <summary>纯色不透明。</summary>
    Solid,
    /// <summary>窗口允许透明但不做材质效果。</summary>
    Transparent,
    /// <summary>Mica 材质。</summary>
    Mica,
    /// <summary>MicaAlt 材质。</summary>
    MicaAlt,
    /// <summary>桌面亚克力。</summary>
    Acrylic,
    /// <summary>薄型亚克力。</summary>
    AcrylicThin,
}