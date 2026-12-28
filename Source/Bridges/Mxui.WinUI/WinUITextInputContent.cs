using MicroSugar.Mxui.Input;
using Microsoft.UI.Xaml.Input;

namespace MicroSugar.Mxui.WinUI;

/// <summary>Standard TextInputContentType as a XAML InputScope (touch keyboard layout), shared by native editors and the
/// drawn surface's IME proxy. A Normal editor with a Search return key keeps the search scope.</summary>
internal static class WinUITextInputContent
{
    internal static InputScope Scope(TextInputContentType type, TextInputReturnKey returnKey)
    {
        var name = type switch
        {
            TextInputContentType.Alpha => InputScopeNameValue.AlphanumericHalfWidth,
            TextInputContentType.Digits => InputScopeNameValue.Digits,
            TextInputContentType.Pin => InputScopeNameValue.NumericPin,
            TextInputContentType.Number => InputScopeNameValue.Number,
            TextInputContentType.Email => InputScopeNameValue.EmailSmtpAddress,
            TextInputContentType.Url => InputScopeNameValue.Url,
            TextInputContentType.Name => InputScopeNameValue.PersonalFullName,
            TextInputContentType.Password => InputScopeNameValue.Password,
            TextInputContentType.Social => InputScopeNameValue.Chat,
            TextInputContentType.Search => InputScopeNameValue.Search,
            _ => returnKey == TextInputReturnKey.Search ? InputScopeNameValue.Search : InputScopeNameValue.Default
        };
        var scope = new InputScope();
        scope.Names.Add(new InputScopeName { NameValue = name });
        return scope;
    }
}
