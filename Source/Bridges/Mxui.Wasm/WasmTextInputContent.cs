using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Wasm;

/// <summary>Standard TextInputContentType as the HTML inputmode hint, shared by native editors and drawn surfaces.</summary>
internal static class WasmTextInputContent
{
    internal static string InputMode(TextInputContentType type) => type switch
    {
        TextInputContentType.Digits or TextInputContentType.Pin => "numeric",
        TextInputContentType.Number => "decimal",
        TextInputContentType.Email => "email",
        TextInputContentType.Url => "url",
        TextInputContentType.Search => "search",
        _ => "text"
    };
}
