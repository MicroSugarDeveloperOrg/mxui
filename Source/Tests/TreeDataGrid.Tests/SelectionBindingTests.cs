using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed partial class SelectionBindingTests
{
    [TestMethod]
    public void SelectionBindingsAreReplaceablePerOwner()
    {
        Verify(new DrawingListBox(), Key.Down, DrawingListBox.MoveDownCommand);
        Verify(new DrawingTreeView(), Key.Down, DrawingListBox.MoveDownCommand);
        Verify(new DrawingTreeDataGrid(), Key.Down, DrawingListBox.MoveDownCommand);
        Verify(new DrawingDataGrid(), Key.F2, DrawingDataGrid.BeginEditCommand);
        Verify(new DrawingCalendar(), Key.Down, DrawingListBox.MoveDownCommand);
        Verify(new DrawingMultiSelect(), Key.F4, DrawingMultiSelect.TogglePopupCommand);
        Verify(new DrawingTabControl(), Key.Tab, DrawingTabControl.CycleTabCommand, ModifierKeys.Cmd);
    }

    private static void Verify(DrawingElement control, Key original, RoutedCommand command,
        ModifierKeys modifiers = ModifierKeys.None)
    {
        using var owner = control;
        var enabled = true;
        var calls = new List<Key>();
        control.CommandBindings.Add(new(command, (_, e) =>
        {
            calls.Add(e.Key!.Key);
            e.Handled = true;
        }, (_, e) => e.CanExecute = enabled));
        void Press(Key key, ModifierKeys keys, bool handled)
        {
            var input = new KeyEventArgs(key, keys);
            control.OnKeyDown(input);
            Assert.AreEqual(handled, input.Handled, control.GetType().Name);
        }
        Press(original, modifiers, true);
        control.InputBindings.Clear();
        Press(original, modifiers, false);
        control.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8, GestureModifiers.Primary), Command = command });
        Press(Key.F8, ModifierKeys.Cmd, true);
        enabled = false;
        Press(Key.F8, ModifierKeys.Ctrl, false);
        enabled = true;
        control.InputBindings.ResetToDefaults();
        Press(Key.F8, ModifierKeys.Cmd, false);
        Press(original, modifiers, true);
        CollectionAssert.AreEqual(new[] { original, Key.F8, original }, calls);
    }
}
