using MicroSugar.Mxui;
using UIKit;

internal static class PopupTests
{
    private sealed class DrawingPopup : Popup, IPopupDrawingSurface
    {
        public bool IsEnableTransparent => true;
    }

    internal static async void Run(TextBox anchor, UIWindow window)
    {
        try
        {
            await Task.Delay(500);
            await Verify(anchor, window, false);
            await Verify(anchor, window, true);
            Console.WriteLine("MXUI_IOS_POPUPS_PASS");
            Environment.Exit(0);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Environment.Exit(1);
        }
    }

    private static async Task Verify(TextBox anchor, UIWindow window, bool drawing)
    {
        var root = window.RootViewController!;
        using Popup popup = drawing ? new DrawingPopup() : new Popup();
        popup.StaysOpen = true;
        popup.Child = new Button { Content = "Popup", Width = 120, Height = 48 };
        int opened = 0, closed = 0;
        popup.Opened += (_, _) => opened++;
        popup.Closed += (_, _) => closed++;

        void Check(string step, int opens, int closes)
        {
            var visible = root.PresentedViewController is not null;
            Console.WriteLine($"drawing={drawing} {step} visible={visible} open={popup.IsOpen} opened={opened} closed={closed}");
            if (visible != (opens > closes) || popup.IsOpen != visible || opened != opens || closed != closes)
                throw new InvalidOperationException(step);
        }

        popup.Open();
        Check("no-anchor", 0, 0);
        popup.PlacementTarget = anchor;
        popup.Open();
        await Task.Delay(800);
        Check("anchored", 1, 0);
        popup.Close();
        await Task.Delay(800);
        Check("close", 1, 1);
        popup.Open();
        await Task.Delay(800);
        Check("reopen", 2, 1);
        popup.Close();
        // NativePopup in the drawing host forwards Open even if IsOpen is still true.
        if (drawing) popup.Handler!.Invoke(PopupCommands.Open);
        else popup.Open();
        await Task.Delay(1400);
        Check("open-during-close", drawing ? 3 : 2, 2);
        if (!drawing) { popup.Open(); await Task.Delay(800); }
        Check("ready", 3, 2);
        root.DismissViewController(false, null);
        await Task.Delay(300);
        popup.Close();
        await Task.Delay(300);
        Check("already-offscreen", 3, 3);

        popup.Open();
        popup.Close();
        await Task.Delay(1600);
        Check("immediate", 4, 4);

        popup.Open();
        await Task.Delay(800);
        var presentation = root.PresentedViewController!.PopoverPresentationController!;
        var reporter = (UIPopoverPresentationControllerDelegate)presentation.Delegate!;
        root.DismissViewController(false, null);
        await Task.Delay(300);
        reporter.DidDismiss(presentation);
        Check("outside-callback", 5, 5);

        popup.Open();
        await Task.Delay(800);
        var next = root.PresentedViewController!.PopoverPresentationController!;
        var nextReporter = (UIPopoverPresentationControllerDelegate)next.Delegate!;
        popup.Close();
        await Task.Delay(800);
        nextReporter.DidDismiss(next);
        Check("duplicate-callback", 6, 6);

        popup.Open();
        popup.Handler!.DisconnectHandler();
        await Task.Delay(1300);
        Check("disconnect", 7, 7);

        Popup released = drawing ? new DrawingPopup() : new Popup();
        released.PlacementTarget = anchor;
        released.Child = new Button { Content = "Release", Width = 120, Height = 48 };
        int releases = 0;
        released.Closed += (_, _) => releases++;
        released.Open();
        await Task.Delay(800);
        released.Close();
        released.Dispose();
        await Task.Delay(900);
        Console.WriteLine($"drawing={drawing} dispose closed={releases} open={released.IsOpen}");
        if (root.PresentedViewController is not null || released.IsOpen || releases != 1)
            throw new InvalidOperationException("dispose");
    }
}
