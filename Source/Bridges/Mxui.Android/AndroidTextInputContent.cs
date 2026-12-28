using Android.Text;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Android;

/// <summary>Standard TextInputContentType as an Android EditorInfo input type, shared by native editors and drawn surfaces.
/// Password input stays masked whatever the content kind; multi-line applies to text classes only.</summary>
internal static class AndroidTextInputContent
{
    internal static InputTypes For(TextInputContentType type, bool password, bool multiline)
    {
        if (type is TextInputContentType.Digits or TextInputContentType.Pin or TextInputContentType.Number)
        {
            var number = InputTypes.ClassNumber;
            if (type == TextInputContentType.Number) number |= InputTypes.NumberFlagDecimal | InputTypes.NumberFlagSigned;
            if (password || type == TextInputContentType.Pin) number |= InputTypes.NumberVariationPassword;
            return number;
        }
        if (password || type == TextInputContentType.Password)
            return InputTypes.ClassText | InputTypes.TextVariationPassword | InputTypes.TextFlagNoSuggestions;
        var text = InputTypes.ClassText | type switch
        {
            TextInputContentType.Email => InputTypes.TextVariationEmailAddress,
            TextInputContentType.Url => InputTypes.TextVariationUri,
            TextInputContentType.Name => InputTypes.TextVariationPersonName | InputTypes.TextFlagCapWords,
            TextInputContentType.Social => InputTypes.TextVariationShortMessage,
            _ => (InputTypes)0
        };
        return multiline ? text | InputTypes.TextFlagMultiLine : text;
    }
}
