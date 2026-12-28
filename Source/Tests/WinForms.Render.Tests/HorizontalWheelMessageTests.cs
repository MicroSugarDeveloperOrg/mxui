using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.WinForms;

namespace WinForms.Render.Tests;

[TestClass]
public sealed class HorizontalWheelMessageTests
{
    private const int HorizontalWheel = 0x020E;

    [TestMethod]
    [DataRow(120, true)]
    [DataRow(-120, false)]
    [DataRow(30, true)]
    public void HorizontalWheelPreservesAxisLocationAndNativeFallback(int delta, bool consume)
    {
        using var control = new WheelControl();
        var screen = control.PointToScreen(new System.Drawing.Point(-5, 8));
        var position = (nint)((screen.Y << 16) | (ushort)screen.X);
        var wheelAndShift = (nint)((delta << 16) | 4);
        var received = new List<PointerEventArgs>();
        using var input = new WinFormsPointerInput(control, args =>
        {
            received.Add(args);
            args.Handled = consume;
        });

        SendMessage(control.Handle, HorizontalWheel, wheelAndShift, position);
        Assert.HasCount(1, received);
        var pointer = received[0];
        Assert.AreEqual(PointerPhase.WheelChanged, pointer.Phase);
        Assert.AreEqual(PointerDeviceType.Mouse, pointer.Device);
        Assert.AreEqual((double)-delta, pointer.DeltaX);
        Assert.IsNull(pointer.DeltaY);
        Assert.AreEqual(ModifierKeys.Shift, pointer.Modifiers & ModifierKeys.Shift);
        Assert.AreEqual(-5 / (control.DeviceDpi / 96d), pointer.X);
        Assert.AreEqual(8 / (control.DeviceDpi / 96d), pointer.Y);
        Assert.AreEqual(consume ? 0 : 1, control.DefaultWheelCalls);
    }

    private sealed class WheelControl : Control
    {
        internal int DefaultWheelCalls { get; private set; }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == HorizontalWheel) DefaultWheelCalls++;
            base.WndProc(ref message);
        }
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
}
