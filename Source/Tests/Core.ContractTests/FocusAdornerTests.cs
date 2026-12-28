using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard Control.FocusAdorner and AdornerLayer.DefaultFocusAdorner.</summary>
[TestClass]
public sealed class FocusAdornerTests
{
    private static int _created;
    private static DrawingDataTemplate Ring() => new(_ => { _created++; return new DrawingFocusAdorner { BorderThickness = 2 }; });
    private static void Pointer(DrawingScene scene, double x, double y)
    {
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = x, Y = y, PointerId = 0, Button = MouseButton.Left });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { X = x, Y = y, PointerId = 0, Button = MouseButton.Left });
    }
    private static IReadOnlyList<IDrawingAdorner> Adorners(DrawingScene scene, IDrawingElement target)
        => scene.Children.OfType<DrawingAdornerLayer>().SingleOrDefault()?.GetAdorners(target) ?? [];

    [TestMethod]
    public void KeyboardFocusShowsTheControlsFocusAdornerAndReleasesIt()
    {
        using var scene = new DrawingScene();
        var stack = new DrawingStack();
        var first = new DrawingButton { Width = 80, Height = 30, FocusAdorner = Ring(), DataContext = "first" };
        var second = new DrawingButton { Width = 80, Height = 30 };
        stack.Children.Add(first); stack.Children.Add(second); scene.Content = stack;
        scene.Measure(300, 200); scene.Arrange(new Rect(0, 0, 300, 200));
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(DrawingFocus.IsFocusVisible(first));
        var ring = (DrawingFocusAdorner)Adorners(scene, first).Single();
        Assert.AreSame(first, ring.AdornedElement);
        Assert.AreEqual("first", ring.DataContext);

        Pointer(scene, 10, 10); // pointer focus hides keyboard focus indication
        Assert.AreEqual(0, Adorners(scene, first).Count);
        Assert.IsTrue(ring.IsDisposed, "The template instance is framework-owned.");

        scene.OnKeyDown(new(Key.Right)); // keyboard modality again
        var again = Adorners(scene, first).Single();
        Assert.AreNotSame(ring, again);

        second.Focus(); // focus moves to a control without a focus adorner
        Assert.AreEqual(0, Adorners(scene, first).Count);
        Assert.IsTrue(((DrawingElement)again).IsDisposed);

        first.Focus();
        Assert.AreEqual(1, Adorners(scene, first).Count);
        first.FocusAdorner = null; // clearing the template withdraws it
        Assert.AreEqual(0, Adorners(scene, first).Count);
        scene.OnLostFocus(EventArgs.Empty);
    }

    [TestMethod]
    public void LayerDefaultAppliesToControlsWithoutTheirOwn()
    {
        using var scene = new DrawingScene();
        using var scope = new DrawingAdornerDecorator();
        var button = new DrawingButton { Width = 80, Height = 30 };
        scope.Child = button; scene.Content = scope;
        scene.Measure(300, 200); scene.Arrange(new Rect(0, 0, 300, 200));
        scene.OnGotFocus(EventArgs.Empty);
        Assert.AreEqual(0, scope.AdornerLayer.GetAdorners(button).Count);
        Assert.IsFalse(scene.Children.OfType<DrawingAdornerLayer>().Any(), "No template: no scene layer is created.");

        scope.AdornerLayer.DefaultFocusAdorner = Ring(); // e.g. a theme style on the layer
        Assert.AreEqual(1, scope.AdornerLayer.GetAdorners(button).Count);
        var own = Ring(); button.FocusAdorner = own;
        Assert.AreEqual(1, scope.AdornerLayer.GetAdorners(button).Count, "The control's own template replaces the default.");
        scope.AdornerLayer.DefaultFocusAdorner = null;
        Assert.AreEqual(1, scope.AdornerLayer.GetAdorners(button).Count);
        scene.OnLostFocus(EventArgs.Empty);
        Assert.AreEqual(0, scope.AdornerLayer.GetAdorners(button).Count, "The window losing focus hides it.");
        scope.Child = null; button.Dispose();
    }

    [TestMethod]
    public void NoTemplatesMeansNoAdornerWork()
    {
        using var scene = new DrawingScene();
        var button = new DrawingButton { Width = 80, Height = 30 };
        scene.Content = button; scene.Measure(300, 200); scene.Arrange(new Rect(0, 0, 300, 200));
        var before = _created;
        scene.OnGotFocus(EventArgs.Empty); scene.OnKeyDown(new(Key.Tab));
        Assert.AreEqual(before, _created);
        Assert.IsFalse(scene.Children.OfType<DrawingAdornerLayer>().Any());
        scene.OnLostFocus(EventArgs.Empty);
    }
}
