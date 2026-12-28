// 与 ButtonHandler/TextBlockHandler 同一套别名约定：裸名 Size 被 Core 抢走。
using WinFormsSize = System.Drawing.Size;
using Rectangle = System.Drawing.Rectangle;

using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// <see cref="ITextBlock"/> 的原生控件。文字由 GDI（<see cref="TextRenderer"/>）按
/// <see cref="Measure"/> 的同一组格式绘制，<see cref="TextMeasurer"/> 也调用它，所以量出来的就是画出来的。
/// </summary>
/// <remarks>
/// 不用 <see cref="Label"/> 自己的绘制：它按 <c>UseCompatibleTextRendering</c> 可能改用 GDI+，
/// 折行位置与 GDI 测量不同，而且没有“不换行”的开关。
/// </remarks>
internal sealed class TextLabel : Label
{
    private TextLayoutWrapping _wrapping;
    private TextLayoutTrimming _trimming;
    private int? _maxLines;
    private ToolTip? _trimmedText;

    internal TextLabel()
    {
        AutoSize = false;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal TextLayoutWrapping Wrapping { get => _wrapping; set { if (_wrapping != value) { _wrapping = value; Invalidate(); } } }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal TextLayoutTrimming Trimming { get => _trimming; set { if (_trimming != value) { _trimming = value; Invalidate(); } } }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int? MaxLines { get => _maxLines; set { if (_maxLines != value) { _maxLines = value; Invalidate(); } } }

    // Wrap 时 TextBoxControl 让放不下的长单词在字符处断开，与其他平台一致。
    // NoPrefix：文字中的 & 原样显示，不当作快捷键标记。
    private static TextFormatFlags Flags(TextLayoutWrapping wrapping)
        => TextFormatFlags.NoPrefix |
           (wrapping == TextLayoutWrapping.Wrap ? TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl : TextFormatFlags.Default);

    /// <summary>文字需要的尺寸，单位是物理像素。</summary>
    /// <param name="text">文字。</param>
    /// <param name="font">GDI 字体。</param>
    /// <param name="width">可用宽度；只在换行时起作用，<see cref="int.MaxValue"/> 表示不限。</param>
    /// <param name="wrapping">是否换行。</param>
    /// <param name="maxLines">行数上限。</param>
    internal static WinFormsSize Measure(string text, System.Drawing.Font font, int width, TextLayoutWrapping wrapping, int? maxLines)
    {
        var size = TextRenderer.MeasureText(text, font, new WinFormsSize(width, int.MaxValue), Flags(wrapping));
        return maxLines is { } lines && lines > 0 ? new WinFormsSize(size.Width, Math.Min(size.Height, LinesHeight(font, lines))) : size;
    }

    private static int LinesHeight(System.Drawing.Font font, int lines)
        => (int)Math.Min(int.MaxValue, (long)TextRenderer.MeasureText("0", font, new WinFormsSize(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix).Height * lines);

    /// <summary>放不下时，在字符或单词边界截断并加省略号；放得下时原样返回。</summary>
    /// <remarks>
    /// 不用 GDI 的省略标志：<c>DT_WORD_ELLIPSIS</c> 只处理单个放不下的单词，不处理超出行数的内容，
    /// 单行时也不在单词边界截断。规则与自绘后端相同：单词以空白分隔，一个都放不下时只留省略号。
    /// </remarks>
    internal static string Trim(string text, System.Drawing.Font font, WinFormsSize area, TextLayoutWrapping wrapping, TextLayoutTrimming trimming)
    {
        if (trimming == TextLayoutTrimming.None) return text;
        bool Fits(string value)
        {
            var size = Measure(value, font, area.Width, wrapping, null);
            return size.Width <= area.Width && size.Height <= area.Height;
        }
        if (Fits(text)) return text;
        if (wrapping == TextLayoutWrapping.Wrap) return Shorten(text, trimming, Fits);

        // 不换行时各行互不影响：过宽的行各自截断，行数放不下时最后一行也要带省略号。
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var visible = Math.Clamp(area.Height / LinesHeight(font, 1), 1, lines.Length);
        bool FitsWidth(string value) => Measure(value, font, int.MaxValue, wrapping, null).Width <= area.Width;
        for (var i = 0; i < visible; i++)
        {
            var hidden = i == visible - 1 && visible < lines.Length;
            if (hidden && FitsWidth(lines[i] + Ellipsis)) lines[i] += Ellipsis;
            else if (hidden || !FitsWidth(lines[i])) lines[i] = Shorten(lines[i], trimming, FitsWidth);
        }
        return string.Join('\n', lines, 0, visible);
    }

    private const string Ellipsis = "…";

    // 前缀越长占的地方越大，可以二分查找。
    private static string Shorten(string text, TextLayoutTrimming trimming, Func<string, bool> fits)
    {
        var ends = System.Globalization.StringInfo.ParseCombiningCharacters(text);
        if (trimming == TextLayoutTrimming.WordEllipsis)
            ends = Array.FindAll(ends, end => end > 0 && char.IsWhiteSpace(text[end]) && !char.IsWhiteSpace(text[end - 1]));
        string Prefix(int index) => index < 0 ? Ellipsis : text[..ends[index]].TrimEnd() + Ellipsis;
        int low = -1, high = ends.Length - 1;
        while (low < high)
        {
            var middle = low + (high - low + 1) / 2;
            if (fits(Prefix(middle))) low = middle; else high = middle - 1;
        }
        return Prefix(low);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var area = ClientRectangle;
        if (area.Width <= 0 || area.Height <= 0 || Text.Length == 0) { ShowTrimmedText(false); return; }
        var needed = Measure(Text, Font, area.Width, Wrapping, null);
        if (MaxLines is { } lines && lines > 0) area.Height = Math.Min(area.Height, LinesHeight(Font, lines));
        var flags = Flags(Wrapping);
        var trimmed = Trimming != TextLayoutTrimming.None && (needed.Width > area.Width || needed.Height > area.Height);
        var text = trimmed ? Trim(Text, Font, area.Size, Wrapping, Trimming) : Text;
        switch (TextAlign)
        {
            case ContentAlignment.TopRight: flags |= TextFormatFlags.Right; break;
            case ContentAlignment.MiddleCenter:
                flags |= TextFormatFlags.HorizontalCenter;
                // GDI 只会把单行文字垂直居中，多行时自己算。
                var slack = ClientSize.Height - Math.Min(needed.Height, area.Height);
                if (slack > 0) area = new Rectangle(area.X, slack / 2, area.Width, area.Height);
                break;
        }
        TextRenderer.DrawText(e.Graphics, text, Font, area, Enabled ? ForeColor : System.Drawing.SystemColors.GrayText, flags);
        ShowTrimmedText(trimmed);
    }

    // 与 Label.AutoEllipsis 相同：文字被省略时，悬停显示全文。
    private void ShowTrimmedText(bool trimmed)
    {
        if (!trimmed && _trimmedText is null) return;
        var text = trimmed ? Text : null;
        _trimmedText ??= new ToolTip();
        if (_trimmedText.GetToolTip(this) != (text ?? string.Empty)) _trimmedText.SetToolTip(this, text);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _trimmedText?.Dispose(); _trimmedText = null; }
        base.Dispose(disposing);
    }
}
