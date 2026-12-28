using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Xml.Linq;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingXamlConstructionOrderTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ParentFirstTemplateKeepsTypedBindingsResourcesAndFailureOwnership(bool failAttachment)
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["Probe"] = new("global::Generated.Probe", DrawingXamlContentKind.Children, ["Width"]),
            ["Host"] = new("global::Generated.Host", DrawingXamlContentKind.Content, [],
                ContentPropertyName: "Child", ClrContent: true),
            ["Text"] = new("global::MicroSugar.Mxui.DrawControls.DrawingTextBlock", DrawingXamlContentKind.None,
                ["Text", "Width", "Foreground"])
        };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        {
            ["Width"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty", DrawingCssValueKind.Double),
            ["Foreground"] = new("global::MicroSugar.Mxui.DrawControls.DrawingTextBlock.ForegroundProperty", DrawingCssValueKind.Brush),
            ["Text"] = new("global::MicroSugar.Mxui.DrawControls.DrawingTextBlock.TextProperty", DrawingCssValueKind.String)
        };
        var generated = DrawingXamlObjectCompiler.Compile(XDocument.Parse("""
            <Probe xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" Width="17">
              <Host><Host.Child><Probe Width="17">
                <Text x:Name="label" Text="{Binding Caption}"
                      Width="{Binding Width, RelativeSource=Ancestor, AncestorType=Probe}"
                      Foreground="{DynamicResource accent}" />
              </Probe></Host.Child></Host>
            </Probe>
            """), "Generated", "Factory", objects, properties,
            new Dictionary<string, DrawingXamlAttachedPropertySymbol>(),
            new Dictionary<string, DrawingXamlBindingSourceSymbol>
            { ["Caption"] = new("global::Generated.Model", "Caption", DrawingCssValueKind.String) },
            new Dictionary<string, DrawingXamlBindingConverterSymbol>(),
            templateResourceScope: true, templateDataContext: true);
        const string code = """
            using MicroSugar.Mxui.DrawControls;
            namespace Generated;
            public class Model : System.ComponentModel.INotifyPropertyChanged
            {
                public string Caption { get; private set; } = "first";
                public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
                public void Update() { Caption = "second"; PropertyChanged?.Invoke(this, new("Caption")); }
            }
            public class Host : DrawingBorder { }
            public class Probe : DrawingPanel
            {
                public static bool Fail;
                public static System.Collections.Generic.List<Probe> Created = new();
                public Probe() { Created.Add(this); }
                public override void OnVisualParentChanged(DrawingParentChangedEventArgs e)
                {
                    if (e.NewParent is Host)
                    {
                        if (Width != 17 || Children.Count != 0)
                            throw new System.InvalidOperationException("Properties must precede attachment, descendants must follow it.");
                        if (Fail) throw new System.InvalidOperationException("attachment-error");
                    }
                    base.OnVisualParentChanged(e);
                }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat(new[] { typeof(DrawingPanel).Assembly.Location, typeof(BindableObject).Assembly.Location }).Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("ParentFirst" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(code), CSharpSyntaxTree.ParseText(generated)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream();
        var emitted = compilation.Emit(bytes); Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        // Reflection runs generated code only in the test harness; applications use static factories.
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        var probe = assembly.GetType("Generated.Probe")!;
        probe.GetField("Fail")!.SetValue(null, failAttachment);
        var model = Activator.CreateInstance(assembly.GetType("Generated.Model")!)!;
        var create = assembly.GetType("Generated.Factory")!.GetMethod("Create")!;
        using var declaration = new DrawingPanel();
        declaration.Resources["accent"] = Brushes.Red;
        if (failAttachment)
        {
            var error = Assert.ThrowsExactly<System.Reflection.TargetInvocationException>(() =>
                create.Invoke(null, [model, declaration.Resources]));
            StringAssert.Contains(error.InnerException!.ToString(), "attachment-error");
            foreach (DrawingPanel owned in (System.Collections.IEnumerable)probe.GetField("Created")!.GetValue(null)!)
                Assert.IsTrue(owned.IsDisposed);
            Assert.IsFalse(declaration.IsDisposed);
            Assert.AreEqual(Brushes.Red, declaration.Resources["accent"]);
            Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
            return;
        }
        using var owner = new DrawingTemplatedControl
        {
            Template = new DrawingControlTemplate(_ => DrawingTemplateResources.Build(declaration,
                resources => (DrawingPanel)create.Invoke(null, [model, resources])!))
        };
        var root = (DrawingPanel)owner.TemplateRoot!;
        var inner = (DrawingPanel)((DrawingBorder)root.Children[0]).Child!;
        var text = (DrawingTextBlock)inner.Children[0];
        Assert.AreEqual("first", text.Text); Assert.AreEqual(17d, text.Width);
        Assert.AreEqual(Brushes.Red, text.Foreground);
        model.GetType().GetMethod("Update")!.Invoke(model, null);
        Assert.AreEqual("second", text.Text);
        inner.Width = 23; Assert.AreEqual(23d, text.Width);
        declaration.Resources["accent"] = Brushes.Blue; Assert.AreEqual(Brushes.Blue, text.Foreground);
        owner.Dispose();
        Assert.IsTrue(text.IsDisposed); Assert.IsTrue(inner.IsDisposed);
        Assert.IsFalse(declaration.IsDisposed);
    }
}
