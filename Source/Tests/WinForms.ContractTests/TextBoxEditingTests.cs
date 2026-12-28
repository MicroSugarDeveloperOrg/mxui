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
