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
    internal static void VerifyPreedit(TextBox box)
    {
#if IOS
        var editor = (UITextField)box.Handler!.PlatformView!.View!;
#else
        var field = (NSTextField)box.Handler!.PlatformView!.View!;
        var editor = (NSTextView)field.CurrentEditor!;
#endif
        bool? reports = null;
        foreach (var casing in new[] { CharacterCasing.Normal, CharacterCasing.Upper })
        {
            box.CharacterCasing = casing;
            box.Text = "xy";
            box.CaretIndex = 1;
#if IOS
            editor.SetMarkedText("ab", new Foundation.NSRange(2, 0));
            var mark = editor.MarkedTextRange!;
            Assert.IsNotNull(mark);
            Assert.AreEqual(1, (int)editor.GetOffsetFromPosition(editor.BeginningOfDocument, mark.Start));
            Assert.AreEqual(2, (int)editor.GetOffsetFromPosition(mark.Start, mark.End));
            Assert.AreEqual("xaby", editor.Text);
#else
            using var raw = new Foundation.NSString("ab");
            editor.SetMarkedText(raw, new Foundation.NSRange(2, 0), editor.SelectedRange);
            Assert.IsTrue(editor.HasMarkedText);
            Assert.AreEqual(new Foundation.NSRange(1, 2), editor.MarkedRange);
            Assert.AreEqual("xaby", editor.Value);
#endif
            reports ??= box.Text == "xaby";
            string result = casing == CharacterCasing.Normal ? "xaby" : "xABy";
            Console.WriteLine($"{casing}: native=xaby marked=1+2 model={box.Text} caret={box.CaretIndex}");
            Assert.AreEqual(reports.Value ? result : "xy", box.Text);
#if IOS
            Assert.AreEqual(3, box.CaretIndex);
#else
            Assert.AreEqual(new Foundation.NSRange(3, 0), editor.SelectedRange);
#endif
#if IOS
            editor.InsertText("ab");
            Assert.AreEqual(result, editor.Text);
#else
            editor.InsertText(raw, editor.MarkedRange);
            Assert.AreEqual(result, editor.Value);
#endif
            Assert.AreEqual(result, box.Text);
        }
        Console.WriteLine("PASS native preedit reporting and commit");
    }

    internal static void VerifyReplacement(TextBox box)
    {
        box.Text = "leftabright";
        box.CharacterCasing = CharacterCasing.Upper;
        box.Select(4, 2);
#if IOS
        var editor = (UITextField)box.Handler!.PlatformView!.View!;
        editor.InsertText("ac");
        Assert.AreEqual("leftACright", editor.Text);
#else
        var field = (NSTextField)box.Handler!.PlatformView!.View!;
        var editor = (NSTextView)field.CurrentEditor!;
        editor.InsertText(new Foundation.NSString("ac"), editor.SelectedRange);
        Assert.AreEqual("leftACright", editor.Value);
#endif
        Assert.AreEqual("leftACright", box.Text);
        Assert.AreEqual(6, box.CaretIndex);
        Console.WriteLine("PASS overlapping replacement and caret");
    }

    internal static async Task VerifyCasing(TextBox box)
    {
#if IOS
        var editor = (UITextField)box.Handler!.PlatformView!.View!;
        string? NativeText() => editor.Text;

#else
        var field = (NSTextField)box.Handler!.PlatformView!.View!;
        var editor = (NSTextView)field.CurrentEditor!;
        string? NativeText() => editor.Value;
        void Type(string text) => editor.InsertText(new Foundation.NSString(text), editor.SelectedRange);
#endif
        void Check(string expected)
        {
            Assert.AreEqual(expected, NativeText(), "native");
            Assert.AreEqual(expected, box.Text, "model");
        }

        box.CharacterCasing = CharacterCasing.Upper;
#if IOS
        // Paste into an empty field so UIKit smart spacing cannot join adjacent words.
        box.Text = string.Empty;
        box.CaretIndex = 0;
#else
        box.Text = "left-right";
        box.Select(4, 1);
        Type("b");
        Check("leftBright");
        Console.WriteLine("PASS typing and programmatic Text");
#endif
#if IOS
        await Task.Delay(200);
        UIPasteboard.General.String = "d文";
        editor.Paste(editor);
        for (int wait = 0; wait < 40 && string.IsNullOrEmpty(editor.Text); wait++) await Task.Delay(25);
#else
        await Task.Delay(200);
        using var board = NSPasteboard.CreateWithUniqueName();
        board.SetStringForType("d文", NSPasteboardType.String.GetConstant()!);
        editor.BreakUndoCoalescing();
        Assert.IsTrue(editor.ReadSelectionFromPasteboard(board));
        editor.BreakUndoCoalescing();
#endif
#if IOS
        Check("D文");
        Assert.IsTrue(box.Undo(), "paste undo");
        Check("");
        box.Text = "leftBright";
#else
        Check("leftBD文right");
        Assert.IsTrue(box.Undo());
        Check("leftBright");
#endif
        Console.WriteLine("PASS mixed paste and single undo");
        box.CharacterCasing = CharacterCasing.Lower;
        box.CaretIndex = 5;
#if IOS
        editor.SetMarkedText("Ni", new Foundation.NSRange(2, 0));
        Assert.IsNotNull(editor.MarkedTextRange);
        Assert.AreEqual("leftBNiright", NativeText());
        editor.InsertText("你A");
#else
        editor.SetMarkedText(new Foundation.NSString("Ni"), new Foundation.NSRange(2, 0), editor.SelectedRange);
        Assert.IsTrue(editor.HasMarkedText);
        Assert.AreEqual("leftBNiright", NativeText());
        editor.InsertText(new Foundation.NSString("你A"), editor.MarkedRange);
#endif
        Check("leftB你aright");
        Console.WriteLine("PASS marked text and mixed commit");
    }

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
