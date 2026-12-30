using AppKit;
using CoreGraphics;
using Foundation;
using MicroSugar.Mxui;
using ObjCRuntime;

internal static class WindowDialogTests
{
    static readonly NSApplication App = NSApplication.SharedApplication;
    static readonly IMxuiDispatcher Dispatcher = new MicroSugar.Mxui.macOS.MxuiDispatcher();

    static void Check(bool ok, string step)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {step}");
        if (!ok) Environment.Exit(1);
    }

    sealed class Host(string name, int x)
    {
        public Window View { get; } = new() { Title = name, X = x, Y = 120, Width = 260, Height = 160 };
        public NSWindow Native => (NSWindow)View.Handler!.PlatformView!.View!;
        public NSButton Button { get; } = new(new CGRect(10, 15, 230, 36)) { Title = name };
        public NSTextField Field { get; } = new(new CGRect(10, 65, 230, 32));
        public int Hits { get; private set; }

        public void Attach()
        {
            Native.ContentView!.AddSubview(Button);
            Native.ContentView.AddSubview(Field);
            Button.Activated += (_, _) => Hits++;
        }
    }

    static void Click(NSButton button)
    {
        var point = button.ConvertPointToView(new CGPoint(button.Bounds.Width / 2, button.Bounds.Height / 2), null);
        foreach (var type in new[] { NSEventType.LeftMouseDown, NSEventType.LeftMouseUp })
            App.PostEvent(NSEvent.MouseEvent(type, point, 0, NSProcessInfo.ProcessInfo.SystemUptime,
                button.Window!.WindowNumber, null, 1, 1, 1), false);
    }

    static NSEvent Key(NSWindow target, string text, ushort code, NSEventModifierMask modifiers = 0) =>
        NSEvent.KeyEvent(NSEventType.KeyDown, default, modifiers, NSProcessInfo.ProcessInfo.SystemUptime,
            target.WindowNumber, null, text, text, false, code);

    static void Pump()
    {
        var frame = new DispatcherFrame();
        using var timer = NSTimer.CreateScheduledTimer(0.25, _ => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    internal static void Run(bool quit)
    {
        _ = Task.Run(async () => { await Task.Delay(20000); Check(false, "timeout"); });
        // The key-window assertions require an active test application.
        App.Activate();
        var other = new Host("Independent", 40);
        other.View.Show();
        other.Attach();
        var owner = new Host("Owner", 320);
        owner.View.Show();
        owner.Attach();
        var open = new Host("Open dialog", 600);
        open.View.Show();
        open.Attach();
        open.Button.Activated += (_, _) =>
        {
            try { Exercise(owner, other, quit); }
            catch (Exception error) { Check(false, error.ToString()); }
        };
        Click(open.Button);
    }

    static void Exercise(Host owner, Host other, bool quit)
    {
        var immediate = new DispatcherFrame();
        Dispatcher.Post(() => immediate.Continue = false);
        Dispatcher.PushFrame(immediate);
        Check(!immediate.Continue, "first queued callback ends wait");

        var worker = new DispatcherFrame();
        Dispatcher.Post(() => Task.Run(async () =>
        {
            await Task.Delay(100).ConfigureAwait(false);
            worker.Continue = false;
        }));
        Dispatcher.PushFrame(worker);
        Check(!worker.Continue, "worker ends waiting frame");

        var outer = new DispatcherFrame();
        var inner = new DispatcherFrame();
        int stage = 0;
        Dispatcher.Post(() =>
        {
            Dispatcher.Post(() =>
            {
                stage = 1;
                _ = Task.Run(() => inner.Continue = false);
            });
            Dispatcher.PushFrame(inner);
            if (stage == 1 && outer.Continue) stage = 2;
            outer.Continue = false;
        });
        Dispatcher.PushFrame(outer);
        Check(stage == 2, "two frames, nested post and worker exit");

        owner.View.Activate();
        owner.Native.MakeFirstResponder(owner.Field);
        var dialog = new Host("Application dialog", 600);
        var task = dialog.View.ShowDialogAsync(owner.View);
        dialog.Attach();
        Pump();
        using var menu = new NSMenu { AutoEnablesItems = false };
        menu.AddItem(new NSMenuItem("Close", new Selector("performClose:"), "w") { Target = owner.Native });
        menu.AddItem(new NSMenuItem("Minimize", new Selector("performMiniaturize:"), "m") { Target = owner.Native });
        menu.AddItem(new NSMenuItem("Quit", new Selector("terminate:"), "q") { Target = App });
        if (quit)
        {
            // AppKit asks Core to close the dialog before posting WillTerminate.
            var quitRequested = false;
            NSNotificationCenter.DefaultCenter.AddObserver(NSApplication.WillTerminateNotification,
                _ => Check(quitRequested && task.IsCompletedSuccessfully,
                    "Cmd+Q completed the dialog before termination"));
            Dispatcher.Post(() =>
            {
                Check(!task.IsCompleted, "Cmd+Q requested during modal wait");
                quitRequested = true;
                menu.PerformKeyEquivalent(Key(dialog.Native, "q", 12, NSEventModifierMask.CommandKeyMask));
            });
            Dispatcher.PushFrame(new DispatcherFrame());
            return;
        }

        foreach (var host in new[] { owner, other })
        {
            Click(host.Button);
            host.Native.SendEvent(Key(host.Native, "a", 0));
            Click(host.Native.StandardWindowButton(NSWindowButton.CloseButton)!);
        }
        menu.PerformActionForItem(0);
        menu.PerformActionForItem(1);
        Pump();
        Check(owner.Native.IsVisible && !owner.Native.IsMiniaturized, "menu actions blocked");
        Check(menu.PerformKeyEquivalent(Key(owner.Native, "w", 13, NSEventModifierMask.CommandKeyMask)) &&
            menu.PerformKeyEquivalent(Key(owner.Native, "m", 46, NSEventModifierMask.CommandKeyMask)), "Cmd+W and Cmd+M menu match");
        Pump();
        foreach (var host in new[] { owner, other })
            Check(host.Hits == 0 && host.Field.StringValue.Length == 0 && host.Native.IsVisible &&
                !host.Native.IsMiniaturized && !host.Native.CanBecomeKeyWindow, host.View.Title + " blocked");
        Check(dialog.Native.IsKeyWindow, "dialog key");
        var child = new Host("Inner dialog", 880);
        var nested = child.View.ShowDialogAsync(dialog.View);
        child.Attach();
        Click(owner.Button);
        Click(dialog.Button);
        child.Native.MakeFirstResponder(child.Field);
        App.PostEvent(Key(child.Native, "a", 0), false);
        Pump();
        Check(child.Native.IsKeyWindow && child.Field.StringValue == "a" && dialog.Hits == 0 && owner.Hits == 0, "inner input");
        child.View.Close();
        Pump();
        Click(owner.Button);
        Click(dialog.Button);
        Pump();
        Check(nested.IsCompletedSuccessfully && !task.IsCompleted && dialog.Native.IsKeyWindow &&
            owner.Hits == 0 && dialog.Hits == 1, "only outer restored");
        dialog.View.Close();
        Pump();
        Check(task.IsCompletedSuccessfully && owner.Native.IsKeyWindow, "owner key restored");
        owner.Native.MakeFirstResponder(owner.Field);
        App.PostEvent(Key(owner.Native, "a", 0), false);
        Click(owner.Button);
        Pump();
        Check(owner.Hits == 1 && owner.Field.StringValue == "a", "owner input restored");

        var local = new Host("Owner scope", 600);
        var limited = local.View.ShowDialogAsync(owner.View, WindowModality.Owner);
        local.Attach();
        other.View.Activate();
        Click(other.Button);
        Pump();
        Check(other.Hits == 1 && other.Native.IsKeyWindow, "unrelated window usable");
        Click(owner.Button);
        Pump();
        Check(owner.Hits == 1 && local.Native.IsKeyWindow, "owner click redirects to dialog");
        other.View.Activate();
        Pump();
        local.View.Close();
        Pump();
        Check(limited.IsCompletedSuccessfully && other.Native.IsKeyWindow, "inactive dialog leaves focus alone");
        var last = new Host("Close with owner", 600);
        var pending = last.View.ShowDialogAsync(owner.View);
        var order = new List<string>();
        last.View.Closed += (_, _) => order.Add("dialog");
        owner.View.Closed += (_, _) => order.Add("owner");
        Pump();
        owner.View.Close();
        Pump();
        Check(pending.IsCompletedSuccessfully && order.SequenceEqual(new[] { "dialog", "owner" }), "dialog before owner");
        var background = new Host("Background dialog", 600);
        var hidden = background.View.ShowDialogAsync(other.View);
        Pump();
        App.Hide(App);
        Pump();
        var front = NSWorkspace.SharedWorkspace.FrontmostApplication?.ProcessIdentifier;
        Check(!App.Active && front.HasValue && front != Environment.ProcessId, "another application is active");
        background.View.Close();
        Pump();
        Check(hidden.IsCompletedSuccessfully && !App.Active &&
            NSWorkspace.SharedWorkspace.FrontmostApplication?.ProcessIdentifier == front, "foreground application unchanged");
        Environment.Exit(0);
    }
}
