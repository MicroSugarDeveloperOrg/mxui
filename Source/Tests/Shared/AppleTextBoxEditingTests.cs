using MicroSugar.Mxui;
using MicroSugar.Mxui.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;
#if IOS
using UIKit;
#else
using AppKit;
#endif

internal static class AppleTextBoxEditingTests
{
    internal static void Verify(TextBox box)
    {
#if IOS
        var editor = (UITextField)box.Handler!.PlatformView!.View!;
        string? NativeText() => editor.Text;
#else
        var field = (NSTextField)box.Handler!.PlatformView!.View!;
        var editor = (NSTextView)field.CurrentEditor!;
        string? NativeText() => editor.Value;
#endif
        Assert.IsTrue(box.IsEditingSupported);
        var changes = 0;
        void Changed(object? sender, EventArgs args) => changes++;
        box.SelectionChanged += Changed;
        try
        {
            box.Select(6, 4);
            Assert.AreEqual("beta", box.SelectedText);
            Assert.IsTrue(changes > 0);
            Assert.IsTrue(EditingCommands.SelectLeftByWord.Execute(null, box, null));
            Assert.AreEqual((6, 0), (box.SelectionStart, box.SelectionLength));
            box.CaretIndex = 10;
            Assert.IsTrue(EditingCommands.SelectLeftByWord.Execute(null, box, null));
            Assert.AreEqual(6, box.CaretIndex);
            Assert.IsTrue(EditingCommands.SelectLeftByCharacter.Execute(null, box, null));
            Assert.AreEqual(" beta", box.SelectedText);

            box.CaretIndex = 10;
            Assert.IsTrue(EditingCommands.DeletePreviousWord.Execute(null, box, null));
            Assert.AreEqual("alpha  gamma", NativeText());
            Assert.AreEqual(NativeText(), box.Text);
            Assert.IsTrue(box.CanUndo);
            Assert.IsTrue(box.Undo());
            Assert.AreEqual("alpha beta gamma", NativeText());
            Assert.IsTrue(box.CanRedo);
            Assert.IsTrue(box.Redo());
            Assert.AreEqual("alpha  gamma", box.Text);
            Assert.IsTrue(box.Undo());

            Assert.AreEqual("alpha beta gamma", box.Text, "model after second undo");
            Assert.AreEqual(box.Text, NativeText());
            box.MaxLength = 19;
            box.Select(6, 4);
            Assert.AreEqual("beta", box.SelectedText);
            Assert.IsTrue(box.ReplaceSelection("🟩1234😀"));
            Assert.AreEqual("alpha 🟩1234 gamma", NativeText());
            Assert.AreEqual(NativeText(), box.Text);
            Assert.AreEqual(12, box.CaretIndex);
            Assert.IsTrue(box.Undo());
            Assert.AreEqual("alpha beta gamma", box.Text);
            changes = 0;
#if IOS
            var start = editor.GetPosition(editor.BeginningOfDocument, 1)!;
            editor.SelectedTextRange = editor.GetTextRange(start, editor.GetPosition(start, 2)!);
#else
            editor.SelectedRange = new Foundation.NSRange(1, 2);
#endif
            Assert.IsTrue(changes > 0, "Native selection notification");
            Assert.AreEqual((1, 2), (box.SelectionStart, box.SelectionLength));
            Console.WriteLine("PASS native selection, word commands, undo/redo, UTF-16 limit and notifications");
        }
        finally
        {
            box.SelectionChanged -= Changed;
            box.MaxLength = 0;
        }
    }
}
