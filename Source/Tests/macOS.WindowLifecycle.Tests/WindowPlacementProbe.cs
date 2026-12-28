using AppKit;
using CoreGraphics;
using MicroSugar.Mxui;

internal static class WindowPlacementProbe
{
    static NSWindow Native(Window window) => (NSWindow)window.Handler!.PlatformView!.View!;

    internal static void Run()
    {
        var windows = new List<Window>();
        NSWindow Show(Window view)
        {
            windows.Add(view);
            var native = Native(view);
            native.IgnoresMouseEvents = true;
            view.Show();
            return native;
        }

        var failed = false;
        void Check(string name, CGRect actual, CGRect expected)
        {
            Console.WriteLine($"{name}: actual={actual} expected={expected}");
            failed |= !actual.Equals(expected);
        }

        var first = Show(new Window { ShowActivated = false, StartPosition = StartPosition.CenterParent, Width = 260, Height = 160 });
        var last = Show(new Window { ShowActivated = false, Width = 260, Height = 160, StartPosition = StartPosition.CenterParent });
        var screen = Show(new Window { ShowActivated = false, Width = 260, Height = 160 });
        var before = screen.Frame;
        screen.Center();
        Check("default", before, screen.Frame);
        Check("position first", first.Frame, screen.Frame);
        Check("size first", last.Frame, screen.Frame);

        var manual = new Window { ShowActivated = false, StartPosition = StartPosition.Manual, Width = 480, Height = 320, X = 80, Y = 130 };
        var owner = Show(manual);
        Check("manual", owner.Frame, new CGRect(80, 130, 480, 320));
        var child = Show(new Window { ShowActivated = false, Owner = manual, StartPosition = StartPosition.CenterParent, Width = 260, Height = 160 });
        Check("parent", child.Frame, new CGRect(190, 210, 260, 160));
        failed |= child.ParentWindow?.Handle != owner.Handle;

        var moved = new Window { ShowActivated = false, Width = 260, Height = 160, X = 140, Y = 180 };
        var native = Show(moved);
        Check("explicit", native.Frame, new CGRect(140, 180, 260, 160));
        moved.Hide();
        native.SetFrameOrigin(new CGPoint(240, 280));
        moved.Show();
        Check("show again", native.Frame, new CGRect(240, 280, 260, 160));

        windows.Reverse();
        foreach (var window in windows) window.Close();
        Environment.Exit(failed ? 1 : 0);
    }
}
