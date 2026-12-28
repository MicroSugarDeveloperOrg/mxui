using AppKit;
using CoreFoundation;
using Foundation;

namespace MicroSugar.Mxui.macOS;

/// <summary>Dispatches work on the AppKit main run loop, including inside nested event handlers.</summary>
public sealed class MxuiDispatcher : MxuiDispatcherBase
{
    /// <inheritdoc />
    public override bool IsInvokeRequired => !NSThread.IsMain;

    /// <inheritdoc />
    protected override void Post(Action action)
    {
        // The main dispatch queue cannot re-enter a callback which itself pushed a frame.
        NSRunLoop.Main.Perform(new[] { NSRunLoopMode.Common }, action);
        CFRunLoop.Main.WakeUp();
    }

    /// <inheritdoc />
    protected internal override bool CanPushFrame => true;

    /// <inheritdoc />
    protected override void WakeFrame()
    {
        // A run-loop callback alone need not return from NextEvent. Queue a real event
        // even if the frame has not reached NextEvent yet. Keep AppKit on its main thread.
        if (IsInvokeRequired) Post(Wake);
        else Wake();

        static void Wake()
        {
            using var wake = NSEvent.OtherEvent(NSEventType.ApplicationDefined, default, 0,
                NSProcessInfo.ProcessInfo.SystemUptime, 0, null, 0, 0, 0);
            NSApplication.SharedApplication.PostEvent(wake, false);
        }
    }

    /// <inheritdoc />
    protected override void RunFrame(DispatcherFrame frame)
    {
        var app = NSApplication.SharedApplication;
        while (frame.Continue && app.Running)
        {
            using var pool = new NSAutoreleasePool();
            var next = app.NextEvent((NSEventMask)ulong.MaxValue, NSDate.DistantFuture,
                NSRunLoopMode.Default, true);
            if (next is not null) app.SendEvent(next);
            app.UpdateWindows();
        }
    }
}
