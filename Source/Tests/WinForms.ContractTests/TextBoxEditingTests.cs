using System.Runtime.ExceptionServices;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.WinForms;

namespace WinForms.ContractTests;

// the native text box edits programmatically on the Win32 edit control (TextBoxEditRequest).
[TestClass, DoNotParallelize]
public sealed class TextBoxEditingTests
{
    [TestMethod]
    public void TheEditControlSelectsReplacesUndoesAndReportsSelection() => RunOnStaThread(() =>
    {
        ApplicationBuilder.UseMxuiApp<TestApplication>().Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider()).UseDispatcher<MxuiDispatcher>().Build();
        using var box = new MicroSugar.Mxui.TextBox { Text = "alpha beta gamma" };
        var editor = (System.Windows.Forms.TextBox)box.Handler!.PlatformView!.View!;
        _ = editor.Handle;
        Assert.IsTrue(box.IsEditingSupported);
        var changes = 0; box.SelectionChanged += (_, _) => changes++;

        box.Select(6, 4);
        Assert.AreEqual("beta", box.SelectedText); Assert.AreEqual((6, 4), (editor.SelectionStart, editor.SelectionLength)); Assert.IsTrue(changes > 0);
        Assert.IsTrue(EditingCommands.SelectLeftByWord.Execute(null, box, null));
        Assert.AreEqual((6, 0), (box.SelectionStart, box.SelectionLength), "the caret was at the end: it moves back to the anchor");
        box.CaretIndex = 10;
        Assert.IsTrue(EditingCommands.SelectLeftByWord.Execute(null, box, null));
        Assert.AreEqual(6, box.CaretIndex, "the caret is at the start of the selection on the edit control as well");
        Assert.IsTrue(EditingCommands.SelectLeftByCharacter.Execute(null, box, null));
        Assert.AreEqual("beta", editor.Text.Substring(6, 4)); Assert.AreEqual((5, 5), (editor.SelectionStart, editor.SelectionLength));

        box.CaretIndex = 10;
        Assert.IsTrue(EditingCommands.DeletePreviousWord.Execute(null, box, null));
        Assert.AreEqual("alpha  gamma", editor.Text); Assert.AreEqual("alpha  gamma", box.Text, "the text change reaches the view");
        Assert.IsTrue(box.CanUndo); Assert.IsTrue(ApplicationCommands.Undo.Execute(null, box, null));
        Assert.AreEqual("alpha beta gamma", editor.Text);
        Assert.IsFalse(ApplicationCommands.Redo.CanExecute(null, box, null), "the edit control has a single undo level and no redo");

        box.MaxLength = 18; box.CaretIndex = 0;
        Assert.IsTrue(box.ReplaceSelection("12345")); Assert.AreEqual("12alpha beta gamma", editor.Text, "MaxLength applies as when typing");
        changes = 0; editor.Select(1, 2);
        Assert.IsTrue(changes > 0, "a selection the platform changed is reported"); Assert.AreEqual((1, 2), (box.SelectionStart, box.SelectionLength));
    });

    [TestMethod]
    public void CasingOnlyAffectsNewInputAndPreservesNativeUndo() => RunOnStaThread(() =>
    {
        ApplicationBuilder.UseMxuiApp<TestApplication>().Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider()).UseDispatcher<MxuiDispatcher>().Build();
        using var box = new MicroSugar.Mxui.TextBox { CharacterCasing = MicroSugar.Mxui.CharacterCasing.Upper };
        var editor = (System.Windows.Forms.TextBox)box.Handler!.PlatformView!.View!;
        _ = editor.Handle;
        box.Text = "aBc";
        editor.Select(1, 1);
        SendMessage(editor.Handle, 0x102, 'x', 1);
        Assert.AreEqual("aXc", box.Text);
        Assert.AreEqual(2, editor.SelectionStart);
        editor.Undo();
        Assert.AreEqual("aBc", box.Text);
        editor.Select(1, 1);
        box.CharacterCasing = MicroSugar.Mxui.CharacterCasing.Lower;
        Assert.AreEqual((1, 1), (editor.SelectionStart, editor.SelectionLength));
        SendMessage(editor.Handle, 0x102, 'Y', 1);
        Assert.AreEqual("ayc", box.Text);
        box.IsPassword = true;
        editor.Select(0, 3);
        SendMessage(editor.Handle, 0x102, 'Z', 1);
        Assert.AreEqual("Z", box.Text);
        box.IsPassword = false;
        box.Text = "aBc";
        box.Select(1, 1);
        Assert.IsTrue(box.ReplaceSelection("Hi"));
        Assert.AreEqual("ahic", editor.Text);
        editor.Undo();
        Assert.AreEqual("aBc", box.Text);
    });

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);

    [TestMethod]
    public void BusyClipboardLeavesPasteAndPreeditUntouched() => RunOnStaThread(() =>
    {
        int reads = 0, edits = 0;
        using var editor = new TextBoxHandler.CompositionTextBox
        {
            Casing = MicroSugar.Mxui.CharacterCasing.Upper,
            Text = "mix",
            ExternalEdit = () => edits++,
            ReadClipboardText = () =>
            {
                reads++;
                throw new System.Runtime.InteropServices.ExternalException("Clipboard busy");
            }
        };
        _ = editor.Handle;
        editor.Select(1, 2);
        var paste = System.Windows.Forms.Message.Create(editor.Handle, 0x0302, 0, 0);
        editor.WindowTarget.OnMessage(ref paste);
        Assert.AreEqual(1, reads);
        Assert.AreEqual(0, edits);
        Assert.AreEqual("mix", editor.Text);
        Assert.AreEqual((1, 2), (editor.SelectionStart, editor.SelectionLength));
        Assert.IsFalse(editor.CanUndo);

        editor.ReadClipboardText = () => "ab";
        editor.WindowTarget.OnMessage(ref paste);
        Assert.AreEqual(1, edits);
        Assert.AreEqual("mAB", editor.Text);
        editor.Undo();
        Assert.AreEqual("mix", editor.Text);
    });

    private static void RunOnStaThread(Action body)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { body(); } catch (Exception error) { failure = error; } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
