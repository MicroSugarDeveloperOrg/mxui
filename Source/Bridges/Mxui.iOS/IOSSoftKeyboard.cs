using System.Runtime.CompilerServices;
using UIKit;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.iOS;

public static class IOSSoftKeyboard
{
    private sealed class State(UITextField field)
    {
        public readonly UIView? Original = field.InputView;
        public readonly UIView Empty = new(CoreGraphics.CGRect.Empty);
    }
    private static readonly ConditionalWeakTable<UITextField, State> States = new();
    public static void Suppress(UITextField field) => field.InputView = States.GetValue(field, static value => new(value)).Empty;
    public static void Reset(UITextField field)
    {
        if (!States.TryGetValue(field, out var state)) return;
        if (ReferenceEquals(field.InputView, state.Empty)) field.InputView = state.Original;
        States.Remove(field); state.Empty.Dispose();
    }
    public static SoftKeyboardResult Request(UITextField field, bool visible)
    {
        if (!field.IsFirstResponder || field.Window is null) return SoftKeyboardResult.NoFocusedEditor;
        if (visible) Reset(field);
        else Suppress(field);
        field.ReloadInputViews();
        return SoftKeyboardResult.Submitted;
    }
}
