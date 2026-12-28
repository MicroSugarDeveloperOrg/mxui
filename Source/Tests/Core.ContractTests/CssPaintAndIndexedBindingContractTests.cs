using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class CssPaintAndIndexedBindingContractTests
{
    internal static System.Reflection.Assembly Compile(string input, string models = "", string extension = ".mxaml")
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-css-binding-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => path != typeof(CssPaintAndIndexedBindingContractTests).Assembly.Location &&
                    Path.GetFileName(path) is not "Mxui.DrawControls.3D.dll" and not "Mxui.Render3D.dll")
                .Concat([typeof(DrawingPanel).Assembly.Location, typeof(Color).Assembly.Location]).Distinct().ToArray();
            string? context = null;
            if (models.Length > 0)
            {
                var source = Path.Combine(root, "Models.cs"); File.WriteAllText(source, models);
                context = Path.Combine(root, "types.txt"); File.WriteAllLines(context, references.Select(path => "R|" + path).Append("S|" + source));
            }
            var result = BuiltInCompilerMetadataContractTests.Compile(input, extension: extension, discoveryContext: context);
            Assert.AreEqual(0, result.Code, result.Errors);
            var compilation = CSharpCompilation.Create("CssBinding" + Guid.NewGuid().ToString("N"),
                [CSharpSyntaxTree.ParseText(result.Generated), CSharpSyntaxTree.ParseText(models)], references.Select(path => MetadataReference.CreateFromFile(path)),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var stream = new MemoryStream(); var emitted = compilation.Emit(stream);
            Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
            return System.Reflection.Assembly.Load(stream.ToArray());
        }
        finally { Directory.Delete(root, true); }
    }
    private static DrawingStyleSheet Sheet(string css) => (DrawingStyleSheet)Compile(css, extension: ".mxcss").GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;

    [TestMethod]
    public void CssColorMixNormalizesWeightsPremultipliesAlphaAndKeepsNestedPrecision()
    {
        Assert.AreEqual(Color.FromRgb(128, 0, 128), Color.ParseCss("color-mix(in srgb, red, blue)"));
        Assert.AreEqual(Color.FromArgb(128, 255, 0, 0), Color.ParseCss("color-mix(in srgb, red, transparent)"));
        Assert.AreEqual(Color.FromArgb(128, 128, 0, 128), Color.ParseCss("color-mix(in srgb, red 25%, blue 25%)"));
        Assert.AreEqual(Color.FromRgb(128, 0, 128), Color.ParseCss("color-mix(in srgb, red 80%, blue 80%)"));
        Assert.AreEqual(Color.FromRgb(64, 0, 191), Color.ParseCss("color-mix(in srgb, red 25%, blue)"));
        Assert.AreEqual(Color.FromRgb(188, 0, 188), Color.ParseCss("color-mix(in srgb-linear, red, blue)"));
        var perceptual = Color.ParseCss("color-mix(in oklab, red, blue)"); Assert.IsTrue(perceptual.G > 60 && perceptual.B > 140);
        Assert.AreEqual(Color.FromRgb(191, 0, 64), Color.ParseCss("color-mix(in srgb, color-mix(in srgb, red, blue), red)"));
        Assert.AreEqual(Color.ParseCss("color-mix(in srgb, red 20%, blue 80%)"), Color.Mix(Colors.Red, Colors.Blue, .2, .8));
        Assert.Throws<FormatException>(() => Color.ParseCss("color-mix(in srgb, red 0%, blue 0%)"));
        Assert.Throws<FormatException>(() => Color.ParseCss("color-mix(in srgb, red -1%, blue)"));
        Assert.Throws<FormatException>(() => Color.ParseCss("color-mix(in unsupported, red, blue)"));
    }

    [TestMethod]
    public void CssAnglesMagicCornersStopFixupAndPixelPositionsResolveAgainstLiveSize()
    {
        using var border = new DrawingBorder(); border.StyleClasses.Add("angle");
        var sheet = Sheet(".angle { background: linear-gradient(45deg, red, blue); } .corner { background: linear-gradient(to right bottom, red 20% 40%, green, blue 10%); } .pixels { background: linear-gradient(to right, red 50px, blue 150px); }");
        using var styles = sheet.Attach(border); border.Arrange(new Rect(0, 0, 300, 100));
        var angle = (LinearGradientBrush)border.Background!; var axis = LinearGradientAxis.Resolve(new Rect(0, 0, 300, 100), angle);
        Assert.AreEqual(Math.Abs(axis.End.X - axis.Start.X), Math.Abs(axis.End.Y - axis.Start.Y), 1e-8);
        Assert.IsTrue(axis.End.Y < axis.Start.Y);
        border.Arrange(new Rect(0, 0, 100, 300)); var resized = (LinearGradientBrush)border.Background!; Assert.AreNotEqual(angle, resized);
        border.StyleClasses.Clear(); border.StyleClasses.Add("corner"); border.Arrange(new Rect(0, 0, 300, 100));
        axis = LinearGradientAxis.Resolve(new Rect(0, 0, 300, 100), (LinearGradientBrush)border.Background!);
        Assert.AreEqual(3, (axis.End.Y - axis.Start.Y) / (axis.End.X - axis.Start.X), 1e-8, "A CSS corner direction is perpendicular to the other diagonal.");
        var stops = ((LinearGradientBrush)border.Background!).GradientStops;
        Assert.IsTrue(stops.Zip(stops.Skip(1), (left, right) => left.Offset <= right.Offset).All(value => value));
        Assert.AreEqual(Colors.Blue, LinearGradientSampler.Sample(stops, .6));
        border.StyleClasses.Clear(); border.StyleClasses.Add("pixels"); border.Arrange(new Rect(0, 0, 200, 80));
        Assert.AreEqual(Colors.Red, LinearGradientSampler.Sample(((LinearGradientBrush)border.Background!).GradientStops, .2));
        Assert.AreEqual(Color.FromRgb(128, 0, 128), LinearGradientSampler.Sample(((LinearGradientBrush)border.Background!).GradientStops, .5));
        border.Arrange(new Rect(0, 0, 400, 80));
        Assert.AreEqual(Colors.Blue, LinearGradientSampler.Sample(((LinearGradientBrush)border.Background!).GradientStops, .5));
        border.Background = Brushes.Gold; border.Arrange(new Rect(0, 0, 300, 80)); Assert.AreEqual(Brushes.Gold, border.Background);
        border.ClearValue(DrawingElement.BackgroundProperty); Assert.IsInstanceOfType<LinearGradientBrush>(border.Background);
    }

    [TestMethod]
    public void RadialShapesExtentsPositionsAndOutOfRangeStopsUseCssGeometry()
    {
        using var border = new DrawingBorder();
        var sheet = Sheet(".ellipse { background: radial-gradient(ellipse farthest-corner at 25% 50%, red, blue); } .circle { background: radial-gradient(circle closest-side at center, red, blue); } .explicit { background: radial-gradient(ellipse 50% 20px at right top, red -50%, blue 150%); } .zero { background: radial-gradient(circle 0px, red, blue); }");
        border.StyleClasses.Add("ellipse"); using var styles = sheet.Attach(border); border.Arrange(new Rect(0, 0, 200, 100));
        var ellipse = (RadialGradientBrush)border.Background!; Assert.AreEqual(new Point(.25, .5), ellipse.Center);
        Assert.AreEqual(.75 * Math.Sqrt(2), ellipse.RadiusX, 1e-8); Assert.AreEqual(.5 * Math.Sqrt(2), ellipse.RadiusY, 1e-8);
        border.StyleClasses.Clear(); border.StyleClasses.Add("circle"); var circle = (RadialGradientBrush)border.Background!;
        Assert.AreEqual(.25, circle.RadiusX, 1e-8); Assert.AreEqual(.5, circle.RadiusY, 1e-8);
        border.StyleClasses.Clear(); border.StyleClasses.Add("explicit"); var explicitBrush = (RadialGradientBrush)border.Background!;
        Assert.AreEqual(new Point(1, 0), explicitBrush.Center); Assert.AreEqual(.75, explicitBrush.RadiusX, 1e-8); Assert.AreEqual(.3, explicitBrush.RadiusY, 1e-8);
        Assert.AreEqual(Color.FromRgb(191, 0, 64), explicitBrush.GradientStops[0].Color);
        border.StyleClasses.Clear(); border.StyleClasses.Add("zero"); Assert.AreEqual(Brushes.Blue, border.Background);
    }

    [TestMethod]
    public void MixedCurrentColorNestedVariablesAndResourcesUpdateAndRevokeTheirOwnLeases()
    {
        using var root = new DrawingPanel(); using var border = new DrawingBorder { Foreground = Brushes.Red }; root.Children.Add(border);
        root.Resources["accent"] = Colors.Blue;
        var sheet = Sheet(".host { --tone: resource(accent); } .host.warm { --tone: lime; } .paint { background: linear-gradient(to right, color-mix(in srgb, currentColor, var(--tone)) 0%, var(--missing, white) 100%); }");
        root.StyleClasses.Add("host"); border.StyleClasses.Add("paint");
        using var lease = sheet.AttachScope(root); border.Arrange(new Rect(0, 0, 180, 80));
        Color First() => ((LinearGradientBrush)border.Background!).GradientStops[0].Color;
        Assert.AreEqual(Color.FromRgb(128, 0, 128), First());
        border.Foreground = Brushes.Blue; Assert.AreEqual(Colors.Blue, First());
        root.Resources["accent"] = Colors.Red; Assert.AreEqual(Color.FromRgb(128, 0, 128), First());
        root.StyleClasses.Add("warm"); Assert.AreEqual(Color.FromRgb(0, 128, 128), First());
        lease.Dispose(); Assert.IsNull(border.Background);
        border.Foreground = Brushes.Gold; border.Arrange(new Rect(0, 0, 220, 100)); Assert.IsNull(border.Background);
    }

    [TestMethod]
    [DataRow("linear-gradient(red)")]
    [DataRow("linear-gradient(to right left, red, blue)")]
    [DataRow("linear-gradient(45, red, blue)")]
    [DataRow("radial-gradient(circle 20%, red, blue)")]
    [DataRow("radial-gradient(ellipse 20px, red, blue)")]
    [DataRow("linear-gradient(red 30%, 40%, 50%, blue)")]
    [DataRow("conic-gradient(from 20px, red, blue)")]
    public void UnsupportedOrInvalidPaintFailsAtBuildTime(string value)
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("DrawingBorder { background: " + value + "; }", extension: ".mxcss");
        Assert.AreNotEqual(0, result.Code); StringAssert.Contains(result.Errors, "MXUI1003"); StringAssert.Contains(result.Errors, "Input.mxcss(1,");
    }

    [TestMethod]
    public void IndexedDataAndTreePathsObserveEditsMovesReplacementsFallbackAndTwoWayWrites()
    {
        var assembly = Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:e="using:Example" x:DataType="e:Model" x:Name="Host">
              <DrawingTextBox Text="{Binding People[0].Name, Mode=TwoWay, FallbackValue='missing', TargetNullValue='null-name'}" />
              <DrawingTextBlock Text="{Binding ByName['A.B'].Name, FallbackValue='no-key'}" />
              <DrawingTextBlock Text="{Binding Array[0].Name, FallbackValue='empty-array'}" />
              <DrawingTextBlock Text="{Binding #Host.DataContext.People[0].Name, FallbackValue='missing'}" />
              <DrawingButton IsEnabled="{Binding !Busy, Mode=TwoWay}" />
              <DrawingContentControl Content="{Binding}" />
            </DrawingStack>
            """, Models);
        using var root = (DrawingStack)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        var scenario = assembly.GetType("Example.Scenario")!.GetMethod("Run")!;
        object? Run(int operation) => scenario.Invoke(null, [root, operation]);
        Run(0); var editor = (DrawingTextBox)root.Children[0]; var key = (DrawingTextBlock)root.Children[1]; var array = (DrawingTextBlock)root.Children[2]; var tree = (DrawingTextBlock)root.Children[3];
        Assert.AreEqual("Alice", editor.Text); Assert.AreEqual("Alice", tree.Text); Assert.AreEqual("Key", key.Text); Assert.AreEqual("Array", array.Text);
        Assert.AreSame(root.DataContext, ((DrawingContentControl)root.Children[5]).Content);
        editor.Text = "Edited"; Assert.AreEqual("Edited", Run(1));
        Run(2); Assert.AreEqual("Inserted", editor.Text); Assert.AreEqual("Inserted", tree.Text);
        Run(3); Assert.AreEqual("missing", editor.Text); Assert.AreEqual("missing", tree.Text);
        Run(4); Assert.AreEqual("Replacement", editor.Text); Assert.AreEqual("Replacement", tree.Text);
        Run(5); Assert.AreEqual("null-name", editor.Text);
        Run(6); Assert.AreEqual("new-key", key.Text); Assert.AreEqual("empty-array", array.Text);
        var button = (DrawingButton)root.Children[4]; Assert.IsTrue(button.IsEnabled); button.IsEnabled = false; Assert.AreEqual(true, Run(7));
        Run(8); Assert.IsTrue(button.IsEnabled);
    }

    [TestMethod]
    public void ArrayAndInheritedMembersObserveReplacement()
    {
        var assembly = Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:e="using:Example" x:DataType="e:Model">
              <DrawingButton Content="{Binding Items.Length}" />
              <DrawingButton Content="{Binding Items[0].Name}" />
              <DrawingButton Content="{Binding Matrix.Length}" />
              <DrawingButton Content="{Binding Jagged[0].Length}" />
              <DrawingButton Content="{Binding Jagged[0][0].Name.Length}" />
              <DrawingButton Content="{Binding List.Count}" />
              <DrawingButton Content="{Binding Items.Length, FallbackValue=missing}" />
            </DrawingStack>
            """, Models);
        using var root = (DrawingStack)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        var model = Activator.CreateInstance(assembly.GetType("Example.Model")!)!;
        root.DataContext = model;
        object? Read(int i) => ((DrawingButton)root.Children[i]).Content;
        Assert.AreEqual(1, Read(0)); Assert.AreEqual("Array", Read(1));
        Assert.AreEqual(6, Read(2)); Assert.AreEqual(1, Read(3));
        Assert.AreEqual(5, Read(4)); Assert.AreEqual(1, Read(5));
        model.GetType().GetMethod("Replace")!.Invoke(model, null);
        Assert.AreEqual(2, Read(0)); Assert.AreEqual("New", Read(1));
        model.GetType().GetProperty("Items")!.SetValue(model, null);
        Assert.AreEqual("missing", Read(6));
    }

    [TestMethod]
    public void BindingOwnersIncludeInheritedGenericConstraints()
    {
        var compilation = CSharpCompilation.Create("Constraints", [CSharpSyntaxTree.ParseText("""
            public interface IBase { int Count { get; } }
            public interface IList : IBase { }
            public class Page<T, U> where T : U where U : IList { }
            """)], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        var model = compilation.GetTypeByMetadataName("Page`2")!;
        var owners = MxuiTypeDiscovery.BindingOwners(model.TypeParameters[0], compilation);
        Assert.IsTrue(owners.Any(type => type.GetMembers("Count").OfType<IPropertySymbol>().Any()));
    }

    private const string Models = """
        #nullable enable
        using System; using System.Collections.Generic; using System.Collections.ObjectModel; using System.ComponentModel;
        using MicroSugar.Mxui.DrawControls;
        namespace Example;
        public class Person : INotifyPropertyChanged { private string? name; public Person(string? value) { name=value; } public string? Name { get=>name; set { name=value; PropertyChanged?.Invoke(this,new("Name")); } } public event PropertyChangedEventHandler? PropertyChanged; }
        public class Model : INotifyPropertyChanged {
          private ObservableCollection<Person> people = new() { new("Alice") }; private Dictionary<string,Person> byName = new() { ["A.B"] = new("Key") }; private Person[] array = { new("Array") }; private bool busy;
          public ObservableCollection<Person> People { get=>people; set { people=value; Raise("People"); } }
          public Dictionary<string,Person> ByName { get=>byName; set { byName=value; Raise("ByName"); } }
          public Person[] Array { get=>array; set { array=value; Raise("Array"); } }
          public Person[]? Items { get=>array; set { array=value!; Raise("Items"); } }
          public Person[,] Matrix { get; } = new Person[2,3];
          public Person[][] Jagged => new[] { array };
          public IReadOnlyList<Person> List => array;
          public void Replace() => Items = new Person[] { new("New"), new("Next") };
          public bool Busy { get=>busy; set { busy=value; Raise("Busy"); } }
          private void Raise(string name)=>PropertyChanged?.Invoke(this,new(name)); public event PropertyChangedEventHandler? PropertyChanged;
        }
        public static class Scenario {
          public static object? Run(DrawingStack root,int operation) { if(operation==0) { root.DataContext=new Model(); return null; } var model=(Model)root.DataContext!;
            switch(operation) { case 1:return model.People[0].Name; case 2:model.People.Insert(0,new("Inserted"));break; case 3:model.People.Clear();break;
              case 4:model.People=new() { new("Replacement") };break; case 5:model.People[0].Name=null;break;
              case 6:model.ByName=new() { ["A.B"]=new("new-key") };model.Array=System.Array.Empty<Person>();break; case 7:return model.Busy; case 8:model.Busy=false;break; }
            return null; }
        }
        """;

    [TestMethod]
    public void GradientAlphaSpansMatchPremultipliedSrgbWithinUsedColorPrecision()
    {
        using var border = new DrawingBorder(); border.Arrange(new Rect(0, 0, 300, 100));
        var first = Color.FromArgb(12, 0, 255, 20); var second = Color.FromArgb(240, 255, 0, 180);
        using var lease = BindableValueSubscription.Attach(border, DrawingElement.BackgroundProperty,
            DrawingCssPaint.Linear(90, 0, 0, new(first), new(second)), BindableValuePriority.Style);
        var stops = ((LinearGradientBrush)border.Background!).GradientStops;
        Assert.IsTrue(stops.Count < 128, "Refine alpha spans adaptively, without allocating a pixel-sized gradient.");
        for (var step = 0; step <= 1000; step++)
        {
            var position = step / 1000d; var expected = Color.Mix(first, second, 1 - position, position);
            var actual = LinearGradientSampler.Sample(stops, position);
            double Premult(byte component, byte alpha) => component * alpha / 255d;
            Assert.IsTrue(Math.Abs(actual.A - expected.A) <= 1);
            Assert.IsTrue(Math.Abs(Premult(actual.R, actual.A) - Premult(expected.R, expected.A)) <= 2);
            Assert.IsTrue(Math.Abs(Premult(actual.G, actual.A) - Premult(expected.G, expected.A)) <= 2);
            Assert.IsTrue(Math.Abs(Premult(actual.B, actual.A) - Premult(expected.B, expected.A)) <= 2);
        }
    }

    [TestMethod]
    public void IndexedScalarWritesMissingKeysAndIdentityScopesRemainStaticallyTyped()
    {
        var assembly = Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:e="using:Example" x:DataType="e:State">
              <DrawingTextBox Text="{Binding Tags[0], Mode=TwoWay, FallbackValue='empty'}"/>
              <DrawingTextBlock Text="{Binding Path=Lookup['A=B'], FallbackValue='missing'}"/>
              <DrawingContentControl Content="{Binding Mode=OneWay}"/>
              <DrawingStack x:DataType="e:Person"><DrawingContentControl Content="{Binding}"/></DrawingStack>
            </DrawingStack>
            """, """
            #nullable enable
            using System.Collections.ObjectModel; using System.Collections.Generic;
            namespace Example;
            public class State { public ObservableCollection<string> Tags { get; } = new() { "one" }; public Dictionary<string,string> Lookup { get; } = new(); }
            public class Person { }
            """);
        using var root = (DrawingStack)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        root.DataContext = Activator.CreateInstance(assembly.GetType("Example.State")!);
        var tags = (ObservableCollection<string>)root.DataContext!.GetType().GetProperty("Tags")!.GetValue(root.DataContext)!;
        var editor = (DrawingTextBox)root.Children[0]; Assert.AreEqual("one", editor.Text);
        editor.Text = "two"; Assert.AreEqual("two", tags[0]);
        tags[0] = "three"; Assert.AreEqual("three", editor.Text);
        Assert.AreEqual("missing", ((DrawingTextBlock)root.Children[1]).Text);
        Assert.AreSame(root.DataContext, ((DrawingContentControl)root.Children[2]).Content);
        var person = Activator.CreateInstance(assembly.GetType("Example.Person")!); var inner = (DrawingStack)root.Children[3]; inner.DataContext = person;
        Assert.AreSame(person, ((DrawingContentControl)inner.Children.Single()).Content);
    }

    [TestMethod]
    public void IndexerObserversAndContextualPaintDoNotKeepRemovedTargetsAlive()
    {
        var list = new ObservableCollection<string> { "one" }; using var parent = new DrawingBorder { Foreground = Brushes.Red };
        var weak = MakeIndexedTarget(list); var paint = MakePaintTarget(parent);
        for (var pass = 0; pass < 5 && (weak.IsAlive || paint.IsAlive); pass++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive); Assert.IsFalse(paint.IsAlive);
        list[0] = "still alive"; parent.Foreground = Brushes.Blue; GC.KeepAlive(list); GC.KeepAlive(parent);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference MakeIndexedTarget(ObservableCollection<string> source)
    {
        var target = new DrawingTextBlock { DataContext = source };
        target.SetDataContextBinding(DrawingTextBlock.TextProperty, new DrawingBindingValueOptions(false, null, false, null),
            new DrawingBindingPathSegment(typeof(ObservableCollection<string>), static source => ((ObservableCollection<string>)source)[0], "Item[]"));
        return new(target);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference MakePaintTarget(DrawingBorder parent)
    {
        var target = new DrawingBorder(); parent.Child = target;
        BindableValueSubscription.ApplyLocal(target, DrawingElement.BackgroundProperty,
            DrawingCssPaint.Linear(45, 0, 0, new(DrawingCurrentColor.Instance), new(Colors.White)));
        parent.Child = null; return new(target);
    }

    [TestMethod]
    public void RootIndexerKeepsItsTypedIndexInsteadOfBecomingAnItemProperty()
    {
        var assembly = Compile("""
            <DrawingTextBox xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:e="using:Example"
              x:DataType="e:Model" Text="{Binding [0], Mode=TwoWay}"/>
            """, "namespace Example; public class Model : System.Collections.ObjectModel.ObservableCollection<string> { public Model() { Add(\"one\"); } }");
        using var target = (DrawingTextBox)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        var source = (System.Collections.IList)Activator.CreateInstance(assembly.GetType("Example.Model")!)!;
        target.DataContext = source;
        Assert.AreEqual("one", target.Text);
        target.Text = "edited"; Assert.AreEqual("edited", source[0]);
        source.Insert(0, "inserted"); Assert.AreEqual("inserted", target.Text);
    }

    [TestMethod]
    public void GridColumnIndexAccessorsCompileReadWriteAndReturnNullForMissingEntries()
    {
        var assembly = Compile("""
            <DrawingDataGrid xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:e="using:Example">
              <DrawingDataGrid.Columns><DrawingDataGridTextColumn x:DataType="e:Model" Binding="{Binding People[0].Name, Mode=TwoWay}"/></DrawingDataGrid.Columns>
            </DrawingDataGrid>
            """, Models);
        using var grid = (DrawingDataGrid)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        var model = Activator.CreateInstance(assembly.GetType("Example.Model")!)!; var binding = grid.Columns[0].Binding!;
        Assert.AreEqual("Alice", binding.Read(model));
        Assert.IsTrue(binding.TryWrite(model, "column edit", System.Globalization.CultureInfo.InvariantCulture, out var error), error);
        Assert.AreEqual("column edit", binding.Read(model));
        ((System.Collections.IList)model.GetType().GetProperty("People")!.GetValue(model)!).Clear();
        Assert.IsNull(binding.Read(model));
    }

    [TestMethod]
    public void IndexedObjectsKeepTheirExactWriteTypeAndReadOnlyIndexerWritesFailAtBuildTime()
    {
        var assembly = Compile("""
            <DrawingContentControl xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:e="using:Example"
              x:DataType="e:Model" Content="{Binding People[0], Mode=TwoWay}"/>
            """, Models);
        using var target = (DrawingContentControl)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        var model = Activator.CreateInstance(assembly.GetType("Example.Model")!)!; target.DataContext = model;
        var person = Activator.CreateInstance(assembly.GetType("Example.Person")!, "new person")!; target.Content = person;
        Assert.AreSame(person, ((System.Collections.IList)model.GetType().GetProperty("People")!.GetValue(model)!)[0]);
        var error = Assert.Throws<AssertFailedException>(() => Compile("""
            <DrawingTextBox xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:e="using:Example"
              x:DataType="e:Model" Text="{Binding ReadOnly[0], Mode=TwoWay}"/>
            """, "namespace Example; public class Model { public System.Collections.Generic.IReadOnlyList<string> ReadOnly { get; } = new[] { \"one\" }; }"));
        StringAssert.Contains(error.Message, "public setter");
    }
}
