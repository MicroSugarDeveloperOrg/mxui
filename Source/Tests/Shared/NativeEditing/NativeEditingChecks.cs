using MicroSugar.Mxui;
using MicroSugar.Mxui.Input;

internal static class NativeEditingChecks
{
    internal static void Run(TextBox box, Action platformSelect, Action<string> trace)
    {
        void Check(bool ok, string step)
        {
            trace($"{step}: {ok}, text={box.Text}, range={box.SelectionStart}+{box.SelectionLength}, caret={box.CaretIndex}");
            if (!ok) throw new InvalidOperationException(step);
        }
        box.Text = "alpha beta gamma";
        var changes = 0;
        box.SelectionChanged += (_, _) => changes++;
        box.Select(6, 4);
        Check(box.IsEditingSupported && box.SelectedText == "beta" && changes > 0, "select");
        box.CaretIndex = 10;
        Check(EditingCommands.SelectLeftByWord.Execute(null, box, null) && box.CaretIndex == 6 && box.SelectedText == "beta", "word");
        box.CaretIndex = 10;
        Check(EditingCommands.DeletePreviousWord.Execute(null, box, null) && box.Text == "alpha  gamma", "delete");
        box.Text = "A😀B";
        platformSelect();
        Check(box.SelectedText == "😀" && box.CaretIndex == 1, "platform-selection");
        box.Select(1, 2);
        box.MaxLength = 5;
        Check(box.ReplaceSelection("12345") && box.Text == "A123B" && box.SelectionLength == 0 && box.CaretIndex == 4, "replace-limit");
        Check(box.Undo() && box.Text == "A😀B", "undo");
        Check(box.Redo() && box.Text == "A123B", "redo");
    }

    internal sealed class TestApplication : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
