using Foundation;
using MicroSugar.Mxui.Input;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>Standard TextInputContentType as UIKit text input traits (keyboard layout and AutoFill content kind), shared by
/// native editors and drawn surfaces. Masking stays with SecureTextEntry (IsPassword).</summary>
internal static class IOSTextInputContent
{
    internal static void Apply(UITextField field, TextInputContentType type)
    {
        var keyboard = type switch
        {
            TextInputContentType.Alpha => UIKeyboardType.AsciiCapable,
            TextInputContentType.Digits or TextInputContentType.Pin => UIKeyboardType.NumberPad,
            TextInputContentType.Number => UIKeyboardType.DecimalPad,
            TextInputContentType.Email => UIKeyboardType.EmailAddress,
            TextInputContentType.Url => UIKeyboardType.Url,
            TextInputContentType.Social => UIKeyboardType.Twitter,
            TextInputContentType.Search => UIKeyboardType.WebSearch,
            _ => UIKeyboardType.Default
        };
        if (field.KeyboardType != keyboard) field.KeyboardType = keyboard;
        field.TextContentType = type switch
        {
            TextInputContentType.Email => UITextContentType.EmailAddress,
            TextInputContentType.Url => UITextContentType.Url,
            TextInputContentType.Name => UITextContentType.Name,
            TextInputContentType.Password => UITextContentType.Password,
            // UIKit's managed setter requires a value even when clearing the AutoFill hint.
            _ => NSString.Empty
        };
    }
}
