using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;
using MxuiWindow = MicroSugar.Mxui.Window;

namespace WinForms.ContractTests;

/// <summary>Dialogs and nested waits on real windows with a running message loop.</summary>
[TestClass, DoNotParallelize]
public sealed class WindowDialogNativeTests
{
    [TestMethod]
    [Timeout(60000)]
    public void ADialogDisablesTheOtherWindowsAndGivesThemBack() => RunLoop(async main =>
    {
        using var other = new MxuiWindow(); other.Show();
        using var dialog = new MxuiWindow { Width = 200, Height = 120 };
        var closed = dialog.ShowDialogAsync<string>(main);
        Assert.IsFalse(IsWindowEnabled(Handle(main))); Assert.IsFalse(IsWindowEnabled(Handle(other))); Assert.IsTrue(IsWindowEnabled(Handle(dialog)));
        Assert.AreEqual(Handle(dialog), GetActiveWindow());

        // What Windows sends when the user clicks a disabled window. Only the owner would be handled by Windows itself.
        SetActiveWindow(0);
        Assert.AreEqual((nint)1, SendMessageW(Handle(other), 0x20, Handle(other), 0x201 << 16 | 0xFFFE));
        Assert.AreEqual(Handle(dialog), GetActiveWindow(), "Clicking a blocked window activates the dialog.");

        var ownerEnabledBeforeDestruction = false;
        dialog.GetPlatformForm()!.HandleDestroyed += (_, _) => ownerEnabledBeforeDestruction = IsWindowEnabled(Handle(main));
        dialog.Close("done");
        Assert.AreEqual("done", await closed);
        Assert.IsTrue(ownerEnabledBeforeDestruction);
        Assert.IsTrue(IsWindowEnabled(Handle(main))); Assert.IsTrue(IsWindowEnabled(Handle(other)));
        Assert.AreEqual(Handle(main), GetActiveWindow(), "The owner becomes active again.");
    });

    [TestMethod]
    [Timeout(60000)]
    public void ARecreatedNativeWindowStaysBlocked() => RunLoop(async main =>
    {
        using var dialog = new MxuiWindow();
        var closed = dialog.ShowDialogAsync(main); var before = Handle(main);
        main.ShowInTaskbar = false;
        Assert.AreNotEqual(before, Handle(main)); Assert.IsFalse(IsWindowEnabled(Handle(main)));
        dialog.Close(); await closed;
        Assert.IsTrue(IsWindowEnabled(Handle(main)));
    });

    [TestMethod]
    [Timeout(60000)]
    public void AWindowTheApplicationDisabledStaysDisabled() => RunLoop(async main =>
    {
        using var other = new MxuiWindow(); other.Show(); other.GetPlatformForm()!.Enabled = false;
        using var dialog = new MxuiWindow();
        var closed = dialog.ShowDialogAsync(main); dialog.Close(); await closed;
        Assert.IsFalse(IsWindowEnabled(Handle(other)));
    });

    [TestMethod]
    [Timeout(60000)]
    public void PushFrameReturnsAfterTheDialogClosedAndKeepsHandlingEvents() => RunLoop(main =>
    {
        var dispatcher = MxuiApplication.SharedApplication!.Dispatcher; var order = new List<string>();
        Assert.IsTrue(dispatcher.SupportsNestedFrames());
        using var dialog = new MxuiWindow(); var frame = new DispatcherFrame();
        dialog.Closed += (_, _) => { order.Add("closed"); frame.Continue = false; };
        dispatcher.Post(() => { order.Add("posted"); dialog.Close(); });
        _ = dialog.ShowDialogAsync(main);
        dispatcher.PushFrame(frame); order.Add("returned");
        CollectionAssert.AreEqual(new[] { "posted", "closed", "returned" }, order);
        return Task.CompletedTask;
    });

    [TestMethod]
    [Timeout(60000)]
    public void AnotherThreadCanEndAnIdleWait() => RunLoop(main =>
    {
        var frame = new DispatcherFrame();
        new Thread(() => { Thread.Sleep(200); frame.Continue = false; }).Start();
        MxuiApplication.SharedApplication!.Dispatcher.PushFrame(frame);
        return Task.CompletedTask;
    });

    [TestMethod]
    [Timeout(60000)]
    public void ExitingTheApplicationEndsTheWaitAndTheOuterLoop()
    {
        var returned = false;
        RunLoop(main =>
        {
            var dispatcher = MxuiApplication.SharedApplication!.Dispatcher;
            dispatcher.Post(System.Windows.Forms.Application.Exit);
            dispatcher.PushFrame(new DispatcherFrame()); returned = true;
            return Task.CompletedTask;
        }, exits: true);
        Assert.IsTrue(returned);
    }

    private static nint Handle(MxuiWindow window) => window.GetPlatformForm()!.Handle;

    // exits: the test ends the loop itself; RunLoop returning proves that the outer loop ended too.
    internal static void RunLoop(Func<MxuiWindow, Task> test, bool exits = false)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                ApplicationBuilder.UseMxuiApp<TestApplication>().Use(() => new ApplicationLifeCycle())
                    .UseViewHandler(() => new ViewHandlerProvider()).UseDispatcher<MxuiDispatcher>().Build();
                using var main = new MxuiWindow { Width = 300, Height = 200 };
                main.Show();
                main.GetPlatformForm()!.BeginInvoke(async () =>
                {
                    try { await test(main); }
                    catch (Exception error) { failure = error; }
                    finally { if (!exits || failure is not null) System.Windows.Forms.Application.ExitThread(); }
                });
                System.Windows.Forms.Application.Run();
            }
            catch (Exception error) { failure ??= error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowEnabled(nint window);
    [DllImport("user32.dll")] private static extern nint GetActiveWindow();
    [DllImport("user32.dll")] private static extern nint SetActiveWindow(nint window);
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);
}
