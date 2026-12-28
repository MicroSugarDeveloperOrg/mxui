using Foundation;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.iOS;

public partial class TextBoxHandler
{
    private sealed class PreeditTextField : UIKit.UITextField
    {
        internal WeakReference<ITextInputPreeditTarget>? Target;
        internal bool IsReadOnly;
        internal int MaximumLength;
        public override void InsertText(string text) { if (!IsReadOnly) base.InsertText(text); }
        public override void InsertText(string text, string[] alternatives, UIKit.UITextAlternativeStyle style)
        { if (!IsReadOnly) base.InsertText(text, alternatives, style); }
        public override void InsertAttributedText(NSAttributedString text) { if (!IsReadOnly) base.InsertAttributedText(text); }
        public override void DeleteBackward() { if (!IsReadOnly) base.DeleteBackward(); }
        public override void ReplaceText(UIKit.UITextRange range, string text) { if (!IsReadOnly) base.ReplaceText(range, text); }
        public override void SetMarkedText(string? text, NSRange range) { if (!IsReadOnly) base.SetMarkedText(text ?? string.Empty, range); }
        public override void Cut(NSObject? sender) { if (!IsReadOnly) base.Cut(sender); }
        public override bool CanPerform(ObjCRuntime.Selector action, NSObject? sender)
        {
            if (IsReadOnly && action.Name is "cut:" or "paste:" or "delete:" or "replace:" or "_promptForReplace:") return false;
            return base.CanPerform(action, sender);
        }
        public override void Paste(NSObject? sender)
        { if (IsReadOnly) return; if (Target?.TryGetTarget(out var target) == true) target.CancelOwnedPreedit(); base.Paste(sender); }
        public override void PressesBegan(NSSet<UIKit.UIPress> presses, UIKit.UIPressesEvent evt)
        { if (!Route(presses, true)) base.PressesBegan(presses, evt); }
        public override void PressesEnded(NSSet<UIKit.UIPress> presses, UIKit.UIPressesEvent evt)
        { if (!Route(presses, false)) base.PressesEnded(presses, evt); }
        public override void PressesCancelled(NSSet<UIKit.UIPress> presses, UIKit.UIPressesEvent evt)
        { Route(presses, false); base.PressesCancelled(presses, evt); }
        private bool Route(NSSet<UIKit.UIPress> presses, bool down)
        {
            if (!OperatingSystem.IsIOSVersionAtLeast(13, 4) || Target is null || !Target.TryGetTarget(out var target) || down && !target.HasOwnedPreedit) return false;
            var handled = false;
            foreach (var press in presses)
            {
                if (press.Key is not { } key) continue;
                var translated = IosKeyMap.ToKey(key.KeyCode); if (translated == Key.None) continue;
                if (down) KeyboardState.Press(translated); else KeyboardState.Release(translated);
                var args = new KeyEventArgs(translated, IosKeyMap.ToModifiers(key.ModifierFlags));
                target.ProcessPreeditKey(args, down); handled |= args.Handled;
            }
            return handled;
        }
    }
}
