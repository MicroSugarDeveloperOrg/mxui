namespace MicroSugar.Mxui.GallerySample;

/// <summary>
/// 平台壳向 Core 传递的启动选项。Core 不判断平台，只接受壳给出的形态：
/// 手机（Android / iOS）与窄窗口传 <c>compact: true</c>，桌面与 Web 传 false。
/// </summary>
public static class GalleryShellOptions
{
    public static bool Compact { get; internal set; }
}
