using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.WinForms;

namespace WinForms.ContractTests;

[TestClass]
public class WindowIconMappingTests
{
    [TestMethod]
    public void DefaultIconSurvivesWindowMappingAndCustomIconChanges() => Sta(() =>
    {
        _ = ApplicationBuilder.UseMxuiApp<TestApplication>()
            .Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider())
            .UseDispatcher<MxuiDispatcher>()
            .Build();

        using var probe = new Form();
        var defaultIcon = probe.Icon!;
        using var window = new MicroSugar.Mxui.Window();
        var handler = (WindowHandler)window.Handler!;
        Icon? iconAtDisconnect = null;
        try
        {
            var form = ((PlatformView<Form>)handler.PlatformView!).View!;
            Assert.AreSame(defaultIcon, form.Icon);
            Assert.AreNotEqual(nint.Zero, defaultIcon.Handle);
            form.ShowIcon = false;
            form.ShowIcon = true; // 强制 WinForms 再次读取默认图标，覆盖跨屏消息中的关键路径。

            using var bytes = new MemoryStream();
            SystemIcons.Application.Save(bytes);
            window.Icon = ImageSource.FromBytes(bytes.ToArray());
            var mappedIcon = form.Icon!;
            Assert.AreNotSame(defaultIcon, mappedIcon);
            Assert.AreNotEqual(nint.Zero, mappedIcon.Handle);
            Assert.AreNotEqual(nint.Zero, defaultIcon.Handle);

            window.Icon = null;
            Assert.AreSame(defaultIcon, form.Icon);
            Assert.ThrowsExactly<ObjectDisposedException>(() => _ = mappedIcon.Handle);
            Assert.AreNotEqual(nint.Zero, defaultIcon.Handle);

            window.Icon = ImageSource.FromBytes(bytes.ToArray());
            iconAtDisconnect = form.Icon!;
            Assert.AreNotEqual(nint.Zero, iconAtDisconnect.Handle);
        }
        finally
        {
            ((IViewHandler)handler).DisconnectHandler();
        }
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = iconAtDisconnect!.Handle);
        Assert.AreNotEqual(nint.Zero, defaultIcon.Handle);
    });

    [TestMethod]
    public void FloatingOwnerMapsAndCanDetachWithoutClosingItsOwner() => Sta(() =>
    {
        ApplicationBuilder.UseMxuiApp<TestApplication>().Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider()).UseDispatcher<MxuiDispatcher>().Build();
        using var owner = new MicroSugar.Mxui.Window(); using var floating = new MicroSugar.Mxui.Window { Owner = owner };
        var form = ((PlatformView<Form>)floating.Handler!.PlatformView!).View!;
        var ownerForm = ((PlatformView<Form>)owner.Handler!.PlatformView!).View!;
        Assert.AreSame(ownerForm, form.Owner); Assert.IsTrue(((INativeWindowOwner)floating.Handler!).HasNativeOwner);
        floating.Owner = null; Assert.IsNull(form.Owner); Assert.IsFalse(((INativeWindowOwner)floating.Handler!).HasNativeOwner); Assert.IsFalse(ownerForm.IsDisposed);
        floating.Owner = owner; Assert.AreSame(ownerForm, form.Owner);
    });

    [TestMethod]
    public void MoveOverlayDoesNotActivateAndDetachesBorrowedContentOnDisposal() => Sta(() =>
    {
        ApplicationBuilder.UseMxuiApp<TestApplication>().Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider()).UseDispatcher<MxuiDispatcher>().Build();
        using var owner = new MicroSugar.Mxui.Window(); using var content = new MicroSugar.Mxui.Panel();
        var form = ((PlatformView<Form>)owner.Handler!.PlatformView!).View!;
        form.Show(); form.Activate();
        var active = Form.ActiveForm;
        var child = (Control)content.Handler!.PlatformView!.View!;
        using (var lease = ((INativeWindowOverlayHost)owner.Handler).ShowOverlay(content, new MicroSugar.Mxui.Rect(40,60,100,100)))
        {
            Assert.AreSame(active,Form.ActiveForm, $"The overlay must not change the active window: before={active?.Handle}, after={Form.ActiveForm?.Handle}, owner={form.Handle}, overlay={child.FindForm()?.Handle}.");
            Assert.IsInstanceOfType<Form>(child.Parent);
            Assert.IsFalse(child.IsDisposed);
        }
        Assert.IsNull(child.Parent); Assert.IsFalse(child.IsDisposed);
        form.Close();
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

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
