using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSoftKeyboardTests
{
    private sealed class EditClipboard : ITextClipboard
    {
        internal string? Text;
        internal bool Accept = true;
        public bool IsTextSupported => true;
        public Task<bool> SetTextAsync(string? text) { Text = text; return Task.FromResult(Accept); }
        public Task<string?> GetTextAsync() => Task.FromResult(Text);
    }
    [TestMethod]
    [DataRow(0), DataRow(1), DataRow(2)]
    public void CutPreeditUsesCommittedSelectionForApiShortcutAndMenu(int entry)
    {
        using var f = new Fixture(); var clipboard = new EditClipboard(); f.Scene.TextClipboard = clipboard;
        Type(f.Keyboard, "ni");
        if (entry == 0) Assert.IsTrue(f.Editor.CutAsync().GetAwaiter().GetResult());
        else if (entry == 1) { var key = new KeyEventArgs(Key.X, ModifierKeys.Ctrl); f.Scene.OnKeyDown(key); f.Scene.OnKeyUp(new(Key.X)); Assert.IsTrue(key.Handled); }
        else { Assert.IsTrue(f.Editor.TryGetTextEditMenu(Point.Zero, out var menu)); Assert.IsTrue(menu!.ExecuteAsync(TextEditMenuAction.Cut).GetAwaiter().GetResult()); }
        Assert.AreEqual("old", clipboard.Text); Assert.AreEqual("before  after", f.Editor.Text);
        Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        Assert.IsTrue(f.Editor.Undo()); Assert.AreEqual("before old after", f.Editor.Text); Assert.AreEqual(new TextSelection(7, 3), f.Editor.Selection);
        Assert.IsFalse(f.Editor.Undo());
    }
    [TestMethod]
    public void RejectedCutKeepsCommittedTextAndCopyDoesNotExportPreedit()
    {
        using var f = new Fixture(); var clipboard = new EditClipboard { Accept = false }; f.Scene.TextClipboard = clipboard;
        Type(f.Keyboard, "ni"); Assert.IsFalse(f.Editor.CutAsync().GetAwaiter().GetResult());
        Assert.AreEqual("before old after", f.Editor.Text); Assert.IsFalse(f.Editor.Undo());
        clipboard.Accept = true; Type(f.Keyboard, "ni"); Assert.IsTrue(f.Editor.CopyAsync().GetAwaiter().GetResult());
        Assert.AreEqual("old", clipboard.Text); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
    }
    [TestMethod]
    [DataRow(false), DataRow(true)]
    [DoNotParallelize]
    public void UndoAndRedoEndOwnedPreeditWithoutRestoringIt(bool shortcut)
    {
        using var standard = new StandardKeyboardScope();
        using var f = new Fixture(); f.Editor.OnTextInput(new("A")); Type(f.Keyboard, "ni");
        Assert.IsTrue(f.Editor.CanUndo);
        if (shortcut) { f.Scene.OnKeyDown(new(Key.Z, ModifierKeys.Ctrl)); f.Scene.OnKeyUp(new(Key.Z)); }
        else Assert.IsTrue(f.Editor.Undo());
        Assert.AreEqual("before old after", f.Editor.Text); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
        Type(f.Keyboard, "n");
        Assert.IsTrue(f.Editor.CanRedo);
        if (shortcut) { f.Scene.OnKeyDown(new(Key.Y, ModifierKeys.Ctrl)); f.Scene.OnKeyUp(new(Key.Y)); }
        else Assert.IsTrue(f.Editor.Redo());
        Assert.AreEqual("before A after", f.Editor.Text); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
    }
    [TestMethod]
    public void ForwardDeleteCannotDeleteCommittedSelectionInDrawingOrNativePreedit()
    {
        using var f = new Fixture(); Type(f.Keyboard, "ni");
        foreach (var modifiers in new[] { ModifierKeys.None, ModifierKeys.Ctrl })
        { var key = new KeyEventArgs(Key.Delete, modifiers); f.Scene.OnKeyDown(key); f.Scene.OnKeyUp(new(Key.Delete)); Assert.IsTrue(key.Handled); Assert.AreEqual("ni", f.Keyboard.Preedit); }
        Assert.AreEqual("before old after", f.Editor.Text);
        using var editor = new TextBox { Text = "old", UseSystemSoftKeyboard = false };
        var handler = new NativeHandler(editor) { End = 3 }; editor.Handler = handler; editor.Focus();
        using var keyboard = new DrawingSoftKeyboard { Target = editor, InputMethod = new Method(), Mode = SoftKeyboardMode.Pinyin };
        Type(keyboard, "ni"); var delete = new KeyEventArgs(Key.Delete); editor.OnKeyDown(delete); editor.OnKeyUp(new(Key.Delete));
        Assert.IsTrue(delete.Handled); Assert.AreEqual("old", handler.Text); Assert.AreEqual("ni", keyboard.Preedit);
        var word = new KeyEventArgs(Key.Backspace, ModifierKeys.Ctrl); editor.OnKeyDown(word); editor.OnKeyUp(new(Key.Backspace));
        Assert.IsTrue(word.Handled); Assert.AreEqual(string.Empty, keyboard.Preedit); Assert.AreEqual("old", editor.Text);
    }
    [TestMethod]
    [DoNotParallelize]
    public void ShiftDeleteAndShiftInsertShareCutAndPasteSemantics()
    {
        using var standard = new StandardKeyboardScope();
        using var f = new Fixture(); var clipboard = new EditClipboard(); f.Scene.TextClipboard = clipboard;
        Type(f.Keyboard, "ni"); f.Scene.OnKeyDown(new(Key.Delete, ModifierKeys.Shift)); f.Scene.OnKeyUp(new(Key.Delete));
        Assert.AreEqual("old", clipboard.Text); Assert.AreEqual("before  after", f.Editor.Text);
        Type(f.Keyboard, "ni"); f.Scene.OnKeyDown(new(Key.Insert, ModifierKeys.Shift)); f.Scene.OnKeyUp(new(Key.Insert));
        Assert.AreEqual("before old after", f.Editor.Text); Assert.AreEqual(string.Empty, f.Keyboard.Preedit);
    }
}
