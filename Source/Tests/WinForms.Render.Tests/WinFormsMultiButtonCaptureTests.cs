using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;

namespace WinForms.Render.Tests;

/// <summary>Releasing one mouse button while another still holds the press keeps the implicit capture
/// (WPF, Avalonia). WinForms' Control.WmMouseUp releases capture on every button-up; that must not cancel the
/// remaining press.</summary>
[TestClass]
public sealed class WinFormsMultiButtonCaptureTests
{
    private const int MouseMove = 0x0200, LeftDown = 0x0201, LeftUp = 0x0202, RightDown = 0x0204, RightUp = 0x0205;
    private const int MiddleDown = 0x0207, MiddleUp = 0x0208, CancelMode = 0x001F;
    private const nint Left = 0x1, Right = 0x2, Middle = 0x10;

    [TestMethod]
    public void ReleasingASecondaryButtonKeepsThePrimaryDragAndCapture()
    {
        using var control = new Control();
        _ = control.Handle;
        var input = new WinFormsSurfaceInput(control);
        var target = new Recorder();
        using var binding = input.BindInput(target, _ => { }, _ => { });

        Send(control, LeftDown, Left, 10, 10);
        Send(control, RightDown, Left | Right, 12, 10);
        Send(control, RightUp, Left, 14, 10);
        Assert.IsTrue(control.Capture, "The left button still holds the press, so the surface keeps mouse capture.");
        Send(control, MouseMove, Left, 40, 10);
        Send(control, LeftUp, 0, 60, 10);

        CollectionAssert.AreEqual(new[] { "Pressed Left", "Pressed Right", "Released Right", "Moved None", "Released Left" }, target.Events,
            string.Join(", ", target.Events));
        Assert.IsFalse(control.Capture, "Capture ends with the last button.");
    }

    [TestMethod]
    public void ReleasingThePrimaryFirstKeepsTheSecondaryPress()
    {
        using var control = new Control();
        _ = control.Handle;
        var input = new WinFormsSurfaceInput(control);
        var target = new Recorder();
        using var binding = input.BindInput(target, _ => { }, _ => { });

        Send(control, LeftDown, Left, 10, 10);
        Send(control, MiddleDown, Left | Middle, 10, 10);
        Send(control, LeftUp, Middle, 10, 10);
        Assert.IsTrue(control.Capture);
        Send(control, MiddleUp, 0, 10, 10);

        CollectionAssert.AreEqual(new[] { "Pressed Left", "Pressed Middle", "Released Left", "Released Middle" }, target.Events,
            string.Join(", ", target.Events));
    }

    [TestMethod]
    public void CancelModeStillCancelsAPressThatHoldsCapture()
    {
        using var control = new Control();
        _ = control.Handle;
        var input = new WinFormsSurfaceInput(control);
        var target = new Recorder();
        using var binding = input.BindInput(target, _ => { }, _ => { });

        Send(control, LeftDown, Left, 10, 10);
        Send(control, RightDown, Left | Right, 10, 10);
        Send(control, CancelMode, 0, 0, 0);
        control.Capture = false;

        CollectionAssert.AreEqual(new[] { "Pressed Left", "Pressed Right", "Cancelled None" }, target.Events, string.Join(", ", target.Events));
    }

    private static void Send(Control control, int message, nint buttons, int x, int y) =>
        SendMessage(control.Handle, message, buttons, (nint)((y << 16) | (ushort)x));

    private sealed class Recorder : IPointerTarget
    {
        internal List<string> Events { get; } = [];
        public event EventHandler<PointerEventArgs>? PointerPressed { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerMoved { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerReleased { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerEntered { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerExited { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerWheelChanged { add { } remove { } }
        public void OnPointerPressed(PointerEventArgs? e = null) => Events.Add("Pressed " + e!.Button);
        public void OnPointerMoved(PointerEventArgs? e = null) => Events.Add("Moved " + e!.Button);
        public void OnPointerReleased(PointerEventArgs? e = null) => Events.Add("Released " + e!.Button);
        public void OnPointerEntered(PointerEventArgs? e = null) { }
        public void OnPointerExited(PointerEventArgs? e = null) { }
        public void OnPointerWheelChanged(PointerEventArgs? e = null) { }
        public void OnPointerCancelled(PointerEventArgs? e = null) => Events.Add("Cancelled " + e!.Button);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
}
