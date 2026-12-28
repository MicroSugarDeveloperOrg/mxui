using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed partial class SelectionBindingTests
{
    [TestMethod]
    public void CalendarCancelAndHandledPreventDefaultAndAllowRetry()
    {
        using var calendar = new DrawingCalendar();
        var date = new DateTime(2026, 12, 12);
        var calls = 0;
        calendar.SelectionRequested += (_, e) =>
        {
            Assert.AreEqual(date, e.Item);
            Assert.AreEqual(ModifierKeys.Cmd, e.Modifiers);
            e.Cancel = ++calls == 1;
            e.Handled = calls == 2;
        };
        Assert.IsFalse(calendar.SelectDateGesture(date, ModifierKeys.Cmd));
        Assert.IsFalse(calendar.SelectDateGesture(date, ModifierKeys.Cmd));
        Assert.IsNull(calendar.SelectedDate);
        Assert.IsTrue(calendar.SelectDateGesture(date, ModifierKeys.Cmd));
        Assert.AreEqual(date, calendar.SelectedDate);
    }

    private sealed class ProbeList : DrawingListBox
    {
        public KeyEventArgs? Input { get; private set; }
        protected override void HandleKey(KeyEventArgs e)
        {
            Input = e;
            base.HandleKey(e);
        }
    }

    [TestMethod]
    public void RemappedListNavigationPreservesActualEventInVirtualHook()
    {
        using var scene = new DrawingScene(null);
        using var list = new ProbeList { ItemsSource = new[] { "A", "B" } };
        scene.Content = list;
        scene.OnLoaded();
        scene.Arrange(new Rect(0, 0, 320, 200));
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(list.Focus());
        list.Select(0);
        list.InputBindings.Clear();
        list.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8), Command = DrawingListBox.MoveDownCommand });
        var input = new KeyEventArgs(Key.F8);
        list.OnKeyDown(input);
        Assert.AreSame(input, list.Input);
        Assert.IsTrue(input.Handled);
        Assert.AreEqual(Key.F8, input.Key);
        Assert.AreEqual(1, list.SelectedIndex);
        Assert.AreSame(ApplicationCommands.SelectAll, DrawingListBox.SelectAllCommand);
        Assert.AreSame(ApplicationCommands.Copy, DrawingDataGrid.CopyCommand);
        Assert.AreSame(ApplicationCommands.Paste, DrawingDataGrid.PasteCommand);
    }
}
