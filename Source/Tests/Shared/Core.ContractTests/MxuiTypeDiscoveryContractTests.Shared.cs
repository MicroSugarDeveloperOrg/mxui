using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;


public partial class MxuiTypeDiscoveryContractTests
{
    private sealed class Inputs : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "mxui-type-discovery-" + Guid.NewGuid().ToString("N"));
        public string Source { get; }
        public string Context { get; }
        public string[] References { get; }
        public Inputs(bool twoDimensionalOnly = true)
        {
            Directory.CreateDirectory(Root);
            Source = Path.Combine(Root, "Library.cs");
            Context = Path.Combine(Root, "types.txt");
            References = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => path != typeof(MxuiTypeDiscoveryContractTests).Assembly.Location)
                // This feature's discovery fixture represents a 2D application. The test runner
                // also loads the optional 3D package, whose Content is not a 2D drawing element.
                .Where(path => !twoDimensionalOnly || Path.GetFileName(path) is not "Mxui.DrawControls.3D.dll" and not "Mxui.Render3D.dll")
                .Concat(new[] { typeof(DrawingPanel).Assembly.Location, typeof(Brush).Assembly.Location }).Distinct().ToArray();
            File.WriteAllText(Source, Code);
            File.WriteAllLines(Context, References.Select(path => "R|" + path).Append("S|" + Source));
        }
        public void AssertCompiles(string generated, string? source = null)
        {
            var compilation = CSharpCompilation.Create("GeneratedTest", [CSharpSyntaxTree.ParseText(source ?? Code), CSharpSyntaxTree.ParseText(generated)],
                References.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
            Assert.AreEqual(0, errors.Length, string.Join("\n", errors.Select(error => error.ToString())));
        }
        public void Dispose() => Directory.Delete(Root, true);
    }
    private const string Code = """
        #nullable enable
        using MicroSugar.Mxui;
        using MicroSugar.Mxui.Data;
        using MicroSugar.Mxui.DrawControls;
        using MicroSugar.Mxui.Media;
        using MicroSugar.Mxui.Typography;
        namespace Example {
          public class Badge : DrawingPanel {
            public static readonly BindableProperty<Badge, Brush?> AccentProperty = BindableProperty<Badge, Brush?>.Create("Accent", null);
            public Brush? Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty,value); }
          }
          public class Model {
            public Model[] Entries { get; set; } = System.Array.Empty<Model>();
            public bool Active { get; set; }
            public Brush? Accent { get; set; }
            public ImageSource? Icon { get; set; }
            public FontFamily Family { get; set; } = FontFamily.System;
            public Thickness Insets { get; set; }
            public int? Lines { get; set; }
            public string Caption { get; set; } = "text";
            public int ReadOnly => 2;
            public int Count { get; set; }
            public System.Collections.Generic.IList<ColumnDefinition> Columns { get; set; } = new ColumnDefinitionCollection();
            public GridLength TrackHeight { get; set; } = GridLength.Pixels(30);
            public Model? Child { get; set; }
          }
          public class Other { public string Caption { get; set; } = "other"; }
          public static class Converters {
            public static Brush? Alternate(int index) => index == 1 ? new SolidColorBrush(Colors.Red) : null;
            public static bool NonEmpty(string? value) => !string.IsNullOrEmpty(value);
            public static double Length(string? value) => value?.Length ?? 0;
            public static Brush? Identity(Brush? value, Brush? parameter) => value ?? parameter;
            public static Brush? IdentityBack(Brush? value, Brush? parameter) => value;
            public static ImageSource? Image(ImageSource? value) => value;
            public static int Number(int value) => value;
            public static int NumberBack(int value) => value;
          }
          public static class Values { public static Brush Accent => new SolidColorBrush(Colors.Red); public static ColumnDefinitionCollection Columns => new() { new(80), new(GridLength.Star(1)) }; }
          public static class ButtonAssists {
            public static readonly BindableProperty<DrawingControl, Brush?> HoverBrushProperty = BindableProperty<DrawingControl, Brush?>.CreateAttached("HoverBrush", null);
            public static Brush? GetHoverBrush(DrawingControl control) => control.GetValue(HoverBrushProperty);
            public static void SetHoverBrush(DrawingControl control, Brush? value) => control.SetValue(HoverBrushProperty, value);
          }
          public enum ExpandDirection { Left, Right }
          public class Expander : DrawingContentControl {
            public static readonly BindableProperty<Expander, ExpandDirection> ExpandDirectionProperty = BindableProperty<Expander, ExpandDirection>.Create("ExpandDirection", ExpandDirection.Right);
            public static readonly BindableProperty<Expander, bool> IsExpandedProperty = BindableProperty<Expander, bool>.Create("IsExpanded", false);
            public ExpandDirection ExpandDirection { get => GetValue(ExpandDirectionProperty); set => SetValue(ExpandDirectionProperty, value); }
            public bool IsExpanded { get => GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }
            protected override System.Collections.Generic.IEnumerable<string> GetStyleStates() {
              foreach(var state in base.GetStyleStates()) yield return state;
              if(IsExpanded) yield return "expanded";
            }
            protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue) {
              base.OnBindablePropertyValueChanged(property, oldValue, newValue);
              if(property == IsExpandedProperty) InvalidateVisual();
            }
          }
          public static class Palette { public static Model Current { get; } = new(); public static object SurfaceKey { get; } = new(); }
        }
        namespace OtherExample {
          public static class Converters { public static int Number(int value) => value; }
          public static class Values { public static MicroSugar.Mxui.Media.Brush Accent => new MicroSugar.Mxui.Media.SolidColorBrush(MicroSugar.Mxui.Media.Colors.Blue); }
        }
        """;
}
