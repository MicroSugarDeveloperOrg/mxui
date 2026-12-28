using global::Android.Content;
using global::Android.Views;
using global::Android.Views.InputMethods;
using global::Android.Widget;
using AView = global::Android.Views.View;
using MicroSugar.Mxui.Input;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Android;

public static class AndroidSoftKeyboard
{
    private sealed class State(bool autoShow) { public readonly bool AutoShow = autoShow; }
    private static readonly ConditionalWeakTable<EditText, State> States = new();
    public static void Suppress(EditText edit)
    { States.GetValue(edit, static value => new(value.ShowSoftInputOnFocus)); edit.ShowSoftInputOnFocus = false; }
    public static void Reset(AView view)
    {
        if (view is EditText edit && States.TryGetValue(edit, out var state))
        { if (!edit.ShowSoftInputOnFocus) edit.ShowSoftInputOnFocus = state.AutoShow; States.Remove(edit); }
    }
    public static SoftKeyboardResult Request(AView view, bool visible)
    {
        if (!view.HasFocus || !view.IsAttachedToWindow || view.WindowToken is null) return SoftKeyboardResult.NoFocusedEditor;
        if (view.Context?.GetSystemService(Context.InputMethodService) is not InputMethodManager manager) return SoftKeyboardResult.Unsupported;
        if (visible) Reset(view);
        else if (view is EditText edit)
        { Suppress(edit); }
        var submitted = visible ? manager.ShowSoftInput(view, ShowFlags.Implicit) : manager.HideSoftInputFromWindow(view.WindowToken, HideSoftInputFlags.None);
        return submitted ? SoftKeyboardResult.Submitted : SoftKeyboardResult.Rejected;
    }
}
