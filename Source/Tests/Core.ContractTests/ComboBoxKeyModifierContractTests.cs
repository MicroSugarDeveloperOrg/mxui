using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ComboBoxKeyModifierContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private sealed class Mounted : IDisposable
    {
        internal readonly DrawingScene Scene = new() { AnimationsEnabled = false };
        internal readonly DrawingComboBox Box;
        private readonly IDisposable _styles;
        internal Mounted(int mode)
        {
            _styles = AntDesignStyles.Attach(Scene);
            Box = mode == 2 ? new DrawingAutoCompleteBox() : new DrawingComboBox { IsEditable = mode == 1, IsSearchEnabled = mode == 3 };
            Box.Width = 320; Box.ItemsSource = new[] { "Alpha", "Alpine", "Beta" }; Box.SelectedIndex = 0;
            Scene.Content = Box; Scene.Measure(1280, 840); Scene.Arrange(new Rect(0, 0, 1280, 840));
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); FocusOwner(); Box.IsDropDownOpen = false;
        }
        internal void FocusOwner()
        { if (Box.IsEditable) Box.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox").Focus(); else Box.Focus(); }
        public void Dispose() { Scene.Content = null; Box.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod]
    [DataRow(0, false), DataRow(0, true), DataRow(1, false), DataRow(1, true), DataRow(2, false), DataRow(2, true)]
    [DataRow(3, false), DataRow(3, true)]
    public void ModifiedChordsRemainUnhandledWithoutChangingPopupSelectionTextOrFocus(int mode, bool open)
    {
        using var m = new Mounted(mode); m.Box.IsDropDownOpen = open;
        if (open && m.Box.IsSearchEnabled) m.Box.SearchText = "Al";
        if (open && !m.Box.IsEditable) m.Box.DropDownList.Focus();
        var focus = m.Scene.FocusedElement; var text = m.Box.Text; var query = m.Box.SearchText; var selected = m.Box.SelectedItem;
        foreach (var (key, modifiers) in new[] { (Key.F4, ModifierKeys.Alt), (Key.F4, ModifierKeys.Ctrl),
            (Key.F4, ModifierKeys.Shift), (Key.F4, ModifierKeys.Cmd), (Key.F4, ModifierKeys.Alt | ModifierKeys.Ctrl),
            (Key.Down, ModifierKeys.Alt | ModifierKeys.Ctrl), (Key.Down, ModifierKeys.Alt | ModifierKeys.Shift) })
        {
            var args = new KeyEventArgs(key, modifiers); m.Scene.OnKeyDown(args);
            Assert.IsFalse(args.Handled, $"{mode}/{open}: {modifiers}+{key} belongs to the host or application.");
            Assert.AreEqual(open, m.Box.IsDropDownOpen); Assert.AreSame(selected, m.Box.SelectedItem);
            Assert.AreEqual(text, m.Box.Text); Assert.AreEqual(query, m.Box.SearchText); Assert.AreSame(focus, m.Scene.FocusedElement);
        }
    }

    [TestMethod]
    [DataRow(0, Key.F4, ModifierKeys.None), DataRow(0, Key.Down, ModifierKeys.Alt)]
    [DataRow(1, Key.F4, ModifierKeys.None), DataRow(1, Key.Down, ModifierKeys.Alt)]
    [DataRow(2, Key.F4, ModifierKeys.None), DataRow(2, Key.Down, ModifierKeys.Alt)]
    public void ExactToggleChordsOpenAndCloseOnceWhileRepeatDoesNotToggle(int mode, Key key, ModifierKeys modifiers)
    {
        using var m = new Mounted(mode);
        var repeat = new KeyEventArgs(key, modifiers, isRepeat: true); m.Scene.OnKeyDown(repeat);
        Assert.IsFalse(m.Box.IsDropDownOpen); Assert.IsTrue(repeat.Handled);
        var first = new KeyEventArgs(key, modifiers); m.Scene.OnKeyDown(first);
        Assert.IsTrue(first.Handled); Assert.IsTrue(m.Box.IsDropDownOpen);
        repeat = new KeyEventArgs(key, modifiers, isRepeat: true); m.Scene.OnKeyDown(repeat);
        Assert.IsTrue(repeat.Handled); Assert.IsTrue(m.Box.IsDropDownOpen);
        var second = new KeyEventArgs(key, modifiers); m.Scene.OnKeyDown(second);
        Assert.IsTrue(second.Handled); Assert.IsFalse(m.Box.IsDropDownOpen); Assert.AreEqual(0, m.Box.SelectedIndex);
    }

    [TestMethod, DataRow(0), DataRow(1), DataRow(2)]
    public void CompositionAndPrehandledKeysCannotActivateTheDropdown(int mode)
    {
        using var m = new Mounted(mode);
        var composing = new KeyEventArgs(Key.F4) { IsComposing = true }; m.Scene.OnKeyDown(composing);
        Assert.IsFalse(m.Box.IsDropDownOpen);
        var handled = new KeyEventArgs(Key.F4) { Handled = true }; m.Box.OnKeyDown(handled);
        Assert.IsFalse(m.Box.IsDropDownOpen);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void ModifiedKeyRoutingStaysAllocationBoundedInNormalViewport()
    {
        using var m = new Mounted(1); var editor = m.Scene.FocusedElement; var root = m.Box.TemplateRoot;
        var baselineKey = new KeyEventArgs(Key.F3, ModifierKeys.Alt); var key = new KeyEventArgs(Key.F4, ModifierKeys.Alt);
        for (var i = 0; i < 100; i++) { m.Scene.OnKeyDown(baselineKey); m.Scene.OnKeyDown(key); }
        (double Ms, long Bytes) Route(KeyEventArgs args)
        {
            var before = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
            for (var i = 0; i < 10_000; i++) m.Scene.OnKeyDown(args);
            watch.Stop(); return (watch.Elapsed.TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        // Unhandled keys visit application bindings/hotkeys as well as the editor.
        // Compare equivalent routing rather than the old, incorrectly consumed key.
        var baseline = Route(baselineKey); var actual = Route(key);
        TestContext.WriteLine($"1280x840 DIP scene, editable ComboBox, 10000 unhandled routes each: Alt+F3 {baseline.Ms:F2} ms/{baseline.Bytes} B; Alt+F4 {actual.Ms:F2} ms/{actual.Bytes} B.");
        Assert.IsFalse(key.Handled); Assert.IsFalse(m.Box.IsDropDownOpen); Assert.AreSame(editor, m.Scene.FocusedElement); Assert.AreSame(root, m.Box.TemplateRoot);
        Assert.IsFalse(baselineKey.Handled); Assert.IsTrue(actual.Ms < 5000);
        Assert.IsTrue(actual.Bytes <= baseline.Bytes + 64 * 1024, "Modifier matching must not add per-key allocations to the existing unhandled route.");
    }
}
