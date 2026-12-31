using Android.Widget;
using Android.Text;
using Android.Views.InputMethods;
using Id = global::Android.Resource.Id;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<Android.Widget.EditText>>;

namespace MicroSugar.Mxui.Android;

public partial class TextBoxHandler
{
    private sealed class NativeEditor(global::Android.Content.Context context) : EditText(context)
    {
        internal TextBoxHandler? Owner;
        internal CharacterCasing Casing;
        internal bool Restoring;
        internal (int Start, string Text)? OriginalRegion;

        internal string ConvertInput(int start, string raw)
        {
            if (OriginalRegion is not { } region || region.Start != start)
                return Input.TextCasing.Convert(raw, Casing);

            // Re-marking already committed text is not a replacement selection.
            var edit = Input.TextCasing.ConvertedEdit(region.Text, raw, default, raw.Length, Casing);
            return edit is { } change
                ? raw.Remove(change.Start, change.Value.Length).Insert(change.Start, change.Value)
                : raw;
        }

        public override bool OnTextContextMenuItem(int id)
        {
            if (id != global::Android.Resource.Id.Undo && id != global::Android.Resource.Id.Redo) return base.OnTextContextMenuItem(id);
            Restoring = true;
            try { return base.OnTextContextMenuItem(id); }
            finally { Restoring = false; }
        }

        public override IInputConnection? OnCreateInputConnection(EditorInfo? outAttrs)
        {
            var connection = base.OnCreateInputConnection(outAttrs);
            return connection is null ? null : new CommitConnection(connection, this);
        }

        protected override void OnSelectionChanged(int start, int end)
        {
            base.OnSelectionChanged(start, end);
            Owner?.ReportSelection(start, end);
        }
    }

    // Filters run before Android records its undo operation. Ignore setText (empty
    // destination), undo, and IME composing spans; preserve styling on a paste.
    private sealed class CaseFilter(NativeEditor editor) : Java.Lang.Object, IInputFilter
    {
        public Java.Lang.ICharSequence? FilterFormatted(Java.Lang.ICharSequence? source, int start, int end,
            ISpanned? dest, int dstart, int dend)
        {
            if (source is null || start == end || editor.Restoring || editor.Owner?.VirtualView is not { IsPassword: false } ||
                dest?.Handle != editor.EditableText?.Handle ||
                source is ISpannable marked && BaseInputConnection.GetComposingSpanStart(marked) >= 0) return null;
            string raw = source.ToString()![start..end];
            string value = editor.ConvertInput(dstart, raw);
            if (raw == value) return null;
            if (source is not ISpanned styled) return new Java.Lang.String(value);
            var result = new SpannableString(value);
            TextUtils.CopySpansFrom(styled, start, end, null, result, 0);
            return result;
        }
    }

    private sealed class CommitConnection(IInputConnection target, NativeEditor editor) : InputConnectionWrapper(target, false)
    {
        public override bool SetComposingRegion(int start, int end)
            => RememberRegion(base.SetComposingRegion(start, end));

        [System.Runtime.Versioning.SupportedOSPlatform("android33.0")]
        public override bool SetComposingRegion(int start, int end, TextAttribute? attributes)
            => RememberRegion(base.SetComposingRegion(start, end, attributes));

        private bool RememberRegion(bool accepted)
        {
            if (!accepted) return false;
            editor.OriginalRegion = null;
            if (editor.Owner?.VirtualView is { IsPassword: false } && editor.EditableText is { } buffer)
            {
                int start = BaseInputConnection.GetComposingSpanStart(buffer);
                int end = BaseInputConnection.GetComposingSpanEnd(buffer);
                if (start >= 0 && end > start)
                    editor.OriginalRegion = (start, buffer.ToString()![start..end]);
            }
            return true;
        }

        public override bool FinishComposingText()
        {
            try { return FinishRegion(); }
            finally { editor.OriginalRegion = null; }
        }

        private bool FinishRegion()
        {
            // Some IMEs finish without commitText. Re-submit only a changed marked range.
            if (editor.Casing != CharacterCasing.Normal && editor.Owner?.VirtualView is { IsPassword: false } &&
                editor.EditableText is { } buffer)
            {
                int start = BaseInputConnection.GetComposingSpanStart(buffer);
                int end = BaseInputConnection.GetComposingSpanEnd(buffer);
                if (start >= 0 && end > start)
                {
                    string raw = buffer.ToString()![start..end];
                    string converted = editor.ConvertInput(start, raw);
                    if (converted != raw)
                    {
                        int anchor = editor.SelectionStart, caret = editor.SelectionEnd;
                        if (!base.CommitText(converted, 1)) return false;
                        if (anchor >= 0 && caret >= 0 && Math.Max(anchor, caret) <= editor.Length())
                            editor.SetSelection(anchor, caret);
                        return true;
                    }
                }
            }
            var finished = base.FinishComposingText();
            if (finished && editor.Casing != CharacterCasing.Normal) editor.Owner?.OnEditTextChanged();
            return finished;
        }
    }

    private (int, int) _selection;
    private void ReportSelection(int start, int end)
    {
        if (start < 0 || end < 0 || _selection == (start, end)) return;
        _selection = (start, end);
        (VirtualView as ITextBox)?.OnSelectionChanged();
    }

    private static void MapTextBoxEdit(ITextBoxHander handler, ITextBox view, object? args)
    {
        if (args is not TextBoxEditRequest request || handler.PlatformView?.View is not { } editor) return;
        int anchor = Math.Max(0, editor.SelectionStart), caret = Math.Max(0, editor.SelectionEnd);
        switch (request.Operation)
        {
            case TextBoxEditOperation.GetSelection:
                request.Start = Math.Min(anchor, caret);
                request.Length = Math.Abs(anchor - caret);
                request.CaretAtStart = caret < anchor;
                break;
            case TextBoxEditOperation.Select:
                int end = request.Start + request.Length;
                if (request.CaretAtStart == true) editor.SetSelection(end, request.Start);
                else editor.SetSelection(request.Start, end);
                break;
            case TextBoxEditOperation.ReplaceSelection:
                if (editor.EditableText is not { } buffer) return;
                // Keep EditText's LengthFilter, text watchers and native undo history.
                var retained = buffer.Length() - Math.Abs(anchor - caret);
                using (var value = new Java.Lang.String(request.Text ?? string.Empty))
                    buffer.Replace(Math.Min(anchor, caret), Math.Max(anchor, caret), value);
                editor.SetSelection(Math.Min(anchor, caret) + buffer.Length() - retained);
                break;
            default:
                var id = request.Operation switch
                {
                    TextBoxEditOperation.Copy => Id.Copy,
                    TextBoxEditOperation.Cut => Id.Cut,
                    TextBoxEditOperation.Paste => Id.Paste,
                    TextBoxEditOperation.Undo => Id.Undo,
                    TextBoxEditOperation.Redo => Id.Redo,
                    _ => 0
                };
                if (id == 0 || !editor.OnTextContextMenuItem(id)) return;
                request.Result = true;
                break;
        }
        request.Handled = true;
        if (handler is TextBoxHandler owner) owner.ReportSelection(editor.SelectionStart, editor.SelectionEnd);
    }
}
