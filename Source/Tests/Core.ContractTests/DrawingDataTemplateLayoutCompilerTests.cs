using MicroSugar.Mxui.Data;
using System.Text.Json;
using MicroSugar.Mxui.DrawControls;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingDataTemplateLayoutCompilerTests
{
    private const string Prefix = "global::MicroSugar.Mxui.DrawControls.";
    private const string Body = """
        <DrawingBorder Padding="8">
          <DrawingGrid RowDefinitions="Auto,84" IsVisible="{Binding Enabled}">
            <DrawingTextBlock Text="{Binding Caption}" FontSize="14" MaxLines="1" Trimming="CharacterEllipsis">
              <DrawingTextBlock.Classes><x:String>caption</x:String></DrawingTextBlock.Classes>
            </DrawingTextBlock>
          </DrawingGrid>
        </DrawingBorder>
        """;

    [TestMethod]
    public void ReusableDisplayMetadataRequiresLiveTypedLeafBindings()
    {
        const string metadata = "CanRebindDataContext = true";
        StringAssert.Contains(Compile("<DrawingTextBlock Text=\"{Binding Caption}\"/>"), metadata);
        Assert.IsFalse(Compile("<DrawingTextBlock Text=\"{Binding Caption, Mode=OneTime}\"/>").Contains(metadata, StringComparison.Ordinal));
        Assert.IsFalse(Compile("<DrawingTextBlock Text=\"{Binding Caption}\"/>", typed: false).Contains(metadata, StringComparison.Ordinal));
    }

    [TestMethod]
    public void EligibleTemplateCreatesIndependentPlansWithTypedBindingsAndKeepsFactory()
    {
        var generated = Compile(Body);
        StringAssert.Contains(generated, "private static " + Prefix + "DrawingDataTemplateLayoutPlan CreateLayoutPlan()");
        StringAssert.Contains(generated, "DrawingDataTemplateLayoutNode(-1, typeof(" + Prefix + "DrawingBorder))");
        StringAssert.Contains(generated, "DrawingDataTemplateLayoutNode(0, typeof(" + Prefix + "DrawingGrid))");
        StringAssert.Contains(generated, "DrawingDataTemplateLayoutNode(1, typeof(" + Prefix + "DrawingTextBlock))");
        StringAssert.Contains(generated, "DrawingDataTemplateLayoutBinding(1, " + Prefix + "DrawingElement.IsVisibleProperty");
        StringAssert.Contains(generated, "DrawingDataTemplateLayoutBinding(2, " + Prefix + "DrawingTextBlock.TextProperty");
        StringAssert.Contains(generated, "if (item is not global::Generated.Model value) return null; return value.Caption;");
        StringAssert.Contains(generated, "Generated_Tree.Create(item, scope)");
        Assert.AreEqual(3, generated.Split("{ LayoutPlan = CreateLayoutPlan() }").Length - 1,
            "Dictionary-, drawing-owner- and native-owner factories must create the current plan once per template.");

        var type = LoadFactory(generated);
        var first = (DrawingDataTemplate)type.GetMethod("Create", Type.EmptyTypes)!.Invoke(null, null)!;
        var second = (DrawingDataTemplate)type.GetMethod("Create", [typeof(DrawingResourceDictionary)])!
            .Invoke(null, [new DrawingResourceDictionary()])!;
        using var drawingOwner = new DrawingBorder();
        var third = (DrawingDataTemplate)type.GetMethod("Create", [typeof(IDrawingElement)])!
            .Invoke(null, [drawingOwner])!;
        TestAppContext.EnsureInitialized();
        var fourth = (DrawingDataTemplate)type.GetMethod("Create", [typeof(View)])!
            .Invoke(null, [new MicroSugar.Mxui.Border()])!;
        Assert.IsNotNull(first.LayoutPlan);
        foreach (var template in new[] { second, third, fourth })
        {
            Assert.IsNotNull(template.LayoutPlan);
            Assert.AreNotSame(first.LayoutPlan, template.LayoutPlan);
            CollectionAssert.AreEqual(first.LayoutPlan.Nodes.Select(node => (node.Parent, node.ElementType)).ToArray(),
                template.LayoutPlan.Nodes.Select(node => (node.Parent, node.ElementType)).ToArray());
            CollectionAssert.AreEqual(first.LayoutPlan.Bindings.Select(binding => (binding.Node, binding.Property)).ToArray(),
                template.LayoutPlan.Bindings.Select(binding => (binding.Node, binding.Property)).ToArray());
        }
        Assert.IsNull(type.TypeInitializer, "The layout schema must not depend on a one-time static constructor.");
        var plan = first.LayoutPlan;
        using var original = first.Create(null);
        using var anotherItem = first.Create(null);
        Assert.AreSame(plan, first.LayoutPlan, "Creating items must reuse their template instance's plan.");
        Assert.IsInstanceOfType<DrawingBorder>(original, "The original factory remains usable without a DOM consumer.");
    }

    [TestMethod]
    public void StructureAndBindingChangesAreCarriedByThePlanFactoryMethodBody()
    {
        var before = Compile(Body);
        var after = Compile(Body.Replace("DrawingGrid", "DrawingStack", StringComparison.Ordinal)
            .Replace("RowDefinitions=\"Auto,84\" ", "", StringComparison.Ordinal)
            .Replace("{Binding Caption}", "{Binding Alternate}", StringComparison.Ordinal));
        var beforeFactory = PlanFactory(before);
        var afterFactory = PlanFactory(after);
        Assert.AreEqual(beforeFactory.WithExpressionBody(null).ToFullString(), afterFactory.WithExpressionBody(null).ToFullString(),
            "Structure and getter edits keep the plan factory's metadata signature stable for Hot Reload.");
        Assert.AreNotEqual(beforeFactory.ExpressionBody!.ToFullString(), afterFactory.ExpressionBody!.ToFullString());
        foreach (var source in new[] { before, after })
            Assert.IsFalse(CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes()
                .OfType<ClassDeclarationSyntax>().Single(declaration => declaration.Identifier.ValueText == "Generated")
                .Members.OfType<FieldDeclarationSyntax>().Any(), "No initialized static field may retain the previous layout plan.");

        var oldType = LoadFactory(before);
        var newType = LoadFactory(after);
        var oldPlan = ((DrawingDataTemplate)oldType.GetMethod("Create", Type.EmptyTypes)!.Invoke(null, null)!).LayoutPlan!;
        var newPlan = ((DrawingDataTemplate)newType.GetMethod("Create", Type.EmptyTypes)!.Invoke(null, null)!).LayoutPlan!;
        Assert.AreEqual(typeof(DrawingGrid), oldPlan.Nodes[1].ElementType);
        Assert.AreEqual(typeof(DrawingStack), newPlan.Nodes[1].ElementType);
        Assert.AreEqual("caption", ReadText(oldType, oldPlan));
        Assert.AreEqual("alternate", ReadText(newType, newPlan));

        static MethodDeclarationSyntax PlanFactory(string source) => CSharpSyntaxTree.ParseText(source).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == "CreateLayoutPlan");
        static object? ReadText(Type factory, DrawingDataTemplateLayoutPlan plan)
        {
            var modelType = factory.Assembly.GetType("Generated.Model")!;
            var model = Activator.CreateInstance(modelType)!;
            modelType.GetProperty("Caption")!.SetValue(model, "caption");
            modelType.GetProperty("Alternate")!.SetValue(model, "alternate");
            return plan.Bindings.Single(binding => binding.Property == DrawingTextBlock.TextProperty).Read(model);
        }
    }

    [TestMethod]
    public void CommonLayoutAndPaintBindingsEmitTypedNativeSlotsWithoutChangingTheFactory()
    {
        var generated = Compile("""
            <DrawingBorder Width="{Binding CardWidth}" Padding="{Binding Insets}" Background="{Binding Fill}" Opacity="0.5">
              <DrawingGrid RowDefinitions="Auto,Auto" RowSpacing="{Binding Gap}">
                <DrawingTextBlock Text="{Binding Caption}" />
              </DrawingGrid>
            </DrawingBorder>
            """);
        var type = LoadFactory(generated);
        var template = (DrawingDataTemplate)type.GetMethod("Create", Type.EmptyTypes)!.Invoke(null, null)!;
        Assert.IsNotNull(template.LayoutPlan);
        CollectionAssert.AreEquivalent(new BindableProperty[] { DrawingElement.WidthProperty, DrawingContentPresenter.PaddingProperty,
            DrawingElement.BackgroundProperty, DrawingGrid.RowSpacingProperty, DrawingTextBlock.TextProperty },
            template.LayoutPlan.Bindings.Select(binding => binding.Property).ToArray());
        var model = Activator.CreateInstance(type.Assembly.GetType("Generated.Model")!)!;
        model.GetType().GetProperty("CardWidth")!.SetValue(model, 240d);
        Assert.AreEqual(240d, template.LayoutPlan.Bindings.Single(binding => binding.Property == DrawingElement.WidthProperty).Read(model));
    }

    private static Type LoadFactory(string generated)
    {

        // Compile the emitted factory against the real runtime contract. This
        // also proves the nullable getter and initializer form are valid C#.
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(DrawingDataTemplate).Assembly.Location).Append(typeof(BindableObject).Assembly.Location)
            .Append(typeof(MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics).Assembly.Location).Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("LayoutPlan" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(generated), CSharpSyntaxTree.ParseText("""
                #nullable enable
                namespace Generated;
                public sealed class Model { public string? Caption { get; set; } public string? Alternate { get; set; } public bool Enabled { get; set; }
                    public double CardWidth { get; set; } public double Gap { get; set; }
                    public global::MicroSugar.Mxui.Thickness Insets { get; set; }
                    public global::MicroSugar.Mxui.Media.Brush? Fill { get; set; } }
                """)], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream();
        var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return System.Reflection.Assembly.Load(bytes.ToArray()).GetType("Example.Generated")!;
    }

    [TestMethod]
    [DataRow("x:Name=\"privatePart\"")]
    [DataRow("Foreground=\"{DynamicResource accent}\"")]
    [DataRow("Text=\"{Binding Caption, Mode=OneTime}\"")]
    [DataRow("Text=\"{Binding Caption, Mode=TwoWay}\"")]
    [DataRow("Text=\"{Binding Caption, FallbackValue=missing}\"")]
    [DataRow("Text=\"{Binding Caption, TargetNullValue=empty}\"")]
    [DataRow("Text=\"{Binding Caption, StringFormat='Value: {0}'}\"")]
    public void UnsupportedSemanticsKeepTheNormalFactory(string attribute)
    {
        var text = attribute.StartsWith("Text=", StringComparison.Ordinal) ? "" : " Text=\"literal\"";
        var generated = Compile("<DrawingBorder><DrawingTextBlock " + attribute + text + " /></DrawingBorder>");
        Assert.IsFalse(generated.Contains("CreateLayoutPlan", StringComparison.Ordinal));
        StringAssert.Contains(generated, "Generated_Tree.Create(item, scope)");
    }

    [TestMethod]
    public void ResourcesInteractiveChildrenAndDerivedTypesDoNotAcquireAPlan()
    {
        foreach (var body in new[]
        {
            "<DrawingBorder><DrawingBorder.Resources><x:String x:Key=\"caption\">Hi</x:String></DrawingBorder.Resources><DrawingTextBlock Text=\"literal\" /></DrawingBorder>",
            "<DrawingBorder><DrawingButton /></DrawingBorder>",
            "<DrawingBorder><DrawingItemsControl /></DrawingBorder>",
            "<FancyBorder><DrawingTextBlock Text=\"literal\" /></FancyBorder>"
        })
            Assert.IsFalse(Compile(body).Contains("CreateLayoutPlan", StringComparison.Ordinal), body);
        Assert.IsFalse(Compile("<DrawingTextBlock Text=\"literal\" />", typed: false)
            .Contains("CreateLayoutPlan", StringComparison.Ordinal));
    }

    private static string Compile(string body, bool typed = true)
    {
        var common = new[] { "Padding", "Width", "Height", "IsVisible", "Opacity", "Foreground", "Background" };
        object Type(string name, string content, string[] properties, string? child = null)
            => new { type = Prefix + name, content, properties, contentProperty = child, contentPropertyName = child is null ? null : "Child", contentNullable = child is not null,
                collections = new Dictionary<string, object> { ["Classes"] = new { member = "StyleClasses", kind = "String" } } };
        object Property(string owner, string name, string kind, bool nullable = false)
            => new { field = Prefix + owner + "." + name + "Property", kind, nullable };
        var symbols = JsonSerializer.Serialize(new
        {
            types = new Dictionary<string, string> { ["Item"] = "global::Generated.Model" },
            objects = new Dictionary<string, object>
            {
                ["Item"] = new { type = "global::Generated.Model", content = "None", properties = Array.Empty<string>() },
                ["DrawingBorder"] = Type("DrawingBorder", "Content", common, Prefix + "DrawingDecorator.ChildProperty"),
                ["DrawingGrid"] = Type("DrawingGrid", "Children", [.. common, "RowDefinitions", "ColumnDefinitions", "RowSpacing"]),
                ["DrawingStack"] = Type("DrawingStack", "Children", common),
                ["DrawingTextBlock"] = Type("DrawingTextBlock", "None", [.. common, "Text", "FontSize", "MaxLines", "Trimming"]),
                ["DrawingButton"] = Type("DrawingButton", "None", []),
                ["DrawingItemsControl"] = Type("DrawingItemsControl", "None", []),
                ["FancyBorder"] = new { type = "global::Generated.FancyBorder", content = "Children", properties = Array.Empty<string>() }
            },
            properties = new Dictionary<string, object>
            {
                ["Padding"] = Property("DrawingContentPresenter", "Padding", "Thickness"),
                ["Width"] = Property("DrawingElement", "Width", "Double"),
                ["Height"] = Property("DrawingElement", "Height", "Double"),
                ["IsVisible"] = Property("DrawingElement", "IsVisible", "Boolean"),
                ["Opacity"] = Property("DrawingElement", "Opacity", "Opacity"),
                ["Background"] = Property("DrawingElement", "Background", "Brush", true),
                ["RowSpacing"] = Property("DrawingGrid", "RowSpacing", "Double"),
                ["Foreground"] = Property("DrawingTextBlock", "Foreground", "Brush", true),
                ["Text"] = Property("DrawingTextBlock", "Text", "String", true),
                ["FontSize"] = Property("DrawingTextBlock", "FontSize", "Double"),
                ["MaxLines"] = Property("DrawingTextBlock", "MaxLines", "Integer"),
                ["Trimming"] = Property("DrawingTextBlock", "Trimming", "TextLayoutTrimming")
            },
            bindingSources = new Dictionary<string, object>
            {
                ["Caption"] = new { type = "global::Generated.Model", property = "Caption", kind = "String", nullable = true, writable = true },
                ["Alternate"] = new { type = "global::Generated.Model", property = "Alternate", kind = "String", nullable = true, writable = true },
                ["Enabled"] = new { type = "global::Generated.Model", property = "Enabled", kind = "Boolean" },
                ["CardWidth"] = new { type = "global::Generated.Model", property = "CardWidth", kind = "Double" },
                ["Gap"] = new { type = "global::Generated.Model", property = "Gap", kind = "Double" },
                ["Insets"] = new { type = "global::Generated.Model", property = "Insets", kind = "Thickness" },
                ["Fill"] = new { type = "global::Generated.Model", property = "Fill", kind = "Brush", nullable = true }
            }
        });
        var result = BuiltInCompilerMetadataContractTests.Compile(
            "<DataTemplate xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"" +
            (typed ? " DataType=\"Item\"" : "") + ">" + body + "</DataTemplate>", symbols);
        Assert.AreEqual(0, result.Code, result.Errors);
        return result.Generated;
    }
}
