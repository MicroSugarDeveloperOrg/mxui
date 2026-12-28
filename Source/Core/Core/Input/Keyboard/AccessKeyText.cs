using System.Globalization;
using System.Text;

namespace MicroSugar.Mxui.Input;

/// <summary>Shared native/drawing mnemonic text syntax. Indices refer to displayed UTF-16 text.</summary>
public sealed class AccessKeyText
{
    private AccessKeyText(string text, string? key, int index, int length)
    { Text = text; AccessKey = key; AccessKeyIndex = index; AccessKeyLength = length; }
    public string Text { get; }
    public string? AccessKey { get; }
    public int AccessKeyIndex { get; }
    public int AccessKeyLength { get; }
    public static AccessKeyText Parse(string? text)
    {
        text ??= string.Empty;
        var display = new StringBuilder(text.Length);
        string? key = null;
        var keyIndex = -1;
        var keyLength = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '_' && index + 1 < text.Length)
            {
                if (text[index + 1] == '_') { display.Append('_'); index++; continue; }
                if (key is null)
                {
                    key = StringInfo.GetNextTextElement(text, index + 1);
                    keyIndex = display.Length; keyLength = key.Length;
                    continue;
                }
            }
            display.Append(text[index]);
        }
        return new AccessKeyText(display.ToString(), key, keyIndex, keyLength);
    }
}
