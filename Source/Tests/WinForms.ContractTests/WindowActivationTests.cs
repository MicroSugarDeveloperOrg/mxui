using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;

namespace WinForms.ContractTests;

[TestClass, DoNotParallelize]
public sealed class WindowActivationTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TopMostModelessShowAndReshowKeepTheOwnersKeyboardFocus(bool canActivate)
        => RunOnWindowThread(() => VerifyTopMostWindow(canActivate));

    // Win32 demotes a window's owner and the owner's other owned windows when one owned window
    // leaves the topmost band. A sibling that still requests TopMost keeps it.
    [TestMethod]
    public void SiblingLeavingTheTopMostBandKeepsOtherTopMostWindows() => RunOnWindowThread(() =>
    {
        BuildApplication();
        using var owner = new MicroSugar.Mxui.Window();
        owner.Show();
        using var quiet = new MicroSugar.Mxui.Window { Owner = owner, ShowActivated = false, CanActivate = false, TopMost = true };
        using var sibling = new MicroSugar.Mxui.Window { Owner = owner, ShowActivated = false, TopMost = true };
        quiet.Show();
        sibling.Show();
        var quietHandle = quiet.GetPlatformForm()!.Handle;
        var siblingHandle = sibling.GetPlatformForm()!.Handle;
        Assert.IsTrue(IsTopMost(quietHandle));

        sibling.TopMost = false;
        Assert.IsFalse(IsTopMost(siblingHandle));
        Assert.IsTrue(IsTopMost(quietHandle), "The quiet window still requests TopMost.");
        sibling.TopMost = true;
        Assert.IsTrue(IsTopMost(siblingHandle));
        Assert.IsTrue(IsTopMost(quietHandle));
    });

    // CanActivate changes take effect while the window is shown.
    [TestMethod]
    public void CanActivateChangesTakeEffectWhileShown() => RunOnWindowThread(() =>
    {
        BuildApplication();
        using var owner = new MicroSugar.Mxui.Window();
        owner.Show();
        using var window = new MicroSugar.Mxui.Window { Owner = owner, ShowActivated = false, CanActivate = false };
        window.Show();
        var handle = window.GetPlatformForm()!.Handle;
        Assert.AreEqual((nint)3, MouseActivate(handle));
        Assert.IsTrue(HasNoActivateStyle(handle));

        window.CanActivate = true;
        Assert.AreEqual((nint)1, MouseActivate(handle), "Clicks activate without showing the window again.");
        Assert.IsFalse(HasNoActivateStyle(handle));

        window.CanActivate = false;
        Assert.AreEqual((nint)3, MouseActivate(handle));
        Assert.IsTrue(HasNoActivateStyle(handle));
    });

    private static bool IsTopMost(nint handle) => (GetWindowLongW(handle, -20) & 8) != 0;
    private static bool HasNoActivateStyle(nint handle) => (GetWindowLongW(handle, -20) & 0x08000000) != 0;
    private static nint MouseActivate(nint handle) => SendMessageW(handle, 0x21, handle, 0x02010001);

    private static void BuildApplication() =>
        ApplicationBuilder.UseMxuiApp<TestApplication>()
            .Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider())
            .UseDispatcher<MxuiDispatcher>()
            .Build();

    private static void RunOnWindowThread(Action body)
    {
        nint desktop = 0;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                const uint desktopAccess = 0x01ff;
                desktop = CreateDesktopW($"MxuiWindowActivation-{Guid.NewGuid():N}", 0, 0, 0, desktopAccess, 0);
                Assert.AreNotEqual((nint)0, desktop, "Create a non-input desktop before any window handles exist.");
                body();
            }
            catch (Exception error)
            {
                failure = error;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        var desktopClosed = desktop == 0 || CloseDesktop(desktop);
        if (failure is not null) ExceptionDispatchInfo.Throw(failure);
        Assert.IsTrue(desktopClosed, "Release the private desktop after its window thread exits.");
    }

    private static void VerifyTopMostWindow(bool canActivate)
    {
        BuildApplication();

        using var owner = new MicroSugar.Mxui.Window();
        owner.Show();
        var ownerForm = owner.GetPlatformForm()!;
        using var ownerText = new System.Windows.Forms.TextBox();
        ownerForm.Controls.Add(ownerText);
        SetActiveWindow(ownerForm.Handle);
        Assert.IsTrue(ownerText.Focus());
        Assert.AreEqual(ownerForm.Handle, GetActiveWindow());
        Assert.AreEqual(ownerText.Handle, GetFocus());

        using var window = new MicroSugar.Mxui.Window { Owner = owner, ShowActivated = false, CanActivate = canActivate, TopMost = true };
        var form = window.GetPlatformForm()!;
        using var childText = new System.Windows.Forms.TextBox();
        form.Controls.Add(childText);

        window.Show();
        VerifyNativeState(isTopMost: true);
        window.Hide();
        window.Show();
        VerifyNativeState(isTopMost: true);

        window.TopMost = false;
        VerifyNativeState(isTopMost: false);
        window.TopMost = true;
        VerifyNativeState(isTopMost: true);
        Assert.AreEqual((nint)(canActivate ? 1 : 3), SendMessageW(form.Handle, 0x21, form.Handle, 0x02010001));

        if (canActivate)
        {
            window.Activate();
            Assert.AreEqual(form.Handle, GetActiveWindow(), "A later request may activate this window.");
        }

        void VerifyNativeState(bool isTopMost)
        {
            Assert.IsTrue(form.Visible);
            Assert.AreEqual(isTopMost, (GetWindowLongW(form.Handle, -20) & 8) != 0);
            Assert.AreEqual(ownerForm.Handle, GetActiveWindow());
            Assert.AreEqual(ownerText.Handle, GetFocus());
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint CreateDesktopW(string desktop, nint device, nint devMode, uint flags, uint access, nint security);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll")] private static extern nint SetActiveWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetActiveWindow();
    [DllImport("user32.dll")] private static extern nint GetFocus();
    [DllImport("user32.dll", ExactSpelling = true)] private static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint SendMessageW(nint window, int msg, nint wParam, nint lParam);

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
