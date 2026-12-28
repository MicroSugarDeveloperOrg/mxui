using System.Globalization;
using System.Text;

namespace MicroSugar.Mxui;

/// <summary>CF_HTML byte offsets, not UTF-16 character indices.</summary>
public static class WindowsHtmlClipboard
{
    public static string Encode(string fragment)
    {
        const string header = "Version:1.0\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        const string prefix = "<html><body><!--StartFragment-->";
        const string suffix = "<!--EndFragment--></body></html>";
        var start = string.Format(CultureInfo.InvariantCulture, header, 0, 0, 0, 0).Length;
        var first = start + Encoding.UTF8.GetByteCount(prefix); var last = first + Encoding.UTF8.GetByteCount(fragment);
        return string.Format(CultureInfo.InvariantCulture, header, start, last + Encoding.UTF8.GetByteCount(suffix), first, last) + prefix + fragment + suffix;
    }
    public static string Decode(string value)
    {
        if (!value.StartsWith("Version:", StringComparison.OrdinalIgnoreCase)) return value;
        int Offset(string key)
        {
            var start = value.IndexOf(key + ":", StringComparison.OrdinalIgnoreCase);
            if (start < 0) throw new FormatException("Missing CF_HTML offset.");
            start += key.Length + 1; var end = start;
            while (end < value.Length && char.IsDigit(value[end])) end++;
            return int.Parse(value.Substring(start, end - start), CultureInfo.InvariantCulture);
        }
        var bytes = Encoding.UTF8.GetBytes(value); var first = Offset("StartFragment"); var last = Offset("EndFragment");
        if (first < 0 || last < first || last > bytes.Length) throw new FormatException("Invalid CF_HTML offsets.");
        return new UTF8Encoding(false, true).GetString(bytes, first, last - first);
    }
}
