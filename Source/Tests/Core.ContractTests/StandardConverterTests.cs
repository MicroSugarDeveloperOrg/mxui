using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard static converters (BoolConverters, ObjectConverters, StringConverters) and TextDecorations.</summary>
[TestClass]
public sealed class StandardConverterTests
{
    private static object? Convert(IValueConverter converter, object? value, object? parameter = null)
        => converter.Convert(value, typeof(object), parameter, CultureInfo.InvariantCulture);

    [TestMethod]
    public void ConvertersFollowTheStandardSemantics()
    {
        Assert.AreEqual(false, Convert(BoolConverters.Not, true));
        Assert.AreEqual(true, BoolConverters.Not.ConvertBack(false, typeof(bool), null, CultureInfo.InvariantCulture));
        Assert.AreEqual(true, BoolConverters.And.Convert(new object?[] { true, true }, typeof(bool), null, CultureInfo.InvariantCulture));
        Assert.AreEqual(false, BoolConverters.And.Convert(new object?[] { true, false }, typeof(bool), null, CultureInfo.InvariantCulture));
        Assert.AreEqual(true, BoolConverters.Or.Convert(new object?[] { false, true }, typeof(bool), null, CultureInfo.InvariantCulture));
        Assert.AreEqual(true, Convert(ObjectConverters.IsNull, null));
        Assert.AreEqual(true, Convert(ObjectConverters.IsNotNull, 3));
        Assert.AreEqual(true, Convert(ObjectConverters.Equal, "a", "a"));
        Assert.AreEqual(true, Convert(ObjectConverters.NotEqual, "a", "b"));
        Assert.AreEqual(true, Convert(StringConverters.IsNullOrEmpty, ""));
        Assert.AreEqual(true, Convert(StringConverters.IsNotNullOrEmpty, "x"));
    }

    [TestMethod]
    public void TextDecorationsAreFreshSingleLineCollections()
    {
        var first = TextDecorations.Underline; var second = TextDecorations.Underline;
        Assert.AreNotSame(first, second);
        Assert.AreEqual(TextDecorationKind.Strikethrough, TextDecorations.Strikethrough.Single().Location);
    }

    [TestMethod]
    public void StaticConvertersCompileInBindings()
    {
        var properties = new Dictionary<string, MicroSugar.Mxui.Drawing.Css.Compiler.DrawingCssPropertySymbol>
        { ["visible"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.IsVisibleProperty", MicroSugar.Mxui.Drawing.Css.Compiler.DrawingCssValueKind.Boolean) };
        var objects = new Dictionary<string, MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectSymbol>
        { ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlContentKind.None, ["visible"]) };
        var sources = new Dictionary<string, MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlBindingSourceSymbol>
        { ["Flag"] = new("global::Sample.Model", "Flag", MicroSugar.Mxui.Drawing.Css.Compiler.DrawingCssValueKind.Boolean) };
        var generated = MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectCompiler.Compile(
            "<DrawingButton xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" visible=\"{Binding Flag, Converter={x:Static BoolConverters.Not}}\" />",
            "Generated", "Factory", objects, properties, bindingSources: sources);
        StringAssert.Contains(generated, "global::MicroSugar.Mxui.Data.BoolConverters.Not");
        Assert.ThrowsExactly<FormatException>(() => MicroSugar.Mxui.Drawing.Css.Compiler.DrawingXamlObjectCompiler.Compile(
            "<DrawingButton xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" visible=\"{Binding Flag, Converter={x:Static Some.Other}}\" />",
            "Generated", "Factory", objects, properties, bindingSources: sources));
    }
}
