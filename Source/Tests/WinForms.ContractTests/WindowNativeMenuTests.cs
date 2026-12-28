using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;

namespace WinForms.ContractTests;

/// <summary>Standard NativeMenu on WinForms: a native MenuStrip at the top of the client area.</summary>
[TestClass]
public class WindowNativeMenuTests
{
    [TestMethod]
    public void NativeMenuBecomesAMenuStripAndFollowsChanges() => Sta(() =>
    {
        _ = ApplicationBuilder.UseMxuiApp<TestApplication>()
            .Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider())
            .UseDispatcher<MxuiDispatcher>()
            .Build();
        using var window = new MicroSugar.Mxui.Window { Width = 400, Height = 300 };
        var handler = (WindowHandler)window.Handler!;
        try
        {
            var form = ((PlatformView<Form>)handler.PlatformView!).View!;
            var clientBefore = window.ClientHeight;
            var opened = 0;
            var file = new TrayMenuItem("File");
            file.Items.Add(new TrayMenuItem("Open", new Run(() => opened++)));
            file.Items.Add(new TrayMenuSeparator());
            file.Items.Add(new TrayMenuItem("Exit"));
            var menu = new NativeMenu(); menu.Items.Add(file);
            window.NativeMenu = menu;

            var strip = form.MainMenuStrip;
            Assert.IsNotNull(strip, "The window gets a native MenuStrip.");
            Assert.AreEqual("File", strip.Items[0].Text);
            var fileItem = (ToolStripMenuItem)strip.Items[0];
            Assert.AreEqual(3, fileItem.DropDownItems.Count);
            Assert.IsInstanceOfType<ToolStripSeparator>(fileItem.DropDownItems[1]);
            fileItem.DropDownItems[0].PerformClick();
            Assert.AreEqual(1, opened, "Clicking runs the item's command.");
            Assert.IsTrue(window.ClientHeight < clientBefore, "The menu bar is excluded from the client size Core lays out.");

            menu.Items.Add(new TrayMenuItem("Help"));
            Assert.AreEqual(2, form.MainMenuStrip!.Items.Count, "Item changes refresh the native menu.");
            file.Text = "Datei";
            Assert.AreEqual("Datei", form.MainMenuStrip!.Items[0].Text);

            window.NativeMenu = null;
            Assert.IsNull(form.MainMenuStrip);
            Assert.AreEqual(clientBefore, window.ClientHeight, 0.5, "Removing the menu restores the client size.");
        }
        finally
        {
            ((IViewHandler)handler).DisconnectHandler();
        }
    });

    private static void Sta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception e) { failure = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class Run(Action action) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
