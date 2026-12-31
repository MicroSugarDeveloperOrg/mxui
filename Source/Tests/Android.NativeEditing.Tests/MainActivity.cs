using Android.App;
using Android.OS;
using Android.Util;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Android;

[Activity(Name = "com.microsugar.mxui.nativeediting.MainActivity", MainLauncher = true, Exported = true)]
public sealed class MainActivity : MxuiActivity
{
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        if (Intent?.GetStringExtra("theme") == "1")
        {
            AndroidTheme.Start();
            return;
        }
        if (Intent?.GetStringExtra("lifetime") is { } mode && mode is "software" or "gles")
        {
            AndroidLifetime.Start(mode);
            return;
        }
        ApplicationBuilder.UseMxuiApp<NativeEditingChecks.TestApplication>().UseAndroid().Build();
        var box = new TextBox();
        var editor = (Android.Widget.EditText)box.Handler!.PlatformView!.View!;
        SetContentView(editor);
        editor.RequestFocus();
        editor.Post(async () =>
        {
            try
            {
                if (Intent?.GetBooleanExtra("casing", false) == true)
                {
                    for (int wait = 0; wait < 80 && !editor.HasWindowFocus; wait++) await Task.Delay(25);
                    if (!editor.HasWindowFocus) throw new InvalidOperationException("No window focus");
                    if (Intent.GetBooleanExtra("regionOnly", false))
                        VerifyExistingRegion(box, editor);
                    else if (Intent.GetBooleanExtra("preeditOnly", false))
                        VerifyPreedit(box, editor);
                    else if (Intent.GetBooleanExtra("finishOnly", false))
                        VerifyFinishSelection(box, editor);
                    else VerifyCasing(box, editor);
                }
                else NativeEditingChecks.Run(box, () => editor.SetSelection(3, 1), s => Log.Info("MxuiEdit", s));
                Log.Info("MxuiEdit", "PASS");
            }
            catch (Exception e) { Log.Error("MxuiEdit", "FAIL " + e); }
            finally { FinishAndRemoveTask(); }
        });
    }

    private static void VerifyExistingRegion(TextBox box, Android.Widget.EditText editor)
    {
        using var info = new Android.Views.InputMethods.EditorInfo();
        using var ime = editor.OnCreateInputConnection(info)!;
        box.CharacterCasing = CharacterCasing.Upper;
        box.Text = "code";
        box.CaretIndex = 4;
        void Check(string native, string model)
        {
            Log.Info("MxuiEdit", $"native={editor.Text} model={box.Text}");
            if (editor.Text != native || box.Text != model) throw new InvalidOperationException(model);
        }
        if (!ime.SetComposingRegion(0, 4) || !ime.FinishComposingText())
            throw new InvalidOperationException("finish");
        Check("code", "code");
        using var updated = new Java.Lang.String("codex");
        ime.SetComposingRegion(0, 4);
        ime.SetComposingText(updated, 1);
        Check("codex", "codeX");
        ime.CommitText(updated, 1);
        Check("codeX", "codeX");
    }

    private static void VerifyPreedit(TextBox box, Android.Widget.EditText editor)
    {
        using var info = new Android.Views.InputMethods.EditorInfo();
        using var ime = editor.OnCreateInputConnection(info)!;
        box.CharacterCasing = CharacterCasing.Upper;
        using var input = new Java.Lang.String("ab");
        ime.SetComposingText(input, 1);
        var buffer = editor.EditableText!;
        int start = Android.Views.InputMethods.BaseInputConnection.GetComposingSpanStart(buffer);
        int end = Android.Views.InputMethods.BaseInputConnection.GetComposingSpanEnd(buffer);
        Log.Info("MxuiEdit", $"marked={start}:{end} caret={editor.SelectionStart}:{editor.SelectionEnd} native={editor.Text} model={box.Text}");
        if (box.Text != "AB" || editor.Text != "ab" || start != 0 || end != 2 ||
            editor.SelectionStart != 2 || editor.SelectionEnd != 2) throw new InvalidOperationException("preedit");
        ime.CommitText(new Java.Lang.String("ab"), 1);
        if (editor.Text != "AB" || box.Text != "AB" ||
            Android.Views.InputMethods.BaseInputConnection.GetComposingSpanStart(buffer) >= 0)
            throw new InvalidOperationException("commit");
        if (!box.Undo() || editor.Text != "" || box.Text != "")
            throw new InvalidOperationException($"undo native={editor.Text} model={box.Text}");
        Log.Info("MxuiEdit", "PASS commit AB and undo to empty");
    }

    private static void VerifyFinishSelection(TextBox box, Android.Widget.EditText editor)
    {
        using var info = new Android.Views.InputMethods.EditorInfo();
        using var ime = editor.OnCreateInputConnection(info)!;
        box.CharacterCasing = CharacterCasing.Upper;
        box.Text = "xx";
        box.CaretIndex = 1;
        ime.SetComposingText(new Java.Lang.String("ab"), 1);
        ime.SetSelection(2, 2);
        ime.FinishComposingText();
        if (editor.Text != "xABx" || box.Text != editor.Text || editor.SelectionStart != 2 || editor.SelectionEnd != 2)
            throw new InvalidOperationException($"finish: {editor.Text}, {box.Text}, {editor.SelectionStart}, {editor.SelectionEnd}");
        Log.Info("MxuiEdit", "PASS finish without moving caret");
    }

    private void VerifyCasing(TextBox box, Android.Widget.EditText editor)
    {
        void Check(string expected)
        {
            Log.Info("MxuiEdit", $"expected={expected}, native={editor.Text}, model={box.Text}");
            if (editor.Text != expected || box.Text != expected) throw new InvalidOperationException(expected);
        }
        using var info = new Android.Views.InputMethods.EditorInfo();
        using var ime = editor.OnCreateInputConnection(info)!;
        box.CharacterCasing = CharacterCasing.Upper;
        box.Text = "left-right";
        box.Select(4, 1);
        ime.CommitText(new Java.Lang.String("b"), 1);
        Check("leftBright");
        var clipboard = (Android.Content.ClipboardManager)GetSystemService(ClipboardService)!;
        clipboard.PrimaryClip = Android.Content.ClipData.NewPlainText("case", "d文");
        if (!box.Paste()) throw new InvalidOperationException("Paste failed");
        Check("leftBD文right");
        if (!box.Undo()) throw new InvalidOperationException("Undo failed");
        Check("leftBright");
        box.CharacterCasing = CharacterCasing.Lower;
        box.CaretIndex = 5;
        ime.SetComposingText(new Java.Lang.String("Ni"), 1);
        if (editor.Text != "leftBNiright" || box.Text != "leftBniright") throw new InvalidOperationException("preedit");
        ime.CommitText(new Java.Lang.String("你A"), 1);
        Check("leftB你aright");
        ime.SetComposingText(new Java.Lang.String("OK"), 1);
        ime.FinishComposingText();
        Check("leftB你aokright");
    }
}
