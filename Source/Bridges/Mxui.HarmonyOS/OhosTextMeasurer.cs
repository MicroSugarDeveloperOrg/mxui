using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS native text measurer implementing <see cref="IMeasureCapability{TRequest}"/>
/// over <c>OH_Drawing_Typography</c> (libnative_drawing.so, API 12+).
/// Synchronous and non-throwing: degrades to <see cref="Size.Zero"/> when the native
/// library is unavailable (e.g. desktop unit test hosts).
/// </summary>
public sealed unsafe class OhosTextMeasurer : IMeasureCapability<TextLayoutRequest>
{
    private readonly Func<string, double, double, Size>? _measureOverride;

    public OhosTextMeasurer() : this(null) { }

    internal OhosTextMeasurer(Func<string, double, double, Size>? measureOverride)
    {
        _measureOverride = measureOverride;
    }

    public bool IsSupported => _measureOverride is not null || HarmonyOSArkUI.Backend is not null;

    public Size Measure(TextLayoutRequest request)
    {
        if (request is null || string.IsNullOrEmpty(request.Text))
            return Size.Zero;

        double fontSize = request.Style.FontSize > 0 ? request.Style.FontSize : 15.0;
        double maxWidth = request.Constraint.Width > 0 && !double.IsInfinity(request.Constraint.Width) && !double.IsNaN(request.Constraint.Width)
            ? request.Constraint.Width
            : 100_000.0;

        try
        {
            if (_measureOverride is not null)
                return _measureOverride(request.Text, fontSize, maxWidth);

            // An unwrapped node shows one line however narrow it is.
            bool wrap = request.Wrapping == TextLayoutWrapping.Wrap;
            var size = MeasureNative(request.Text, request.Style, wrap ? maxWidth : 100_000.0, wrap ? request.MaxLines : 1, request.LineHeight);
            return new Size(Math.Min(size.Width, maxWidth), size.Height);
        }
        catch (Exception error)
        {
            HarmonyOSErrors.Log(error);
            return Size.Zero;
        }
    }

    internal static Size MeasureNative(string text, FontDescriptor style, double maxWidth, int? maxLines = null, double? lineHeight = null)
    {
        if (string.IsNullOrEmpty(text))
            return Size.Zero;

        double layoutWidth = maxWidth > 0 && !double.IsInfinity(maxWidth) && !double.IsNaN(maxWidth)
            ? maxWidth
            : 100_000.0;

        nint typoStyle = 0, textStyle = 0, handler = 0, typography = 0;
        try
        {
            var families = OhosTextStyle.Families(style, OhosTextStyle.Register, out _);
            nint fontCollection = OhosTextStyle.Collection;
            typoStyle = Abi.OH_Drawing_CreateTypographyStyle();
            textStyle = Abi.OH_Drawing_CreateTextStyle();
            if (fontCollection == 0 || typoStyle == 0 || textStyle == 0) return Size.Zero;

            OhosTextStyle.Apply(textStyle, ForNodes(style), families);
            if (maxLines is > 0) Abi.OH_Drawing_SetTypographyTextMaxLines(typoStyle, maxLines.Value);
            handler = Abi.OH_Drawing_CreateTypographyHandler(typoStyle, fontCollection);
            if (handler == 0) return Size.Zero;

            Abi.OH_Drawing_TypographyHandlerPushTextStyle(handler, textStyle);
            fixed (byte* ptr = OhosTextStyle.Utf8(text))
                Abi.OH_Drawing_TypographyHandlerAddText(handler, (nint)ptr);
            Abi.OH_Drawing_TypographyHandlerPopTextStyle(handler);

            typography = Abi.OH_Drawing_CreateTypography(handler);
            if (typography == 0) return Size.Zero;

            Abi.OH_Drawing_TypographyLayout(typography, layoutWidth);
            double width = Math.Max(0, Abi.OH_Drawing_TypographyGetLongestLine(typography));
            double height = lineHeight is > 0
                ? lineHeight.Value * (double)Abi.OH_Drawing_TypographyGetLineCount(typography)
                : Math.Max(0, Abi.OH_Drawing_TypographyGetHeight(typography));
            if (width > layoutWidth) width = layoutWidth;
            return new Size(Math.Ceiling(width), Math.Ceiling(height));
        }
        finally
        {
            if (typography != 0) Abi.OH_Drawing_DestroyTypography(typography);
            if (handler != 0) Abi.OH_Drawing_DestroyTypographyHandler(handler);
            if (textStyle != 0) Abi.OH_Drawing_DestroyTextStyle(textStyle);
            if (typoStyle != 0) Abi.OH_Drawing_DestroyTypographyStyle(typoStyle);
        }
    }

    /// <summary>What an ArkUI node shows of a request: it has no attribute for the font width.</summary>
    internal static FontDescriptor ForNodes(FontDescriptor style)
        => style.WithTypography(FontStretch.Normal, style.LetterSpacing, style.Features);
}
