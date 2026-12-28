using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class EditingBindingTests
{
    [TestMethod, DataRow(ModifierKeys.Ctrl), DataRow(ModifierKeys.Cmd)]
    public void AnEditorCanYieldOrRebindItsOwnReservedKey(ModifierKeys primary)
    {
        using var scene = new DrawingScene(null);
        using var box = new DrawingTextBox { Text = "abcd" };
        scene.Content = box;
        scene.OnLoaded();
        scene.Arrange(new Rect(0, 0, 320, 200));
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(box.Focus());
        var count = 0;
        using (box.RegisterKeyReservation(_ => { count++; return true; }))
        {
            scene.OnKeyDown(new(Key.A, primary));
            Assert.AreEqual(1, count);
            Assert.AreEqual(0, box.Selection.Length);
            box.InputBindings.Clear();
            box.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8), Command = ApplicationCommands.SelectAll });
            scene.OnKeyDown(new(Key.F8));
            Assert.AreEqual(4, box.Selection.Length);
        }
        box.InputBindings.ResetToDefaults();
        var intercepted = false;
        var enabled = false;
        box.CommandBindings.Add(new(ApplicationCommands.SelectAll, (_, e) =>
        {
            Assert.AreEqual(primary, e.Key!.Modifiers);
            intercepted = true;
        }, (_, e) => e.CanExecute = enabled));
        scene.OnKeyDown(new(Key.A, primary));
        Assert.IsFalse(intercepted);
        enabled = true;
        scene.OnKeyDown(new(Key.A, primary));
        Assert.IsTrue(intercepted);
    }

    [TestMethod]
    public void SelectableTextAndSoftKeyboardDefaultsAreReplaceable()
    {
        Verify(new DrawingTextBlock(), ApplicationCommands.SelectAll, Key.A, ModifierKeys.Cmd);
        Verify(new DrawingSoftKeyboard(), DrawingSoftKeyboard.DismissCommand, Key.Escape, ModifierKeys.None);

        static void Verify(DrawingElement control, RoutedCommand action, Key key, ModifierKeys modifiers)
        {
            using var owner = control;
            var enabled = true;
            var count = 0;
            owner.CommandBindings.Add(new(action, (_, e) => { count++; e.Handled = true; }, (_, e) => e.CanExecute = enabled));
            owner.OnKeyDown(new(key, modifiers));
            Assert.AreEqual(1, count);
            owner.InputBindings.Clear();
            owner.OnKeyDown(new(key, modifiers));
            Assert.AreEqual(1, count);
            owner.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8), Command = action });
            owner.OnKeyDown(new(Key.F8));
            Assert.AreEqual(2, count);
            enabled = false;
            owner.OnKeyDown(new(Key.F8));
            Assert.AreEqual(2, count);
            enabled = true;
            owner.InputBindings.ResetToDefaults();
            owner.OnKeyDown(new(key, modifiers));
            Assert.AreEqual(3, count);
        }
    }

    [TestMethod, DoNotParallelize]
    public void AppleGesturesMoveByWordAndLineAndDeleteByWord()
    {
        var previous = KeyboardConventions.Current;
        try
        {
            KeyboardConventions.Current = KeyboardConvention.Apple;
            using var scene = new DrawingScene(null);
            using var box = new DrawingTextBox { Text = "alpha beta" };
            scene.Content = box;
            scene.OnLoaded();
            scene.Arrange(new Rect(0, 0, 320, 200));
            scene.OnGotFocus(EventArgs.Empty);
            Assert.IsTrue(box.Focus());
            scene.OnKeyDown(new(Key.Right, ModifierKeys.Cmd));
            Assert.AreEqual(10, box.CaretPosition.TextPosition);
            scene.OnKeyDown(new(Key.Left, ModifierKeys.Alt));
            Assert.AreEqual(6, box.CaretPosition.TextPosition);
            scene.OnKeyDown(new(Key.Left, ModifierKeys.Cmd));
            Assert.AreEqual(0, box.CaretPosition.TextPosition);
            scene.OnKeyDown(new(Key.Right, ModifierKeys.Cmd));
            scene.OnKeyDown(new(Key.Back, ModifierKeys.Alt));
            Assert.AreEqual("alpha ", box.Text);
        }
        finally { KeyboardConventions.Current = previous; }
    }
}
