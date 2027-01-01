using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class ClrValueDiscoveryContractTests
{
    [TestMethod]
    public void StandardDrawingNamesRespectTemplateOwnerAndPropertyIdentity()
    {
        using var inputs = new Inputs();
        var theme = BuiltInCompilerMetadataContractTests.Compile("""
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:d="using:MicroSugar.Mxui.DrawControls" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <ControlTheme x:Key="{x:Type d:DrawingTextBlock}" TargetType="{x:Type d:DrawingTextBlock}">
                <Setter Property="d:DrawingTextElement.FontSize" Value="17" />
                <Setter Property="TextWrapping" Value="Wrap" />
              </ControlTheme>
            </ResourceDictionary>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, theme.Code, theme.Errors);
        StringAssert.Contains(theme.Generated, "FontSizeProperty");
        StringAssert.Contains(theme.Generated, "WrappingProperty");
        inputs.AssertCompiles(theme.Generated);

        foreach (var invalid in new[]
        {
            """<DrawingTextBlock xmlns="urn:mxui:drawing" Wrapping="Wrap" TextWrapping="NoWrap" />""",
            """<ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="using:MicroSugar.Mxui.DrawControls" TargetType="d:DrawingButton"><d:TextPresenter /></ControlTemplate>"""
        })
            Assert.AreNotEqual(0, BuiltInCompilerMetadataContractTests.Compile(invalid, discoveryContext: inputs.Context).Code);
    }

    [TestMethod]
    [DataRow("DrawingBorder TextElement.FontSize='17' TextElement.FontFamily='Arial' TextElement.FontStyle='Italic' TextElement.FontWeight='Bold'", "FontSizeProperty")]
    [DataRow("DrawingScrollViewer AllowAutoHide='False'", "AutoHideScrollBarsProperty")]
    [DataRow("DrawingBorder ScrollViewer.AllowAutoHide='False'", "AutoHideScrollBarsProperty")]
    [DataRow("DrawingTextBlock TextWrapping='Wrap' TextTrimming='CharacterEllipsis'", "TrimmingProperty")]
    [DataRow("DrawingTextBox", "DrawingTextBoxPresenter")]
    public void StandardDrawingMarkupNamesUseExistingMembers(string element, string member)
    {
        using var inputs = new Inputs();
        var markup = element == "DrawingTextBox"
            ? """<ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="using:MicroSugar.Mxui.DrawControls" TargetType="d:DrawingTextBox"><d:TextPresenter /></ControlTemplate>"""
            : $"<{element} xmlns='urn:mxui:drawing' />";
        var result = BuiltInCompilerMetadataContractTests.Compile(markup, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, member);
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void IdentityBindingUsesAssignableInterfaceAndRejectsOtherModels()
    {
        const string source = """
            #nullable enable
            using MicroSugar.Mxui;
            using MicroSugar.Mxui.Data;
            using MicroSugar.Mxui.DrawControls;
            namespace Example {
                public interface IDropHandler { }
                public sealed class Model : IDropHandler { }
                public sealed class Other { }
                public static class Drag {
                    public static readonly BindableProperty<DrawingElement, IDropHandler?> HandlerProperty =
                        BindableProperty<DrawingElement, IDropHandler?>.Create("Handler", null);
                    public static IDropHandler? GetHandler(DrawingElement view) => view.GetValue(HandlerProperty);
                    public static void SetHandler(DrawingElement view, IDropHandler? value) => view.SetValue(HandlerProperty, value);
                }
                public class DropView : DrawingPanel {
                    public static readonly BindableProperty<DropView, IDropHandler?> DropHandlerProperty =
                        BindableProperty<DropView, IDropHandler?>.Create("DropHandler", null);
                    public IDropHandler? DropHandler { get => GetValue(DropHandlerProperty); set => SetValue(DropHandlerProperty, value); }
                }
            }
            """;
        const string markup = """
            <DropView xmlns="using:Example" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                      x:DataType="e:Model" DropHandler="{Binding}" e:Drag.Handler="{Binding .}" />
            """;
        foreach (var reference in new[] { false, true })
        {
            using var inputs = new Inputs(source, reference);
            var valid = BuiltInCompilerMetadataContractTests.Compile(markup, discoveryContext: inputs.Context);
            Assert.AreEqual(0, valid.Code, valid.Errors);
            inputs.AssertCompiles(valid.Generated);
            var invalid = BuiltInCompilerMetadataContractTests.Compile(markup.Replace("e:Model", "e:Other"), discoveryContext: inputs.Context);
            Assert.AreNotEqual(0, invalid.Code);
            StringAssert.Contains(invalid.Errors, "requires a converter");
            StringAssert.Contains(invalid.Errors, "Other");
            StringAssert.Contains(invalid.Errors, "IDropHandler");
        }
    }

    private const string Code = """
        #nullable enable
        using System;
        using System.Collections.Generic;
        using System.Globalization;
        using MicroSugar.Mxui;
        using MicroSugar.Mxui.Data;
        using MicroSugar.Mxui.DrawControls;
        using MicroSugar.Mxui.Markup;
        using MicroSugar.Mxui.Media;
        using MicroSugar.Mxui.Typography;
        [assembly: XmlnsDefinition("urn:example:values", "Example")]
        namespace Example {
          [XamlValue("metric")]
          public readonly record struct Metric(int Amount) {
            public static Metric Parse(string text) => new(int.Parse(text, CultureInfo.InvariantCulture));
          }
          [XamlValue("meter-mode")]
          public enum MeterMode { Fast, Smooth }
          [XamlCollection("metrics")]
          public class MetricList : List<Metric> { }
          [XamlValue("range")]
          public readonly struct Range {
            [XamlConstructor]
            public Range(int minimum, int maximum, string label, bool enabled, double? scale, MeterMode? mode) { }
            [Obsolete("Wrong constructor overload", true)]
            public Range(double minimum, double maximum, object label, bool enabled, double? scale, MeterMode? mode) { }
          }
          [XamlValue("tag")]
          public sealed class Tag {
            [XamlConstructor]
            public static Tag Create(int amount, string? note) => throw new InvalidOperationException("Do not execute at build time");
            [Obsolete("Wrong factory overload", true)]
            public static Tag Create(double amount, object? note) => throw new InvalidOperationException();
          }
          [XamlValue("empty-value")]
          public sealed class EmptyValue { [XamlConstructor] public EmptyValue() { } }
          [XamlValue("appearance")]
          public readonly struct Appearance {
            [XamlConstructor]
            public Appearance(Brush? foreground, Thickness padding, GridLength track, CornerRadius corners,
                FontFamily family, FontWeight weight, FontStyle style, ImageSource? image) { }
            [Obsolete("Wrong brush overload", true)]
            public Appearance(SolidColorBrush? foreground, Thickness padding, GridLength track, CornerRadius corners,
                FontFamily family, FontWeight weight, FontStyle style, ImageSource? image) { }
          }
          public class Meter : DrawingPanel {
            public static readonly BindableProperty<Meter, Appearance> AppearanceProperty = BindableProperty<Meter, Appearance>.Create("Appearance", default);
            public Appearance Appearance { get => GetValue(AppearanceProperty); set => SetValue(AppearanceProperty, value); }
            public static readonly BindableProperty<Meter, Range> RangeProperty = BindableProperty<Meter, Range>.Create("Range", default);
            public Range Range { get => GetValue(RangeProperty); set => SetValue(RangeProperty, value); }
            public static readonly BindableProperty<Meter, Tag?> TagProperty = BindableProperty<Meter, Tag?>.Create("Tag", null);
            public Tag? Tag { get => GetValue(TagProperty); set => SetValue(TagProperty, value); }
            public static readonly BindableProperty<Meter, Metric> ReadingProperty = BindableProperty<Meter, Metric>.Create("Reading", default);
            public Metric Reading { get => GetValue(ReadingProperty); set => SetValue(ReadingProperty, value); }
            public static readonly BindableProperty<Meter, Metric?> OptionalReadingProperty = BindableProperty<Meter, Metric?>.Create("OptionalReading", null);
            public Metric? OptionalReading { get => GetValue(OptionalReadingProperty); set => SetValue(OptionalReadingProperty, value); }
            public static readonly BindableProperty<Meter, MeterMode> MeterModeProperty = BindableProperty<Meter, MeterMode>.Create("MeterMode", default);
            public MeterMode MeterMode { get => GetValue(MeterModeProperty); set => SetValue(MeterModeProperty, value); }
            public static readonly BindableProperty<Meter, MetricList?> SamplesProperty = BindableProperty<Meter, MetricList?>.Create("Samples", null);
            public MetricList? Samples { get => GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }
            public MetricList Readings { get; } = new();
          }
          public class Model {
            public Metric Reading { get; set; }
            public Metric? OptionalReading { get; set; }
            public MetricList? Samples { get; set; }
          }
          public class NativeMeter : MicroSugar.Mxui.TextBlock {
            public Tag? Tag { get; set; }
            public Appearance Appearance { get; set; }
            public Range Range { get; set; }
            public Metric Reading { get; set; }
            public MetricList? Samples { get; set; }
          }
          public static class Palette { public static Metric Initial => new(5); }
          [ContentProperty("Content")]
          public class Holder : DrawingContentControl { }
          public static class Converters { public static Metric? Identity(Metric? value) => value; public static Metric? IdentityBack(Metric? value) => value; }
        }
        """;
    [TestMethod]
    [DataRow("Items.Length, Mode=TwoWay", "requires a public setter")]
    [DataRow("Items.Missing", "at 'Missing'")]
    [DataRow("Items.Count", "at 'Count'")]
    [DataRow("Matrix[0]", "at '[0]'")]
    [DataRow("Unknown.Value", "at 'Value'")]
    public void InvalidArrayAndDynamicSegmentsAreDiagnosed(string path, string error)
    {
        using var inputs = new Inputs("""
            namespace Example;
            public class Model {
                public string[] Items => new string[0];
                public int[,] Matrix => new int[0,0];
                public dynamic Unknown => new object();
            }
            """);
        var result = BuiltInCompilerMetadataContractTests.Compile($$"""
            <DrawingButton xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                           x:DataType="e:Model" Content="{Binding {{path}}}" />
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(1, result.Code, result.Errors);
        StringAssert.Contains(result.Errors, path.Split(',')[0]);
        StringAssert.Contains(result.Errors, error);
    }

    private sealed class Inputs : IDisposable
    {
        // What an application project references: the shared framework and the Mxui assemblies. The test host's own
        // infrastructure (test platform, Roslyn, MSBuild, native codec wrappers) is not part of any page's context.
        private static readonly string[] DiscoveryReferences = BuildReferences();
        private static string[] BuildReferences()
        {
            var framework = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
            return ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => path != typeof(ClrValueDiscoveryContractTests).Assembly.Location &&
                    (path.StartsWith(framework, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path).StartsWith("Mxui.", StringComparison.OrdinalIgnoreCase)))
                .Append(typeof(DrawingPanel).Assembly.Location).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        private readonly string root = Path.Combine(Path.GetTempPath(), "mxui-clr-values-" + Guid.NewGuid().ToString("N"));
        private readonly string code;
        private readonly string[] references;
        internal string Context { get; }
        internal Inputs(string? source = null, bool referenceLibrary = false)
        {
            code = source ?? Code;
            Directory.CreateDirectory(root);
            var path = Path.Combine(root, "Library.cs"); Context = Path.Combine(root, "types.txt");
            references = DiscoveryReferences;
            File.WriteAllText(path, code);
            if (referenceLibrary)
            {
                var library = Path.Combine(root, "Library.dll");
                var compilation = CSharpCompilation.Create("ValueLibrary", [CSharpSyntaxTree.ParseText(code)],
                    references.Select(reference => MetadataReference.CreateFromFile(reference)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
                var result = compilation.Emit(library);
                Assert.IsTrue(result.Success, string.Join("\n", result.Diagnostics));
                references = references.Append(library).ToArray();
                File.WriteAllLines(Context, references.Select(reference => "R|" + reference));
                code = "";
            }
            else File.WriteAllLines(Context, references.Select(reference => "R|" + reference).Append("S|" + path));
        }
        internal void AssertCompiles(string generated, string? check = null)
        {
            var compilation = CSharpCompilation.Create("GeneratedValues", [CSharpSyntaxTree.ParseText(code), CSharpSyntaxTree.ParseText(generated), CSharpSyntaxTree.ParseText(check ?? "")],
                references.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var errors = compilation.GetDiagnostics().Where(error => error.Severity == DiagnosticSeverity.Error).ToArray();
            Assert.AreEqual(0, errors.Length, string.Join("\n", errors.Select(error => error.ToString())));
            var nullWarnings = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Id is "CS8600" or "CS8604" or "CS8669").ToArray();
            Assert.AreEqual(0, nullWarnings.Length, string.Join("\n", nullWarnings.Select(diagnostic => diagnostic.ToString())));
            if (check is null) return;
            using var buffer = new MemoryStream();
            var emit = compilation.Emit(buffer);
            Assert.IsTrue(emit.Success, string.Join("\n", emit.Diagnostics));
            System.Reflection.Assembly.Load(buffer.ToArray()).GetType("Example.Check")!.GetMethod("Run")!.Invoke(null, null);
        }
        public void Dispose() => Directory.Delete(root, true);
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UncataloguedThirdPartyPropertiesAndOpaqueValuesAreDiscovered(bool referenceLibrary)
    {
        var code = Code + """
            namespace Example {
              public sealed class OpaquePayload { }
              public sealed class Envelope<T> { }
              public readonly record struct OpaqueStamp(long Value);
              public class DynamicBase : Meter {
                static DynamicBase() => throw new System.Exception("Discovery must not execute library initializers.");
                public static readonly BindableProperty<DynamicBase, OpaquePayload?> PayloadProperty =
                    BindableProperty<DynamicBase, OpaquePayload?>.Create("Payload", null);
                public OpaquePayload? Payload { get => GetValue(PayloadProperty); set => SetValue(PayloadProperty, value); }
                public static readonly BindableProperty<DynamicBase, Envelope<OpaquePayload>?> NestedProperty =
                    BindableProperty<DynamicBase, Envelope<OpaquePayload>?>.Create("Nested", null);
                public Envelope<OpaquePayload>? Nested { get => GetValue(NestedProperty); set => SetValue(NestedProperty, value); }
                public static readonly BindableProperty<DynamicBase, OpaqueStamp> StampProperty =
                    BindableProperty<DynamicBase, OpaqueStamp>.Create("Stamp", default);
                public OpaqueStamp Stamp { get => GetValue(StampProperty); set => SetValue(StampProperty, value); }
                public static readonly BindableProperty<DynamicBase, double> ThresholdProperty =
                    BindableProperty<DynamicBase, double>.Create("Threshold", 0);
                public double Threshold { get => GetValue(ThresholdProperty); set => SetValue(ThresholdProperty, value); }
              }
              public sealed class DynamicDerived : DynamicBase { }
              public sealed class DynamicModel {
                public OpaquePayload? Payload { get; set; }
                public OpaqueStamp Stamp { get; set; }
                public Envelope<OpaquePayload>? Nested { get; set; }
              }
            }
            """;
        using var inputs = new Inputs(code, referenceLibrary);
        var markup = BuiltInCompilerMetadataContractTests.Compile("""
            <DynamicDerived xmlns="using:Example" xmlns:e="using:Example"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                            x:DataType="e:DynamicModel" Threshold="2.5"
                            Payload="{Binding Payload, Mode=TwoWay}"
                            Stamp="{Binding Stamp, Mode=TwoWay}" Nested="{Binding Nested, Mode=TwoWay}" />
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, markup.Code, markup.Errors); inputs.AssertCompiles(markup.Generated);
        StringAssert.Contains(markup.Generated, "DynamicBase.PayloadProperty");
        StringAssert.Contains(markup.Generated, "OpaqueStamp");
        var styles = BuiltInCompilerMetadataContractTests.Compile("DynamicDerived { threshold: 4; }",
            extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, styles.Code, styles.Errors); inputs.AssertCompiles(styles.Generated);
        StringAssert.Contains(styles.Generated, "DynamicBase.ThresholdProperty");
        var invalid = BuiltInCompilerMetadataContractTests.Compile("""
            <DynamicDerived xmlns="using:Example" Payload="invented-payload-syntax"/>
            """, discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, invalid.Code, "An opaque CLR binding contract must not invent a CSS/XAML literal parser.");
    }

    [TestMethod]
    public void SourceValuesEnumsAndStaticMembersGenerateTypedFactories()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Meter xmlns="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
              Reading="3" OptionalReading="{x:Static Palette.Initial}" MeterMode="smooth" />
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Metric.Parse(\"3\")");
        StringAssert.Contains(result.Generated, "MeterMode.Smooth");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void OrdinaryPayloadNamedContentDoesNotPoisonUnrelatedTypeDiscovery()
    {
        using var inputs = new Inputs(Code + "\nnamespace Example { public class PayloadLeaf : DrawingControl { public int Content { get; set; } } }");
        var result = BuiltInCompilerMetadataContractTests.Compile("<PayloadLeaf xmlns=\"using:Example\" />", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
        var child = BuiltInCompilerMetadataContractTests.Compile("<PayloadLeaf xmlns=\"using:Example\"><Meter /></PayloadLeaf>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, child.Code, "An unrelated payload is not a 2D markup child slot.");
    }

    [TestMethod]
    public void ExplicitUnsupportedContentSlotStillProducesAnError()
    {
        using var inputs = new Inputs(Code + "\nnamespace Example { [ContentProperty(\"Content\")] public class BadSlot : DrawingControl { public int Content { get; set; } } }");
        var result = BuiltInCompilerMetadataContractTests.Compile("<BadSlot xmlns=\"using:Example\" />", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code); StringAssert.Contains(result.Errors, "Unsupported content property");
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ParameterizedMembersGenerateStaticCallsFromSourceAndReferences(bool referenceLibrary)
    {
        using var inputs = new Inputs(referenceLibrary: referenceLibrary);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Meter xmlns="using:Example" Range='1, 9, "中文, (label)\\n", true, 1.25, smooth' Tag='4, null'/>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "new global::Example.Range(");
        StringAssert.Contains(result.Generated, "global::Example.Tag.Create(");
        StringAssert.Contains(result.Generated, "(int)(4), default(string)");
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void ParameterizedValuesShareResourcesCssAndNativeDeclarations()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            :root { --range: range(-1, 9, "text, (quoted)", false, null, fast); }
            Meter { range: var(--range, range(0, 1, "fallback", true, 2e-2, null)); tag: tag(3, "note"); }
            """, extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
        result = BuiltInCompilerMetadataContractTests.Compile("""
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <e:Range x:Key="range">1, 2, "resource", true, null, null</e:Range>
              <e:Tag x:Key="tag">3, "static factory"</e:Tag>
              <e:EmptyValue x:Key="empty"/>
            </ResourceDictionary>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "new global::Example.EmptyValue()");
        inputs.AssertCompiles(result.Generated);
        result = BuiltInCompilerMetadataContractTests.Compile("""
            <Window xmlns="using:MicroSugar.Mxui" xmlns:e="using:Example">
              <e:NativeMeter Range='1, 2, "native", true, null, smooth'/>
            </Window>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    [DataRow("oops, 2, \"a\", true, null, fast")]
    [DataRow("2147483648, 2, \"a\", true, null, fast")]
    [DataRow("1, 2, a, true, null, fast")]
    [DataRow("1, 2, \"\\q\", true, null, fast")]
    [DataRow("1, 2, \"a\", yes, null, fast")]
    [DataRow("1, 2, \"a\", true, abc, fast")]
    [DataRow("1, 2, \"a\", true, 1e999, fast")]
    [DataRow("1, 2, \"a\", true, null, 1")]
    [DataRow("1, 2, null, true, null, fast")]
    [DataRow("null, 2, \"a\", true, null, fast")]
    [DataRow("1, 2, \"a\", true, null")]
    [DataRow("1, 2, \"a\", true, null, fast, 7")]
    [DataRow("1, 2, \"a\", true, null, fast,")]
    public void InvalidParameterizedLiteralsFailDuringCompilation(string literal)
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\" Range='" + literal + "'/>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        result = BuiltInCompilerMetadataContractTests.Compile("Meter { range: range(" + literal + "); }", extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
    }
    [TestMethod]
    [DataRow("public Range(int minimum", "private Range(int minimum")]
    [DataRow("public Range(int minimum", "public Range(long minimum")]
    [DataRow("public Range(int minimum", "public Range(ref int minimum")]
    [DataRow("MeterMode? mode)", "MeterMode? mode = null)")]
    [DataRow("public static Tag Create(int amount", "public Tag Create(int amount")]
    [DataRow("public static Tag Create(int amount", "public static Tag? Create(int amount")]
    [DataRow("public static Tag Create(int amount", "public static Tag Create<T>(int amount")]
    [DataRow("public Range(double minimum", "[XamlConstructor] public Range(double minimum")]
    [DataRow("string? note)", "params string[] note)")]
    public void InvalidSelectedSignaturesFailEvenWhenUnused(string before, string after)
    {
        using var inputs = new Inputs(Code.Replace(before, after, StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\" Reading=\"1\"/>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "XamlConstructor");
    }
    [TestMethod]
    public void ParameterizedCollectionElementsUseTheSameArgumentGrammar()
    {
        using var inputs = new Inputs(Code.Replace("List<Metric>", "List<Range>", StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Meter xmlns="using:Example"><Meter.Samples><Range>1, 2, "item", true, null, fast</Range></Meter.Samples></Meter>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
        result = BuiltInCompilerMetadataContractTests.Compile("Meter { samples: metrics(range(1, 2, \"item\", true, null, fast)); }",
            extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void ParameterCountBoundAndEscapedStringsAreValidated()
    {
        var parameters = string.Join(", ", Enumerable.Range(0, 16).Select(index => "int p" + index));
        var code = Code + "namespace Example { [XamlValue(\"many\")] public class Many { [XamlConstructor] public Many(" + parameters + ") { } } }";
        using (var inputs = new Inputs(code))
        {
            var numbers = string.Join(",", Enumerable.Range(0, 16));
            var result = BuiltInCompilerMetadataContractTests.Compile("""
                <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                """ + "<e:Many x:Key=\"many\">" + numbers + "</e:Many></ResourceDictionary>", discoveryContext: inputs.Context);
            Assert.AreEqual(0, result.Code, result.Errors);
            inputs.AssertCompiles(result.Generated);
        }
        using (var inputs = new Inputs(code.Replace(parameters, parameters + ", int p16", StringComparison.Ordinal)))
        {
            var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\"/>", discoveryContext: inputs.Context);
            Assert.AreNotEqual(0, result.Code);
            StringAssert.Contains(result.Errors, "16 parameters");
        }
        using (var inputs = new Inputs())
        {
            var result = BuiltInCompilerMetadataContractTests.Compile("""
                Meter { tag: tag(-2, "中文, \"quoted\" \\ \n \t \u0000 \u2028"); }
                """, extension: ".mxcss", discoveryContext: inputs.Context);
            Assert.AreEqual(0, result.Code, result.Errors);
            inputs.AssertCompiles(result.Generated);
        }
    }
    [TestMethod]
    public void RecordPrimaryConstructorCanBeSelectedExplicitly()
    {
        using var inputs = new Inputs(Code.Replace("public readonly record struct Metric(int Amount)",
            "[method: XamlConstructor] public readonly record struct Metric(int Amount)", StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\" Reading=\"8\" Samples=\"1;2\"/>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "new global::Example.Metric((int)(8))");
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void RefStructsCannotBecomeSharedStyleValues()
    {
        using var inputs = new Inputs(Code + "namespace Example { [XamlValue(\"ref-value\")] public ref struct RefValue { [XamlConstructor] public RefValue(int value) { } } }");
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\"/>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "Invalid XAML value contract");
    }
    [TestMethod]
    [DataRow("null, null")]
    [DataRow("4, true")]
    public void NullableIntegerAndBooleanArgumentsPreserveSelectedSignature(string literal)
    {
        using var inputs = new Inputs(Code.Replace("Create(int amount, string? note)", "Create(int? amount, bool? note)", StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\" Tag='" + literal + "'/>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void FrameworkEnumParametersReuseCoreLiteralValidation()
    {
        using var inputs = new Inputs(Code.Replace("Create(int amount, string? note)",
            "Create(int amount, MicroSugar.Mxui.Orientation? note)", StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("Meter { tag: tag(1, horizontal); }", extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void LegacyParsePayloadRemainsOpaqueAtBuildTime()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\" Reading=\"not-a-number\"/>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Metric.Parse(\"not-a-number\")");
        inputs.AssertCompiles(result.Generated);
    }
    private const string Composite = "brush(rgba(22,119,255,0.5)), thickness(1,2,3,4), grid-length(2*), corner-radius(4,8), font-family(embedded(\"body\"), \"Example Sans\", system), font-weight(bold), font-style(italic), image-source(asset(\"badge, (v1).png\"))";
    [TestMethod]
    public void ZeroStarCompositeParameterCompilesInXamlAndCss()
    {
        using var inputs = new Inputs();
        var literal = Composite.Replace("grid-length(2*)", "grid-length(0*)", StringComparison.Ordinal);
        var xaml = BuiltInCompilerMetadataContractTests.Compile($"<Meter xmlns='using:Example' Appearance='{literal}'/>", discoveryContext: inputs.Context);
        var css = BuiltInCompilerMetadataContractTests.Compile($"Meter {{ appearance: appearance({literal}); }}", extension: ".mxcss", discoveryContext: inputs.Context);
        foreach (var result in new[] { xaml, css })
        {
            Assert.AreEqual(0, result.Code, result.Errors);
            StringAssert.Contains(result.Generated, "GridLength.Star(0d)");
            inputs.AssertCompiles(result.Generated);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SharedCompositeArgumentsCompileFromSourceAndReferences(bool referenceLibrary)
    {
        using var inputs = new Inputs(referenceLibrary: referenceLibrary);
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\" Appearance='" + Composite + "'/>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "new global::MicroSugar.Mxui.Thickness(1d, 2d, 3d, 4d)");
        StringAssert.Contains(result.Generated, "GridLength.Star(2d)");
        StringAssert.Contains(result.Generated, "FontFamily.Embedded(\"body\")");
        StringAssert.Contains(result.Generated, "ImageSource.FromAsset(\"badge, (v1).png\")");
        inputs.AssertCompiles(result.Generated);
        result = BuiltInCompilerMetadataContractTests.Compile(":root { --appearance: appearance(" + Composite + "); } Meter { appearance: var(--appearance, appearance(" + Composite + ")); }",
            extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void CompositeResourcesCollectionsAndNativeDeclarationsShareTheSameContract()
    {
        using var inputs = new Inputs(Code.Replace("List<Metric>", "List<Appearance>", StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Meter xmlns="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            """ + "<Meter.Resources><Appearance x:Key=\"appearance\">" + Composite + "</Appearance></Meter.Resources>"
                + "<Meter.Samples><Appearance>" + Composite + "</Appearance></Meter.Samples></Meter>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
        result = BuiltInCompilerMetadataContractTests.Compile("Meter { samples: metrics(appearance(" + Composite + ")); }", extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
        result = BuiltInCompilerMetadataContractTests.Compile("<Window xmlns=\"using:MicroSugar.Mxui\" xmlns:e=\"using:Example\"><e:NativeMeter Appearance='" + Composite + "'/></Window>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void NullableCompositeArgumentsAreSignatureTypedAndWarningFree()
    {
        var source = Code.Replace("Thickness padding", "Thickness? padding", StringComparison.Ordinal)
            .Replace("GridLength track", "GridLength? track", StringComparison.Ordinal)
            .Replace("CornerRadius corners", "CornerRadius? corners", StringComparison.Ordinal)
            .Replace("FontFamily family", "FontFamily? family", StringComparison.Ordinal)
            .Replace("FontWeight weight", "FontWeight? weight", StringComparison.Ordinal)
            .Replace("FontStyle style", "FontStyle? style", StringComparison.Ordinal);
        using var inputs = new Inputs(source);
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\" Appearance='null, null, null, null, null, null, null, null'/>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "default(global::MicroSugar.Mxui.Thickness?)");
        StringAssert.Contains(result.Generated, "default(global::MicroSugar.Mxui.Media.Brush)");
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void CompositeFactoryArgumentsAreStaticAndDoNotExecuteUserCode()
    {
        var source = Code.Replace("public Appearance(", "public static Appearance Create(", StringComparison.Ordinal)
            .Replace("FontStyle style, ImageSource? image) { }", "FontStyle style, ImageSource? image) => throw new InvalidOperationException();", StringComparison.Ordinal);
        using var inputs = new Inputs(source, referenceLibrary: true);
        var result = BuiltInCompilerMetadataContractTests.Compile("Meter { appearance: appearance(" + Composite + "); }", extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "global::Example.Appearance.Create(");
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    [DataRow("brush(rgba(22,119,255,0.5))", "brush(rgb(1,2))")]
    [DataRow("brush(rgba(22,119,255,0.5))", "brush(not-a-brush)")]
    [DataRow("brush(rgba(22,119,255,0.5))", "thickness(1)")]
    [DataRow("thickness(1,2,3,4)", "thickness(1,2,3)")]
    [DataRow("thickness(1,2,3,4)", "thickness(NaN)")]
    [DataRow("thickness(1,2,3,4)", "null")]
    [DataRow("grid-length(2*)", "grid-length(-1)")]
    [DataRow("grid-length(2*)", "grid-length(1e999)")]
    [DataRow("corner-radius(4,8)", "corner-radius(Infinity)")]
    [DataRow("font-family(embedded(\"body\"), \"Example Sans\", system)", "font-family(system, \"Arial\")")]
    [DataRow("font-family(embedded(\"body\"), \"Example Sans\", system)", "null")]
    [DataRow("font-weight(bold)", "font-weight(1001)")]
    [DataRow("image-source(asset(\"badge, (v1).png\"))", "image-source(url(\"https://example.test/a.png\"))")]
    [DataRow("image-source(asset(\"badge, (v1).png\"))", "image-source(file(\"bad\\q\"))")]
    [DataRow("brush(rgba(22,119,255,0.5))", "brush(#fff) brush(#000)")]
    public void InvalidCompositeParametersFailDuringXamlAndCssCompilation(string before, string after)
    {
        using var inputs = new Inputs();
        var literal = Composite.Replace(before, after, StringComparison.Ordinal);
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\" Appearance='" + literal + "'/>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        result = BuiltInCompilerMetadataContractTests.Compile("Meter { appearance: appearance(" + literal + "); }", extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
    }
    [TestMethod]
    [DataRow("Brush? foreground", "Color foreground")]
    [DataRow("Brush? foreground", "SolidColorBrush? foreground")]
    [DataRow("Thickness padding", "object padding")]
    [DataRow("Thickness padding", "Metric padding")]
    [DataRow("Thickness padding", "MicroSugar.Mxui.Rendering.DrawingTransform padding")]
    public void CompositeParameterCatalogRemainsBounded(string before, string after)
    {
        using var inputs = new Inputs(Code.Replace(before, after, StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\"/>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "Unsupported XamlConstructor parameter");
    }
    [TestMethod]
    public void NestedFrameworkStringsAreCanonicalizedBeforeCSharpEmission()
    {
        using var inputs = new Inputs();
        var literal = Composite.Replace("font-family(embedded(\"body\"), \"Example Sans\", system)",
            "font-family(\"名字\\n\\\"\\u0000\", system)", StringComparison.Ordinal)
            .Replace("image-source(asset(\"badge, (v1).png\"))", "image-source(file(\"folder\\/badge.png\"))", StringComparison.Ordinal);
        var result = BuiltInCompilerMetadataContractTests.Compile("Meter { appearance: appearance(" + literal + "); }", extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "folder/badge.png");
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void CustomValuesSupportTypedTwoWayBindingAndNullableConverters()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Meter xmlns="using:Example" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model"
              Reading="{Binding Reading, Mode=TwoWay}" Samples="{Binding Samples}"
              OptionalReading="{Binding OptionalReading, Mode=TwoWay, Converter=e:Converters.Identity}" />
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "global::Example.Metric?");
        StringAssert.Contains(result.Generated, "IdentityBack");
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void CollectionsSupportWritableAndReadOnlySlotsAndTypedResources()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Meter xmlns="using:Example" xmlns:v="urn:example:values" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Meter.Resources><v:Metric x:Key="baseline">4</v:Metric><v:MetricList x:Key="history"><v:Metric>5</v:Metric></v:MetricList></Meter.Resources>
              <Meter.Samples><v:Metric>1</v:Metric><v:Metric>2</v:Metric></Meter.Samples>
              <Meter.Readings><v:Metric>3</v:Metric></Meter.Readings>
            </Meter>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Samples = new global::Example.MetricList");
        StringAssert.Contains(result.Generated, "Readings.Add");
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void CssValuesVariablesCollectionsAndFallbacksUseSameContracts()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            :root { --reading: metric(7); --history: metrics(metric(1), metric(2)); }
            Meter { reading: var(--reading, metric(0)); optional-reading: null; meter-mode: meter-mode(fast); samples: var(--history, metrics()); }
            """, extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Metric.Parse(\"7\")");
        StringAssert.Contains(result.Generated, "MetricList");
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    [DataRow("[XamlValue(\"metric\")]", "[XamlValue(\"brush\")]")]
    [DataRow("public static Metric Parse", "private static Metric Parse")]
    [DataRow("Parse(string text)", "Parse(int text)")]
    [DataRow("[XamlCollection(\"metrics\")]", "[XamlCollection(\"metric\")]")]
    public void InvalidContractsFailAtBuildTime(string before, string after)
    {
        using var inputs = new Inputs(Code.Replace(before, after, StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\" Reading=\"1\"/>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
    }
    // Standard implicit text conversion: a string target formats any source; a source-writing one parses numbers, Boolean,
    // date, time and character sources back.
    [TestMethod]
    public void StringTargetsFormatAndParseOtherSources()
    {
        using var inputs = new Inputs("""
            namespace Example;
            public sealed class Model
            {
                public int Count { get; set; }
                public int? Age { get; set; }
                public double Price { get; set; }
                public System.DateTime When { get; set; }
                public object? Tag { get; set; }
            }
            """);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model">
              <DrawingTextBlock Text="{Binding Count}"/>
              <DrawingTextBlock Text="{Binding Tag}"/>
              <DrawingTextBlock Text="{Binding When}"/>
              <DrawingTextBox Text="{Binding Age, Mode=TwoWay}"/>
              <DrawingTextBox Text="{Binding Price, Mode=TwoWay}"/>
            </DrawingStack>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "BindingText.Format(value)");
        StringAssert.Contains(result.Generated, "BindingText.TryConvertBack(value, global::System.TypeCode.Int32, true)");
        StringAssert.Contains(result.Generated, "BindingText.TryConvertBack(value, global::System.TypeCode.Double, false)");
        inputs.AssertCompiles(result.Generated);
        var objectWrite = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTextBox xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model" Text="{Binding Tag, Mode=TwoWay}"/>
            """, discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, objectWrite.Code, "An object source has no parse-back form.");
        StringAssert.Contains(objectWrite.Errors, "requires a converter");
    }

    [TestMethod]
    public void BindsTextTwoWayToExactIntegralAndFloatingPointTypes()
    {
        using var inputs = new Inputs("""
            namespace Example;
            public class EditorModel
            {
                public float Rate { get; set; }
                public long? Count { get; set; }
                public decimal Amount { get; set; }
                public ushort Limit { get; set; }
            }
            """);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:EditorModel">
              <DrawingTextBox Text="{Binding Rate, Mode=TwoWay}" />
              <DrawingTextBox Text="{Binding Count, Mode=TwoWay}" />
              <DrawingTextBox Text="{Binding Amount, Mode=TwoWay}" />
              <DrawingTextBox Text="{Binding Limit, Mode=TwoWay}" />
            </DrawingStack>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "BindingText.TryConvertBack(value, global::System.TypeCode.Single, false)");
        StringAssert.Contains(result.Generated, "BindingText.TryConvertBack(value, global::System.TypeCode.Int64, true)");
        StringAssert.Contains(result.Generated, "BindingText.TryConvertBack(value, global::System.TypeCode.Decimal, false)");
        StringAssert.Contains(result.Generated, "BindingText.TryConvertBack(value, global::System.TypeCode.UInt16, false)");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("urn:mxui:drawing")]
    [DataRow("http://www.microsugar.com/mxui")]
    public void ElementNameOnNamedRootUsesItsGeneratedPartialClass(string xmlns)
    {
        using var inputs = new Inputs("""
            namespace Example;
            public partial class Generated : MicroSugar.Mxui.DrawControls.DrawingUserControl
            {
                public string Caption { get; set; } = "Page title";
            }
            """);
        var result = BuiltInCompilerMetadataContractTests.Compile($$"""
            <DrawingUserControl xmlns="{{xmlns}}" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                x:Class="Example.Generated" x:Name="page">
              <DrawingTextBlock Text="{Binding Caption, ElementName=page}" />
            </DrawingUserControl>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "((global::Example.Generated)source).Caption");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void ReadOnlyTwoWayBindingDiagnosticNamesItsAttributeAndLine()
    {
        using var inputs = new Inputs("""
            namespace Example;
            public class Model { public string Caption { get; } = "Read only"; }
            """);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTextBox xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                            x:DataType="e:Model"
                            Text="{Binding Caption, Mode=TwoWay}" />
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(1, result.Code);
        StringAssert.Contains(result.Errors, "Input.mxaml(3,");
        StringAssert.Contains(result.Errors, "error MXUI1099:");
        StringAssert.Contains(result.Errors, "requires a public setter");
    }

    [TestMethod]
    public void ConverterResourceCompilesNamedPropertiesAndRejectsUnknownOnes()
    {
        using var inputs = new Inputs("""
            using System;
            using System.Globalization;
            using MicroSugar.Mxui.Data;
            namespace Example;
            public class PrefixConverter : IValueConverter
            {
                public IValueConverter? KeySelector { get; set; }
                public string Prefix { get; set; } = "";
                public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Prefix + value;
                public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value;
            }
            """);
        const string dictionary = """
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <e:PrefixConverter x:Key="localizer" Prefix="Page: " />
            </ResourceDictionary>
            """;
        var result = BuiltInCompilerMetadataContractTests.Compile(dictionary, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "new global::Example.PrefixConverter() { @Prefix = \"Page: \" }");
        inputs.AssertCompiles(result.Generated);
        var nested = dictionary.Replace(" />", "><e:PrefixConverter.KeySelector><e:PrefixConverter /></e:PrefixConverter.KeySelector></e:PrefixConverter>", StringComparison.Ordinal);
        var selected = BuiltInCompilerMetadataContractTests.Compile(nested, discoveryContext: inputs.Context);
        Assert.AreEqual(0, selected.Code, selected.Errors);
        StringAssert.Contains(selected.Generated, "@KeySelector = new global::Example.PrefixConverter()");
        inputs.AssertCompiles(selected.Generated);
        Assert.AreEqual(1, BuiltInCompilerMetadataContractTests.Compile(nested.Replace("<e:PrefixConverter />", "<e:PrefixConverter /><e:PrefixConverter />", StringComparison.Ordinal), discoveryContext: inputs.Context).Code);
        var rejected = BuiltInCompilerMetadataContractTests.Compile(dictionary.Replace("Prefix=", "Typo=", StringComparison.Ordinal),
            discoveryContext: inputs.Context);
        Assert.AreEqual(1, rejected.Code);
        StringAssert.Contains(rejected.Errors, "Input.mxaml(2,");
        StringAssert.Contains(rejected.Errors, "Unknown or readonly converter property 'Typo'");
    }

    [TestMethod]
    public void BindingTextFormatsAndParsesWithTheCurrentCulture()
    {
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.AreEqual("1,5", MicroSugar.Mxui.Data.BindingText.Format(1.5));
            Assert.AreEqual(1.5, MicroSugar.Mxui.Data.BindingText.ParseDouble("1,5", nullable: false));
            Assert.AreEqual(1234, MicroSugar.Mxui.Data.BindingText.ParseInteger(" 1.234 ", nullable: false));
            Assert.IsNull(MicroSugar.Mxui.Data.BindingText.ParseInteger("", nullable: true), "Empty text is null for a nullable source.");
            Assert.ThrowsExactly<FormatException>(() => MicroSugar.Mxui.Data.BindingText.ParseInteger("", nullable: false));
            Assert.ThrowsExactly<FormatException>(() => MicroSugar.Mxui.Data.BindingText.ParseInteger("abc", nullable: false));
            Assert.IsNull(MicroSugar.Mxui.Data.BindingText.Format(null));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = saved; }
    }

    [TestMethod]
    public void DifferentCustomTypesRequireAConverterAndEnumsRejectNumbers()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Meter xmlns="using:Example" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model" MeterMode="{Binding Reading}"/>
            """, discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "requires a converter");
        result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\" MeterMode=\"123\"/>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
    }
    [TestMethod]
    public void CollectionsRejectWrongElementType()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Meter xmlns="using:Example"><Meter.Samples><MeterMode>Fast</MeterMode></Meter.Samples></Meter>
            """, discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
    }
    [TestMethod]
    public void CompiledThirdPartyLibraryNeedsNoSymbolOrSourceFile()
    {
        using var inputs = new Inputs(referenceLibrary: true);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Meter xmlns="urn:example:values" Reading="9" MeterMode="fast"><Meter.Readings><Metric>2</Metric></Meter.Readings></Meter>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Metric.Parse(\"9\")");
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void TemplateBindingAndStandaloneResourceDictionaryUseCustomIdentities()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:e="using:Example" TargetType="e:Meter">
              <e:Meter Reading="{TemplateBinding Reading}" />
            </ControlTemplate>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
        result = BuiltInCompilerMetadataContractTests.Compile("""
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <e:Metric x:Key="reading">6</e:Metric>
              <e:MetricList x:Key="history"><e:Metric>1</e:Metric></e:MetricList>
            </ResourceDictionary>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }
    private const string NamedRange = "<e:Range Maximum=\"9\" Minimum=\"1\" Label=\"中文, (label)\" Enabled=\"true\" Scale=\"{x:Null}\" Mode=\"smooth\"/>";

    [TestMethod]
    public void StyleAssetsPreserveCustomValueNamespaceAndSelectedConstructor()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("<Styles xmlns=\"using:MicroSugar.Mxui.DrawControls\" xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Style Selector=\"Meter\"><Setter Property=\"Range\"><Setter.Value>" + NamedRange + "</Setter.Value></Setter></Style></Styles>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void FrameworkGridLengthObjectSetterUsesDiscoveredPropertyType()
    {
        var members = "public static readonly BindableProperty<Meter, GridLength> TrackProperty = BindableProperty<Meter, GridLength>.Create(\"Track\", GridLength.Auto); public GridLength Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }";
        using var inputs = new Inputs(Code.Replace("public class Meter : DrawingPanel {", "public class Meter : DrawingPanel { " + members, StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <StyleSheet xmlns="urn:mxui:drawing-style" xmlns:c="using:MicroSugar.Mxui">
              <Style Selector="Meter"><Setter Property="Track"><Setter.Value><c:GridLength>2*</c:GridLength></Setter.Value></Setter></Style>
            </StyleSheet>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "GridLength.Star(2d)");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NativeSharedFrameworkValuesAreDiscoveredFromSourceAndReferences(bool referenceLibrary)
    {
        var members = "public FontFamily Family { get; set; } = FontFamily.System; public Thickness Insets { get; set; } public FontWeight Weight { get; set; } public ImageSource? Icon { get; set; } public Brush? Ink { get; set; } public GridLength Track { get; set; }";
        using var inputs = new Inputs(Code.Replace("public class NativeMeter : MicroSugar.Mxui.TextBlock {", "public class NativeMeter : MicroSugar.Mxui.TextBlock { " + members, StringComparison.Ordinal), referenceLibrary);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Window xmlns="using:MicroSugar.Mxui" xmlns:e="using:Example" xmlns:c="using:MicroSugar.Mxui" xmlns:f="using:MicroSugar.Mxui.Typography" xmlns:m="using:MicroSugar.Mxui.Media" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <e:NativeMeter>
                <e:NativeMeter.Family><f:FontFamily>system</f:FontFamily></e:NativeMeter.Family>
                <e:NativeMeter.Insets><c:Thickness>4,8</c:Thickness></e:NativeMeter.Insets>
                <e:NativeMeter.Weight><f:FontWeight>bold</f:FontWeight></e:NativeMeter.Weight>
                <e:NativeMeter.Icon><x:Null/></e:NativeMeter.Icon>
                <e:NativeMeter.Ink><m:SolidColorBrush Color="#1677ff"/></e:NativeMeter.Ink>
                <e:NativeMeter.Track><c:GridLength>2*</c:GridLength></e:NativeMeter.Track>
              </e:NativeMeter>
            </Window>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "GridLength.Star(2d)");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NamedXamlValuesUseSelectedSignatureFromSourceAndReferences(bool referenceLibrary)
    {
        using var inputs = new Inputs(referenceLibrary: referenceLibrary);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <e:Meter xmlns:e="urn:example:values" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <e:Meter.Range><e:Range Maximum="9" Minimum="1" Label="中文, (label)" Enabled="true" Scale="{x:Null}" Mode="smooth"/></e:Meter.Range>
              <e:Meter.Tag><e:Tag Note="null" Amount="4"/></e:Meter.Tag>
            </e:Meter>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "new global::Example.Range((int)(1), (int)(9)");
        StringAssert.Contains(result.Generated, "global::Example.Tag.Create((int)(4), (string)(\"null\"))");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void ParameterPropertyElementsAcceptTypedLeavesAndNullableValues()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <e:Meter xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <e:Meter.Range><e:Range Maximum="9" Enabled="true" Mode="smooth">
                <e:Range.Minimum><x:Int32>1</x:Int32></e:Range.Minimum>
                <e:Range.Label>{}{literal}</e:Range.Label>
                <e:Range.Scale><x:Null/></e:Range.Scale>
              </e:Range></e:Meter.Range>
              <e:Meter.Tag><x:Null/></e:Meter.Tag>
            </e:Meter>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "\"{literal}\"");
        StringAssert.Contains(result.Generated, "default(global::Example.Tag)");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void CompositeNamedArgumentsAcceptNaturalXamlAndGradientBrushObjects()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <e:Meter xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:m="using:MicroSugar.Mxui.Media">
              <e:Meter.Appearance>
                <e:Appearance Padding="1,2,3,4" Track="2*" Corners="4,8" Family="system" Weight="bold" Style="italic" Image="{x:Null}">
                  <e:Appearance.Foreground><m:LinearGradientBrush StartPoint="0,0" EndPoint="1,0">
                    <m:GradientStop Color="#1677ff" Offset="0"/><m:GradientStop Color="#ffffff" Offset="1"/>
                  </m:LinearGradientBrush></e:Appearance.Foreground>
                </e:Appearance>
              </e:Meter.Appearance>
            </e:Meter>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "LinearGradientBrush");
        StringAssert.Contains(result.Generated, "(global::MicroSugar.Mxui.Media.Brush)");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void StructuredFrameworkValuesWorkInConstructorArgumentsAndCollections(bool referenceLibrary)
    {
        var source = Code.Replace("namespace Example {", "namespace Example { [XamlCollection(\"insets-list\")] public class InsetsList : List<Thickness> { }", StringComparison.Ordinal)
            .Replace("public class Meter : DrawingPanel {", "public class Meter : DrawingPanel { public static readonly BindableProperty<Meter, InsetsList?> InsetValuesProperty = BindableProperty<Meter, InsetsList?>.Create(\"InsetValues\", null); public InsetsList? InsetValues { get => GetValue(InsetValuesProperty); set => SetValue(InsetValuesProperty, value); }", StringComparison.Ordinal);
        using var inputs = new Inputs(source, referenceLibrary);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <e:Meter xmlns:e="using:Example" xmlns:c="using:MicroSugar.Mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <e:Meter.Appearance>
                <e:Appearance Foreground="{x:Null}" Family="system" Weight="bold" Style="normal" Image="{x:Null}">
                  <e:Appearance.Padding><c:Thickness Left="4" Top="8"/></e:Appearance.Padding>
                  <e:Appearance.Corners><c:CornerRadius TopLeft="6"/></e:Appearance.Corners>
                  <e:Appearance.Track><c:GridLength Value="2" GridUnitType="Star"/></e:Appearance.Track>
                </e:Appearance>
              </e:Meter.Appearance>
              <e:Meter.InsetValues><c:Thickness Left="4"/><c:Thickness>1,2</c:Thickness></e:Meter.InsetValues>
              <e:Meter.Resources><e:InsetsList x:Key="values"><c:Thickness Left="4"/></e:InsetsList></e:Meter.Resources>
            </e:Meter>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Thickness(4d, 8d, 0d, 0d)");
        StringAssert.Contains(result.Generated, "CornerRadius(6d, 0d, 0d, 0d)");
        StringAssert.Contains(result.Generated, "GridLength.Star(2d)");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void NamedValuesWorkInDictionariesCollectionsAndLocalThemeResources()
    {
        using var inputs = new Inputs(Code.Replace("MetricList : List<Metric>", "MetricList : List<Range>", StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <e:Tag x:Key="tag" Amount="3" Note="{x:Null}"/>
              <e:MetricList x:Key="ranges"><e:Range Minimum="0" Maximum="9" Label="resource" Enabled="true" Scale="1" Mode="fast"/></e:MetricList>
            </ResourceDictionary>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
        result = BuiltInCompilerMetadataContractTests.Compile("""
            <e:Meter xmlns:e="using:Example" xmlns:d="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <e:Meter.Samples><e:Range Minimum="0" Maximum="9" Label="inline" Enabled="true" Scale="1" Mode="fast"/></e:Meter.Samples>
              <e:Meter.Resources>
                <e:Range x:Key="range" Minimum="0" Maximum="9" Label="local" Enabled="true" Scale="1" Mode="fast"/>
                <d:ThemeDictionary Variant="Dark"><e:Tag x:Key="tag" Amount="3" Note="{x:Null}"/></d:ThemeDictionary>
              </e:Meter.Resources>
            </e:Meter>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("StyleSheet", "urn:mxui:drawing-style", "<Style Selector=\"Meter\">", "</Style>")]
    [DataRow("ControlTheme", "urn:mxui:drawing-theme", "", "")]
    public void SetterValueAcceptsCustomObjectForStylesAndControlThemes(string root, string ns, string begin, string end)
    {
        using var inputs = new Inputs();
        var target = root == "ControlTheme" ? " TargetType=\"e:Meter\"" : "";
        var result = BuiltInCompilerMetadataContractTests.Compile($"<{root} xmlns=\"{ns}\" xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"{target}>{begin}<Setter Property=\"Range\"><Setter.Value>{NamedRange}</Setter.Value></Setter>{end}</{root}>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void TemplatesAcceptNamedValuesOnVisualsResourcesAndOwnedBlueprints()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="e:Holder">
              <e:Holder>
                <e:Holder.Resources>
                  <e:Tag x:Key="tag" Amount="3" Note="{x:Null}"/>
                  <e:Meter x:Key="clone" x:Shared="False" Tag="{StaticResource tag}">
                    <e:Meter.Range><e:Range Minimum="0" Maximum="9" Label="blueprint" Enabled="true" Scale="1" Mode="fast"/></e:Meter.Range>
                  </e:Meter>
                </e:Holder.Resources>
                <e:Holder.Content>{StaticResource clone}</e:Holder.Content>
              </e:Holder>
            </ControlTemplate>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(result.Generated, "global::Example.Tag.Create\\(").Count);
        inputs.AssertCompiles(result.Generated);
        result = BuiltInCompilerMetadataContractTests.Compile("<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"e:Meter\"><e:Meter><e:Meter.Range>" + NamedRange + "</e:Meter.Range></e:Meter></ControlTemplate>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NativePropertyElementsSupportValuesAndNullableSlots(bool referenceLibrary)
    {
        using var inputs = new Inputs(referenceLibrary: referenceLibrary);
        var result = BuiltInCompilerMetadataContractTests.Compile("<Window xmlns=\"using:MicroSugar.Mxui\" xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><e:NativeMeter><e:NativeMeter.Range>" + NamedRange + "</e:NativeMeter.Range><e:NativeMeter.Tag><x:Null/></e:NativeMeter.Tag></e:NativeMeter></Window>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("<e:Tag Amount=\"1\"/>")]
    [DataRow("<e:Tag Amount=\"1\" Note=\"text\" Extra=\"2\"/>")]
    [DataRow("<e:Tag Amount=\"1\" Note=\"text\"><e:Tag.Amount>2</e:Tag.Amount></e:Tag>")]
    [DataRow("<e:Tag Amount=\"{x:Null}\" Note=\"text\"/>")]
    [DataRow("<e:Tag Amount=\"1\" Note=\"{Binding Caption}\"/>")]
    [DataRow("<e:Tag Amount=\"1\" Note=\"{StaticResource note}\"/>")]
    [DataRow("<e:Tag Amount=\"1\" Note=\"{x:Static Palette.Initial}\"/>")]
    [DataRow("<e:Tag Amount=\"1\" Note=\"text\">mixed</e:Tag>")]
    [DataRow("<e:Tag Amount=\"1\" Note=\"text\" x:Name=\"tag\"/>")]
    [DataRow("<e:Tag Note=\"text\"><e:Tag.Amount><x:Double>1</x:Double></e:Tag.Amount></e:Tag>")]
    [DataRow("<e:Tag Note=\"text\"><e:Tag.Amount><x:Int32>1</x:Int32><x:Int32>2</x:Int32></e:Tag.Amount></e:Tag>")]
    [DataRow("<e:Tag Note=\"text\"><e:Tag.Amount Bad=\"1\">1</e:Tag.Amount></e:Tag>")]
    [DataRow("<e:Tag Note=\"text\"><e:Tag.Amount>1</e:Tag.Amount><e:Tag.Amount>2</e:Tag.Amount></e:Tag>")]
    [DataRow("<e:Metric Amount=\"1\"/>")]
    [DataRow("<e:Range Minimum=\"0\" Maximum=\"1\" Label=\"text\" Enabled=\"true\" Scale=\"abc\" Mode=\"fast\"/>")]
    public void InvalidNamedXamlObjectsFailAtBuildTime(string entry)
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("<ResourceDictionary xmlns=\"urn:mxui:drawing-resources\" xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" + entry.Insert(entry.IndexOf(' '), " x:Key=\"value\"") + "</ResourceDictionary>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
    }

    [TestMethod]
    [DataRow("<e:Meter Tag='1, null'><e:Meter.Tag><e:Tag Amount=\"1\" Note=\"text\"/></e:Meter.Tag></e:Meter>")]
    [DataRow("<e:Meter><e:Meter.Range><x:Null/></e:Meter.Range></e:Meter>")]
    [DataRow("<e:Meter><e:Meter.Range><e:Tag Amount=\"1\" Note=\"text\"/></e:Meter.Range></e:Meter>")]
    [DataRow("<e:Meter><e:Meter.Tag><e:Tag Amount=\"1\" Note=\"text\"/><e:Tag Amount=\"2\" Note=\"text\"/></e:Meter.Tag></e:Meter>")]
    [DataRow("<e:Meter><e:Tag Amount=\"1\" Note=\"text\"/></e:Meter>")]
    [DataRow("<e:NativeMeter Tag='1, null'><e:NativeMeter.Tag><x:Null/></e:NativeMeter.Tag></e:NativeMeter>")]
    public void InvalidCustomPropertyElementsFailAtBuildTime(string body)
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile(body.Insert(body.IndexOf('>'), " xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\""), discoveryContext: inputs.Context);
        if (body.Contains("NativeMeter", StringComparison.Ordinal))
            result = BuiltInCompilerMetadataContractTests.Compile("<Window xmlns=\"using:MicroSugar.Mxui\" xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" + body + "</Window>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
    }

    [TestMethod]
    public void CaseCollidingConstructorParametersAreRejectedDuringDiscovery()
    {
        using var inputs = new Inputs(Code.Replace("string? note)", "string? Amount)", StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\"/>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "Ambiguous XamlConstructor parameter names");
    }

    [TestMethod]
    [DataRow("<e:MetricList><e:Metric>1</e:Metric><e:Metric>9</e:Metric></e:MetricList>")]
    [DataRow("<e:MetricList/>")]
    [DataRow("<x:Null/>")]
    public void WritableCollectionsAcceptExplicitCollectionObjectsOrNull(string value)
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("<e:Meter xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><e:Meter.Samples>" + value + "</e:Meter.Samples></e:Meter>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("<Setter Property=\"Tag\" Value=\"1, null\"><Setter.Value><e:Tag Amount=\"1\" Note=\"text\"/></Setter.Value></Setter>")]
    [DataRow("<Setter Property=\"Range\"><Setter.Value><x:Null/></Setter.Value></Setter>")]
    [DataRow("<Setter Property=\"Range\"><Setter.Value><e:Tag Amount=\"1\" Note=\"text\"/></Setter.Value></Setter>")]
    [DataRow("<Setter Property=\"Tag\"><Setter.Value><e:Tag Amount=\"1\" Note=\"text\"/></Setter.Value><Setter.Value><x:Null/></Setter.Value></Setter>")]
    public void InvalidObjectSetterDeclarationsFailAtBuildTime(string setter)
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("<StyleSheet xmlns=\"urn:mxui:drawing-style\" xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Style Selector=\"Meter\">" + setter + "</Style></StyleSheet>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
    }

    [TestMethod]
    public void NamedValueDeclarationsRetainArgumentAndCollectionBounds()
    {
        using var inputs = new Inputs(Code.Replace("MetricList : List<Metric>", "MetricList : List<Range>", StringComparison.Ordinal));
        var prefix = "<ResourceDictionary xmlns=\"urn:mxui:drawing-resources\" xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">";
        var result = BuiltInCompilerMetadataContractTests.Compile(prefix + "<e:MetricList x:Key=\"ranges\">" + string.Concat(Enumerable.Repeat(NamedRange, 129)) + "</e:MetricList></ResourceDictionary>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "128");
        result = BuiltInCompilerMetadataContractTests.Compile(prefix + "<e:Tag x:Key=\"tag\" Amount=\"1\" Note=\"" + new string('a', 4097) + "\"/></ResourceDictionary>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "4096");
    }

    [TestMethod]
    [DataRow("false")]
    [DataRow("[1]")]
    [DataRow("[\"Missing\"]")]
    [DataRow("[\"Amount\",\"Amount\"]")]
    public void InvalidNativeNullableMetadataProducesCompilerDiagnostics(string options)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("<Window xmlns=\"using:MicroSugar.Mxui\"/>",
            extensions: "{\"nativeObjects\":{\"Example\":{\"type\":\"global::Example.NativeMeter\",\"content\":\"None\",\"properties\":{\"Amount\":\"Integer\"},\"nullableProperties\":" + options + "}}}");
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "MXUI");
        Assert.IsFalse(result.Errors.Contains("Unhandled exception", StringComparison.Ordinal));
    }

    [TestMethod]
    public void SampleUsesLiveTypedBindingAndIndependentCollections()
    {
        // This is a detached Core binding test, not a platform-dispatch test.
        // A previous test's application may own a different test thread/queue.
        var application = MxuiApplication.SharedApplication;
        MxuiApplication.SharedApplication = null!;
        try
        {
            var model = new MicroSugar.Mxui.RenderSample.RenderSampleMetricModel();
            using var meter = new MicroSugar.Mxui.RenderSample.DrawingSampleMeter();
            using var other = new MicroSugar.Mxui.RenderSample.DrawingSampleMeter();
            meter.SamplePresets = new() { new(1), new(2) };
            other.SamplePresets = new() { new(3) };
            meter.SamplePresets.Add(new(4));
            Assert.AreEqual(1, other.SamplePresets.Count);
            meter.SetBinding(MicroSugar.Mxui.RenderSample.DrawingSampleMeter.SampleReadingProperty,
                new MicroSugar.Mxui.Data.TypedBinding<MicroSugar.Mxui.RenderSample.RenderSampleMetricModel, MicroSugar.Mxui.RenderSample.SampleMetric>(
                    model, static source => source.Reading, nameof(model.Reading)));
            Assert.AreEqual(7, meter.SampleReading.Amount);
            model.Advance();
            Assert.AreEqual(8, meter.SampleReading.Amount);
        }
        finally { MxuiApplication.SharedApplication = application!; }
    }
    [TestMethod]
    public void GeneratedSampleRunsCustomCssVariableAndClickBinding()
    {
        TestAppContext.EnsureInitialized();
        using var window = new MicroSugar.Mxui.RenderSample.RenderSampleWindow();
        var stack = (DrawingStack)window.CustomValueScene.Children.Single();
        var meter = stack.Children.OfType<MicroSugar.Mxui.RenderSample.DrawingSampleMeter>().Single();
        Assert.AreEqual(MicroSugar.Mxui.RenderSample.SampleMeterMode.Detailed, meter.SampleMode);
        Assert.AreEqual(2, meter.SamplePresets!.Count);
        Assert.AreEqual(new MicroSugar.Mxui.RenderSample.SampleRange(0, 100), meter.SampleRange);
        Assert.AreEqual("TYPED FACTORY", meter.SampleLabel.Text);
        Assert.AreEqual(new Thickness(4, 0), meter.SampleLayout.Insets);
        Assert.AreEqual(GridLength.Star(2), meter.SampleLayout.Track);
        Assert.AreEqual(new CornerRadius(6), meter.SampleLayout.Corners);
        Assert.AreEqual(MicroSugar.Mxui.Typography.FontWeight.Bold, meter.SampleAppearance.Weight);
        Assert.AreEqual(new MicroSugar.Mxui.Media.SolidColorBrush(MicroSugar.Mxui.Media.Color.FromArgb(255, 22, 119, 255)), meter.SampleAppearance.Foreground);
        var caption = (DrawingTextBlock)meter.Children.Single();
        Assert.AreEqual(meter.SampleAppearance.Foreground, caption.Foreground);
        Assert.AreEqual(meter.SampleLayout.Insets, caption.Margin);
        stack.Children.OfType<DrawingButton>().Single().OnClick();
        Assert.AreEqual(8, meter.SampleReading.Amount);
    }
    [TestMethod]
    public void TypedVariableWrapperPreservesFallbackAndPropertyTypeValidation()
    {
        using var meter = new MicroSugar.Mxui.RenderSample.DrawingSampleMeter();
        var property = MicroSugar.Mxui.RenderSample.DrawingSampleMeter.SampleReadingProperty;
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any, [new DrawingStyleSetter(property,
                new DrawingStyleVariableReference("--missing", DrawingStyleLiteral.From(new MicroSugar.Mxui.RenderSample.SampleMetric(11))))])]);
        using (sheet.Attach(meter)) Assert.AreEqual(11, meter.SampleReading.Amount);
        Assert.AreEqual(0, meter.SampleReading.Amount);
        var invalid = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any, [new DrawingStyleSetter(property,
                new DrawingStyleVariableReference("--missing", DrawingStyleLiteral.From("wrong")))])]);
        Assert.ThrowsExactly<InvalidOperationException>(() => invalid.Attach(meter));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingStyleVariable("--raw", new object()));
    }
    [TestMethod]
    public void EnumKeywordMembersAreEscapedInGeneratedCode()
    {
        using var inputs = new Inputs(Code.Replace("{ Fast, Smooth }", "{ Fast, @default }", StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\" MeterMode=\"default\"/>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "MeterMode.@default");
        inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void CollectionSizeLimitAndEmptyInstanceAreChecked()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\"><Meter.Samples/></Meter>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
        var entries = string.Concat(Enumerable.Repeat("<Metric>1</Metric>", 129));
        result = BuiltInCompilerMetadataContractTests.Compile("<Meter xmlns=\"using:Example\"><Meter.Samples>" + entries + "</Meter.Samples></Meter>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "128");
    }
    [TestMethod]
    public void CustomCssLiteralCannotContainTwoTopLevelFunctionCalls()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("Meter { reading: metric(1), metric(2); }",
            extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "balanced function");
    }
    [TestMethod]
    public void NativePropertyDeclarationsReuseCoreValueContractsWithoutDrawingStyles()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Window xmlns="using:MicroSugar.Mxui" xmlns:e="using:Example">
              <e:NativeMeter Reading="4" Samples="1;2" />
            </Window>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Metric.Parse(\"4\")");
        StringAssert.Contains(result.Generated, "new global::Example.MetricList");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("Context")]
    [DataRow("Self")]
    [DataRow("TemplateBinding")]
    [DataRow("TemplatedParent")]
    [DataRow("TwoWay")]
    public void AssignmentMatrix(string position)
    {
        (string From, string To)[] pairs =
        [
            ("Child", "Child"), ("Child[]", "Child[]"), ("System.Action", "System.Action"),
            ("Child", "Parent"), ("Child", "IMarker"), ("System.Func<Child>", "System.Func<Parent>"),
            ("Parent", "Child"), ("object", "Child"), ("IMarker", "Child"),
            ("int", "double"), ("float", "double"), ("byte", "int"),
            ("DrawingButton", "DrawingPanel"), ("DrawingPanel", "DrawingButton"), ("Child", "DrawingPanel"),
            ("string", "Child"), ("System.DayOfWeek", "int"), ("double", "int")
        ];
        static string Member(string type, string name) => $$"""
            public static readonly BindableProperty<Probe, {{type}}> {{name}}Property =
                BindableProperty<Probe, {{type}}>.Create("{{name}}", default!);
            public {{type}} {{name}} { get => GetValue({{name}}Property); set => SetValue({{name}}Property, value); }
            """;
        var members = string.Join("\n", pairs.Select((pair, index) =>
            Member(pair.From, "Src" + index) + Member(pair.To, "Dest" + index)));
        using var inputs = new Inputs($$"""
            using MicroSugar.Mxui;
            using MicroSugar.Mxui.Data;
            using MicroSugar.Mxui.DrawControls;
            namespace Example;
            public interface IMarker {}
            public class Parent {}
            public class Child : Parent, IMarker {}
            public class Probe : DrawingPanel { {{members}} }
            """);
        string Attribute(int i) => $"Dest{i}='" + (position switch
        {
            "TemplateBinding" => $"{{TemplateBinding Src{i}}}",
            "Self" or "TemplatedParent" => $"{{Binding Src{i}, RelativeSource={{RelativeSource {position}}}}}",
            "TwoWay" => $"{{Binding Src{i}, Mode=TwoWay}}",
            _ => $"{{Binding Src{i}}}"
        }) + "'";
        string Markup(string attributes) => position is "TemplateBinding" or "TemplatedParent"
            ? $"""<ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:e="using:Example" TargetType="e:Probe"><e:Probe {attributes}/></ControlTemplate>"""
            : $"""<Probe xmlns="using:Example" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Probe" {attributes}/>""";
        var count = position == "TwoWay" ? 9 : 12;
        var valid = BuiltInCompilerMetadataContractTests.Compile(Markup(string.Join(" ", Enumerable.Range(0, count).Select(Attribute))), discoveryContext: inputs.Context);
        Assert.AreEqual(0, valid.Code, valid.Errors);
        inputs.AssertCompiles(valid.Generated, position != "Context" ? null : """
            namespace Example;
            public static class Check {
                public static void Run() {
                    var target = Generated.Create();
                    var child = new Child();
                    target.DataContext = new Probe { Src6 = child, Src9 = 42, Src10 = 2.5f, Src11 = 9 };
                    if (target.Dest6 != child || target.Dest9 != 42d || target.Dest10 != 2.5d || target.Dest11 != 9)
                        throw new System.Exception("Generated conversion failed");
                }
            }
            """);
        // Share discovery across negative cases. Each document must produce its own diagnostic.
        var batch = inputs.Context + ".batch";
        var rows = new List<string> { "V|1", "T|" + inputs.Context };
        for (int i = count; i < pairs.Length; i++)
        {
            var page = inputs.Context + i + ".mxaml";
            File.WriteAllText(page, Markup(Attribute(i)));
            rows.Add($"S|{page}||{page}.cs|Example|Generated{i}|");
        }
        File.WriteAllLines(batch, rows);
        using var errors = new StringWriter();
        var previous = Console.Error;
        try
        {
            Console.SetError(errors);
            Assert.AreNotEqual(0, DrawingCompilerDriver.RunBatch(batch));
        }
        finally { Console.SetError(previous); }
        for (int i = count; i < pairs.Length; i++)
            StringAssert.Contains(errors.ToString(), $"path 'Src{i}' cannot assign", $"{position} {pairs[i]} {errors}");
    }

    [TestMethod]
    public void MultiRecipeTemplate()
    {
        using var inputs = new Inputs(Code + """
            namespace Example {
                public class Editor : DrawingTemplatedControl {
                    public static readonly BindableProperty<Editor, string> PreeditTextProperty =
                        BindableProperty<Editor, string>.Create("PreeditText", "");
                    public string PreeditText { get => GetValue(PreeditTextProperty); set => SetValue(PreeditTextProperty, value); }
                    public static readonly BindableProperty<Editor, string> TextProperty =
                        BindableProperty<Editor, string>.Create("Text", "");
                    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
                }
            }
            """);
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:e="using:Example"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="e:Editor">
              <d:DrawingPanel xmlns:d="http://www.microsugar.com/mxui">
                <e:Editor x:Name="PART_TextPresenter" />
                <d:DrawingBorder>
                <d:DrawingBorder.IsVisible>
                  <MultiBinding Converter="{x:Static BoolConverters.And}">
                    <Binding ElementName="PART_TextPresenter" Path="PreeditText" Converter="{x:Static StringConverters.IsNullOrEmpty}" />
                    <Binding RelativeSource="{RelativeSource TemplatedParent}" Path="Text" Converter="{x:Static StringConverters.IsNullOrEmpty}" />
                  </MultiBinding>
                </d:DrawingBorder.IsVisible>
                </d:DrawingBorder>
              </d:DrawingPanel>
            </ControlTemplate>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated, """
            namespace Example;
            public static class Check {
                public static void Run() {
                    using var editor = new Editor { Template = Generated.Create() };
                    editor.ApplyTemplate();
                    var panel = (MicroSugar.Mxui.DrawControls.DrawingPanel)editor.TemplateRoot!;
                    var part = (Editor)panel.Children[0];
                    var hint = (MicroSugar.Mxui.DrawControls.DrawingBorder)panel.Children[1];
                    if (!hint.IsVisible) throw new System.Exception("Initial value");
                    part.PreeditText = "a";
                    if (hint.IsVisible) throw new System.Exception("Preedit");
                    part.PreeditText = "";
                    if (!hint.IsVisible) throw new System.Exception("Preedit cleared");
                    editor.Text = "b";
                    if (hint.IsVisible) throw new System.Exception("Committed");
                    editor.Text = "";
                    if (!hint.IsVisible) throw new System.Exception("Committed cleared");
                    editor.Template = Generated.Create();
                    editor.ApplyTemplate();
                    var replacement = (MicroSugar.Mxui.DrawControls.DrawingPanel)editor.TemplateRoot!;
                    var next = (MicroSugar.Mxui.DrawControls.DrawingBorder)replacement.Children[1];
                    if (next == hint || !next.IsVisible) throw new System.Exception("Replacement");
                    editor.Text = "changed";
                    if (next.IsVisible) throw new System.Exception("New subscription");
                }
            }
            """);
    }

    private static string RelativeBindings(string setter, string child) => $$"""
        <ControlTheme xmlns="urn:mxui:drawing-theme" xmlns:d="using:MicroSugar.Mxui.DrawControls" xmlns:e="using:Example"
            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="e:Meter">
          <Setter Property="Template">
            <ControlTemplate TargetType="e:Meter">
              <d:DrawingPanel>
                <d:DrawingBorder>
                  <d:DrawingBorder.IsVisible>{{child}}</d:DrawingBorder.IsVisible>
                </d:DrawingBorder>
              </d:DrawingPanel>
            </ControlTemplate>
          </Setter>
          <Setter Property="IsVisible"><Setter.Value>{{setter}}</Setter.Value></Setter>
        </ControlTheme>
        """;
    /// <summary>GitHub issue 19: RelativeSource on a Binding element, alone and in a MultiBinding.</summary>
    [TestMethod]
    [DataRow("{RelativeSource Self}", "{RelativeSource TemplatedParent}")]
    [DataRow("{RelativeSource Self}", "{RelativeSource FindAncestor, AncestorType={x:Type d:DrawingPanel}}")]
    [DataRow("{RelativeSource Self}", "{RelativeSource AncestorType=d:DrawingPanel, AncestorLevel=1}")]
    public void RelativeSourcesCompileOnBindingElements(string setter, string child)
    {
        using var inputs = new Inputs();
        string Single(string source) => $"<Binding Path='IsEnabled' RelativeSource='{source}'/>";
        string Multi(string source) => $"<MultiBinding Converter='{{x:Static BoolConverters.And}}'>{Single(source)}<Binding RelativeSource='{source}' Path='IsHitTestVisible'/></MultiBinding>";
        foreach (var source in new[] { RelativeBindings(Single(setter), Single(child)), RelativeBindings(Multi(setter), Multi(child)) })
        {
            var result = BuiltInCompilerMetadataContractTests.Compile(source, discoveryContext: inputs.Context);
            Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
        }
    }
    [TestMethod]
    [DataRow("<d:DrawingMultiBinding><d:DrawingBinding RelativeSource='{RelativeSource TemplatedParent}' Path='IsEnabled'/></d:DrawingMultiBinding>", "<DrawingMultiBinding> is not a markup element. Use <MultiBinding> and <Binding>.")]
    [DataRow("<d:DrawingBinding RelativeSource='{RelativeSource TemplatedParent}' Path='IsEnabled'/>", "<DrawingBinding> is not a markup element. Use <MultiBinding> and <Binding>.")]
    [DataRow("<MultiBinding Converter='{x:Static BoolConverters.And}'><d:DrawingBinding Path='IsEnabled' RelativeSource='{RelativeSource Self}'/></MultiBinding>", "<DrawingBinding> is not a markup element. Use <MultiBinding> and <Binding>.")]
    [DataRow("<MultiBinding><d:DrawingMultiBindingChild/></MultiBinding>", "<DrawingMultiBindingChild> is not a markup element. Use <MultiBinding> and <Binding>.")]
    public void RuntimeBindingClassNamesNameTheirMarkupElement(string child, string message)
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile(RelativeBindings("<Binding Path='IsEnabled' RelativeSource='{RelativeSource Self}'/>", child), discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, message); StringAssert.Contains(result.Errors, "MXUI1005"); StringAssert.Contains(result.Errors, "(7,");
        Assert.IsFalse(result.Errors.Contains("RelativeSourceExtension", StringComparison.Ordinal), result.Errors);
    }

    [TestMethod]
    public void AnApplicationTypeMayShareARuntimeBindingClassName()
    {
        using var inputs = new Inputs(Code + "namespace Example { public class DrawingBinding : DrawingBorder {} }");
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingPanel xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example"><e:DrawingBinding Width="10"/></DrawingPanel>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
        StringAssert.Contains(result.Generated, "Example.DrawingBinding");
    }

    [TestMethod]
    public void MultiRecipeSetterAndStaticConverters()
    {
        using var inputs = new Inputs(Code + """
            namespace Example {
                public static class Rules {
                    public static IValueConverter Invert => BoolConverters.Not;
                    public static readonly IMultiValueConverter Combine = BoolConverters.And;
                    private static IMultiValueConverter Hidden => BoolConverters.Or;
                }
            }
            """);
        const string source = """
            <StyleSheet xmlns="urn:mxui:drawing-style" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Style Selector="Meter">
                <Setter Property="IsVisible">
                  <Setter.Value>
                    <MultiBinding Converter="{x:Static e:Rules.Combine}">
                      <Binding Path="IsEnabled" RelativeSource="{RelativeSource Self}" Converter="{x:Static e:Rules.Invert}"/>
                    </MultiBinding>
                  </Setter.Value>
                </Setter>
              </Style>
            </StyleSheet>
            """;
        var valid = BuiltInCompilerMetadataContractTests.Compile(source, discoveryContext: inputs.Context);
        Assert.AreEqual(0, valid.Code, valid.Errors);
        inputs.AssertCompiles(valid.Generated);
        foreach (var name in new[] { "Missing", "Hidden", "Invert" })
        {
            var bad = BuiltInCompilerMetadataContractTests.Compile(source.Replace("Rules.Combine", "Rules." + name), discoveryContext: inputs.Context);
            Assert.AreNotEqual(0, bad.Code);
            StringAssert.Contains(bad.Errors, "Rules." + name);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void MultiRecipeCompilesInControlThemeAndDataTemplate(bool theme)
    {
        using var inputs = new Inputs();
        const string value = """
            <MultiBinding Converter="{x:Static BoolConverters.And}" FallbackValue="False">
              <Binding Path="IsEnabled" RelativeSource="{RelativeSource Self}" />
            </MultiBinding>
            """;
        var source = theme ? $$"""
            <ControlTheme xmlns="urn:mxui:drawing-theme" xmlns:e="using:Example"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="e:Meter">
              <Setter Property="IsVisible"><Setter.Value>{{value}}</Setter.Value></Setter>
            </ControlTheme>
            """ : $$"""
            <DrawingContentControl xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingContentControl.ContentTemplate>
                <DataTemplate x:DataType="e:Meter">
                  <DrawingBorder><DrawingBorder.IsVisible>{{value}}</DrawingBorder.IsVisible></DrawingBorder>
                </DataTemplate>
              </DrawingContentControl.ContentTemplate>
            </DrawingContentControl>
            """;
        var result = BuiltInCompilerMetadataContractTests.Compile(source, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }
}
