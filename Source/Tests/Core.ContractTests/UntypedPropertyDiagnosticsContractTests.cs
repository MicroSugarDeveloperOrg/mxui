using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>MXAML against controls declared in a separate class library: typed fields compile, untyped fields explain the declaration to write.</summary>
[TestClass]
public class UntypedPropertyDiagnosticsContractTests
{
    private const string Library = """
        #nullable enable
        using MicroSugar.Mxui;
        using MicroSugar.Mxui.Data;
        using MicroSugar.Mxui.DrawControls;
        using MicroSugar.Mxui.Media;
        namespace VoiceKit {
          public enum VoiceState { Listening, Speaking }
          public class TypedVisualizer : DrawingPanel {
            public static readonly BindableProperty<TypedVisualizer, VoiceState> StateProperty = BindableProperty.Create<TypedVisualizer, VoiceState>("State", VoiceState.Listening);
            public static readonly BindableProperty<TypedVisualizer, double?> LevelProperty = BindableProperty.Create<TypedVisualizer, double?>("Level", null);
            public static readonly BindableProperty<TypedVisualizer, Brush?> WaveProperty = BindableProperty.Create<TypedVisualizer, Brush?>("Wave", null);
            public VoiceState State { get => GetValue(StateProperty); set => SetValue(StateProperty, value); }
            public double? Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
            public Brush? Wave { get => GetValue(WaveProperty); set => SetValue(WaveProperty, value); }
          }
          public class UntypedVisualizer : DrawingPanel {
            public static readonly BindableProperty StateProperty = BindableProperty.Create<UntypedVisualizer, VoiceState>("State", VoiceState.Listening);
            public static readonly BindableProperty GainProperty = BindableProperty.Create<UntypedVisualizer, double>("Gain", 1);
            public VoiceState State { get => (VoiceState)GetValue(StateProperty)!; set => SetValue(StateProperty, value); }
            public double Gain { get => (double)GetValue(GainProperty)!; set => SetValue(GainProperty, value); }
          }
          public class DerivedVisualizer : UntypedVisualizer { }
          public static class VoiceAssist {
            public static readonly BindableProperty LevelProperty = BindableProperty.CreateAttached<DrawingControl, double>("Level", 0);
            public static double GetLevel(DrawingControl control) => (double)control.GetValue(LevelProperty)!;
            public static void SetLevel(DrawingControl control, double value) => control.SetValue(LevelProperty, value);
          }
        }
        """;

    private static (int Code, string Generated, string Errors, string[] References) Compile(string root, string element)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => path != typeof(UntypedPropertyDiagnosticsContractTests).Assembly.Location &&
                Path.GetFileName(path) is not "Mxui.DrawControls.3D.dll" and not "Mxui.Render3D.dll").ToArray();
        var library = Path.Combine(root, "VoiceKit.dll");
        if (!File.Exists(library))
        {
            var compilation = CSharpCompilation.Create("VoiceKit", [CSharpSyntaxTree.ParseText(Library)],
                references.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var stream = File.Create(library);
            var emitted = compilation.Emit(stream);
            Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        }
        references = [.. references, library];
        var context = Path.Combine(root, "types.txt");
        File.WriteAllLines(context, references.Select(path => "R|" + path));
        var result = BuiltInCompilerMetadataContractTests.Compile($$"""
            <DrawingPanel xmlns="http://www.microsugar.com/mxui" xmlns:v="using:VoiceKit" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              {{element}}
            </DrawingPanel>
            """, discoveryContext: context);
        return (result.Code, result.Generated, result.Errors, references);
    }

    private static void WithRoot(Action<string> test)
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-untyped-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { test(root); } finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void TypedFieldsFromAReferencedLibraryAcceptEnumNullableAndReferenceValues() => WithRoot(root =>
    {
        var result = Compile(root, """<v:TypedVisualizer State="Speaking" Level="0.5" Wave="#FF0000"/>""");
        Assert.AreEqual(0, result.Code, result.Errors);
        var generated = CSharpCompilation.Create("Consumer", [CSharpSyntaxTree.ParseText(result.Generated)],
            result.References.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var errors = generated.GetDiagnostics().Where(item => item.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.AreEqual(0, errors.Length, string.Join("\n", errors.Select(item => item.ToString())));
    });

    [TestMethod]
    [DataRow("MXUI1003", """<v:UntypedVisualizer State="Speaking"/>""", "Property 'State' on 'UntypedVisualizer'", "'UntypedVisualizer.StateProperty' as BindableProperty<UntypedVisualizer, VoiceState>")]
    [DataRow("MXUI1003", """<v:DerivedVisualizer State="Speaking"/>""", "Property 'State' on 'DerivedVisualizer'", "'UntypedVisualizer.StateProperty' as BindableProperty<UntypedVisualizer, VoiceState>")]
    [DataRow("MXUI1005", """<v:UntypedVisualizer Gain="{Binding Width, RelativeSource={RelativeSource Self}}"/>""", "Property 'Gain' on 'UntypedVisualizer'", "'UntypedVisualizer.GainProperty' as BindableProperty<UntypedVisualizer, double>")]
    [DataRow("MXUI1003", """<DrawingBorder v:VoiceAssist.Level="2"/>""", "Attached property 'VoiceAssist.Level'", "'VoiceAssist.LevelProperty' as BindableProperty<DrawingControl, double>")]
    public void UntypedFieldsReportTheDeclarationToWrite(string code, string element, string subject, string declaration) => WithRoot(root =>
    {
        var result = Compile(root, element);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, code);
        StringAssert.Contains(result.Errors, subject + " is declared by an untyped field.");
        StringAssert.Contains(result.Errors, declaration);
        StringAssert.Contains(result.Errors, "(2,", "The error points at the attribute in the second line.");
    });

    [TestMethod]
    public void LiteralsOnUntypedSimplePropertiesStillUseTheClrSetter() => WithRoot(root =>
    {
        var result = Compile(root, """<v:UntypedVisualizer Gain="2"/>""");
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, ".Gain = 2");
    });

    [TestMethod]
    public void MisspelledPropertiesKeepTheOrdinaryMessage() => WithRoot(root =>
    {
        var result = Compile(root, """<v:UntypedVisualizer Stat="Speaking"/>""");
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "Property 'Stat' is not registered");
    });
}
