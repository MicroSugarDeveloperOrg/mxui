using AppKit;
using Foundation;

namespace MicroSugar.Mxui.GallerySample.macOS;

/// <summary>macOS 的主循环由 UseMacOS() 接管；这里保留代理以符合 AppKit 启动约定。</summary>
[Register("AppDelegate")]
public sealed class AppDelegate : NSApplicationDelegate
{
}
