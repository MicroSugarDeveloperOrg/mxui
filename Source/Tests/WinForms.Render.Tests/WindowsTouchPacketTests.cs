using System.Runtime.InteropServices;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.WinForms;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WindowsTouchPacketTests
{
    [TestMethod]
    public void NativeTouchPacketPreservesOptionalMasksDpiAndReleasedButton()
    {
        var info = new WinFormsPointerInput.PointerInfo { Type = 2, Id = 23, Time = 4321 };
        var touch = new WinFormsPointerInput.TouchInfo { Mask = 5, Pressure = 768, Contact = new() { Left = 0, Top = 0, Right = 24, Bottom = 16 } };
        var args = WinFormsPointerInput.Map(info, touch, null, PointerPhase.Released, -10, 30, 2, MouseButton.Left, ModifierKeys.Ctrl);
        Assert.AreEqual(PointerDeviceType.Touch, args.Device); Assert.AreEqual(23, args.PointerId);
        Assert.AreEqual(MouseButton.Left, args.Button); Assert.AreEqual(-10d, args.X); Assert.AreEqual(30d, args.Y);
        Assert.AreEqual(.75d, args.Pressure); Assert.AreEqual(12d, args.ContactWidth); Assert.AreEqual(8d, args.ContactHeight);
        Assert.AreEqual(4321d, args.Timestamp); Assert.AreEqual(ModifierKeys.Ctrl, args.Modifiers);
        touch.Mask = 0;
        args = WinFormsPointerInput.Map(info, touch, null, PointerPhase.Moved, 0, 0, 1, MouseButton.Left, 0);
        Assert.AreEqual(MouseButton.None, args.Button); Assert.IsNull(args.Pressure); Assert.IsNull(args.ContactWidth); Assert.IsNull(args.ContactHeight);
    }
    [TestMethod]
    public void NativePenPacketPreservesEraserTiltAndPressure()
    {
        var info = new WinFormsPointerInput.PointerInfo { Type = 3, Id = 29 };
        var pen = new WinFormsPointerInput.PenInfo { Flags = 4, Mask = 15, Pressure = 1024, Rotation = 270, TiltX = -35, TiltY = 20 };
        var args = WinFormsPointerInput.Map(info, null, pen, PointerPhase.Pressed, 20, 20, 1.5, MouseButton.Right, 0);
        Assert.AreEqual(PointerDeviceType.Eraser, args.Device); Assert.AreEqual(MouseButton.Right, args.Button);
        Assert.AreEqual(1d, args.Pressure); Assert.AreEqual(270d, args.Twist); Assert.AreEqual(-35d, args.TiltX); Assert.IsNull(args.ContactWidth);
        pen.Mask = 0; args = WinFormsPointerInput.Map(info, null, pen, PointerPhase.Moved, 20, 20, 1, 0, 0);
        Assert.IsNull(args.Pressure); Assert.IsNull(args.Twist); Assert.IsNull(args.TiltX);
    }
    [TestMethod]
    public void NativeStructuresMatchWin32LayoutAndOnlyPromotedMouseIsFiltered()
    {
        Assert.AreEqual(IntPtr.Size == 8 ? 96 : 88, Marshal.SizeOf<WinFormsPointerInput.PointerInfo>());
        Assert.AreEqual(IntPtr.Size == 8 ? 144 : 136, Marshal.SizeOf<WinFormsPointerInput.TouchInfo>());
        Assert.AreEqual(IntPtr.Size == 8 ? 120 : 112, Marshal.SizeOf<WinFormsPointerInput.PenInfo>());
        Assert.IsTrue(WinFormsPointerInput.IsPromotedMouse(0x0201, 0xFF515780));
        Assert.IsTrue(WinFormsPointerInput.IsPromotedMouse(0x0200, 0xFF515700));
        Assert.IsFalse(WinFormsPointerInput.IsPromotedMouse(0x0201, 0));
        Assert.IsFalse(WinFormsPointerInput.IsPromotedMouse(0x0246, 0xFF515780));
    }
}
