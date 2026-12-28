using System.Runtime.ExceptionServices;
using System.Linq;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;

namespace WinForms.ContractTests;

[TestClass]
public class WindowModalRegistrationTests
{
    [TestMethod]
    public void ModalWindowIsRegisteredWhileVisibleAndRemovedWhenTheDialogReturns() => Sta(() =>
    {
        var application = CreateApplication();
        using var dialog = new MicroSugar.Mxui.Window();
        var form = dialog.GetPlatformForm()!;
        bool registeredDuringLoad = false;
        bool registeredWhileVisible = false;
        form.Load += (_, _) =>
        {
            registeredDuringLoad = application.Windows.All.Contains(dialog);
            form.BeginInvoke((Action)(() =>
            {
                registeredWhileVisible = form.Visible && application.Windows.All.Contains(dialog);
                form.DialogResult = DialogResult.OK;
            }));
        };

        Assert.IsFalse(application.Windows.All.Contains(dialog));
        Assert.AreEqual(true, dialog.ShowDialog());
        Assert.IsTrue(registeredDuringLoad);
        Assert.IsTrue(registeredWhileVisible);
        Assert.IsFalse(application.Windows.All.Contains(dialog));
    });

    [TestMethod]
    public void NativeRejectionPreservesAnExistingModelessRegistration() => Sta(() =>
    {
        var application = CreateApplication();
        using var window = new MicroSugar.Mxui.Window();
        window.Show();
        try
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => window.ShowDialog());
            Assert.IsTrue(application.Windows.All.Contains(window));
        }
        finally
        {
            window.Close();
        }
        Assert.IsFalse(application.Windows.All.Contains(window));
    });

    private static IMxuiApplication CreateApplication()
    {
        ApplicationBuilder.UseMxuiApp<TestApplication>()
            .Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider())
            .UseDispatcher<MxuiDispatcher>()
            .Build();
        return MxuiApplication.SharedApplication!;
    }

    private static void Sta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
