using AppKit;
using Foundation;

namespace Sample.macOS;

// Mxui 模式下 AppDelegate 仅保留最低限度实现，
// NSApplication 生命周期由 Mxui.ApplicationLifeCycle 接管
[Register("AppDelegate")]
public class AppDelegate : NSApplicationDelegate
{
    public override void DidFinishLaunching(NSNotification notification)
    {
    }

    public override void WillTerminate(NSNotification notification)
    {
    }
}
