using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class DrawingChartInteractionTests
{
    [TestMethod]
    public void GesturesParseFormatAndRejectAmbiguousModifiers()
    {
        var gesture = PointerGesture.Parse("Primary+LeftDrag");
        Assert.AreEqual(PointerGestureAction.Drag, gesture.Action); Assert.AreEqual(MouseButton.Left, gesture.Button); Assert.AreEqual(GestureModifiers.Primary, gesture.Modifiers);
        Assert.AreEqual("Primary+LeftDrag", gesture.ToString());
        Assert.AreEqual(gesture, PointerGesture.Parse(gesture.ToString()));
        Assert.IsNull(PointerGesture.Parse("Any+RightDrag").Modifiers);
        Assert.AreEqual(PointerGestureAction.Wheel, PointerGesture.Parse("Wheel").Action);
        Assert.AreEqual(GestureModifiers.Shift | GestureModifiers.Alt, PointerGesture.Parse("Shift+Alt+MiddleClick").Modifiers);
        Assert.AreEqual(new KeyGesture(Key.Home, GestureModifiers.Primary), KeyGesture.Parse("Primary+Home"));
        Assert.AreEqual("Primary+Home", KeyGesture.Parse("Primary+Home").ToString());
        Assert.AreEqual(new KeyGesture(Key.C, ModifierKeys.Ctrl), KeyGesture.Parse("Ctrl+C"));
        Assert.ThrowsExactly<FormatException>(() => KeyGesture.Parse("Primary+Ctrl+C"));
        Assert.ThrowsExactly<FormatException>(() => PointerGesture.Parse("Shift+Shift+LeftDrag"));
        Assert.ThrowsExactly<FormatException>(() => PointerGesture.Parse("LeftHover"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new KeyGesture(Key.Home, GestureModifiers.Primary | GestureModifiers.Ctrl));
    }
}
