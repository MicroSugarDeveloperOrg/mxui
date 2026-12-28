using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class BindingConvenienceContractTests
{
    private IMxuiApplication? _previousApplication;
    [TestInitialize] public void UseStandaloneBindingContext() { _previousApplication = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void RestoreApplicationContext() => MxuiApplication.SharedApplication = _previousApplication!;
    private class ValueOwner : BindableObject { }
    private sealed class EditingOwner : BindableObject { }

    [TestMethod]
    public void CommonObjectIndexersUseEffectiveOwnerMetadataAndAllowReadOnlySources()
    {
        var property = BindableProperty.Create<ValueOwner, string>(Guid.NewGuid().ToString("N"), "");
        property.AddOwner<EditingOwner, string>("", defaultBindingMode: BindingMode.TwoWay);
        var source = new ValueOwner(); var target = new EditingOwner(); source[property] = "source";
        target[!property] = source[!property]; target[property] = "edit";
        Assert.AreEqual("edit", source[property]);
        var readOnly = BindableProperty.CreateReadOnly<ValueOwner, string>(Guid.NewGuid().ToString("N"), "read only");
        var reader = new ValueOwner { [!property] = source[!readOnly.BindableProperty] };
        Assert.AreEqual("read only", reader[property]);
        Assert.ThrowsExactly<ArgumentException>(() => reader[!property] = source[readOnly.BindableProperty.Bind(BindingMode.TwoWay)]);
        source.SetValue(readOnly, "updated"); Assert.AreEqual("updated", reader[property]);
        Assert.AreEqual(BindingMode.TwoWay, source[property.Bind(BindingMode.TwoWay)].Mode);
    }

    [TestMethod]
    public void IndexersUseOrdinaryValuesBindingsAndPropertyDefaultModes()
    {
        var source = new DrawingTextBox { Text = "first" };
        var label = new DrawingTextBlock { [!DrawingTextBlock.TextProperty] = source[!DrawingTextBox.TextProperty] };
        var editor = new DrawingTextBox { [!DrawingTextBox.TextProperty] = source[!DrawingTextBox.TextProperty] };
        Assert.AreEqual("first", label.Text); Assert.AreEqual("first", editor.Text);
        editor.Text = "edited"; Assert.AreEqual("edited", source.Text); Assert.AreEqual("edited", label.Text);
        label.Text = "local edit"; Assert.AreEqual("edited", source.Text, "TextBlock uses its OneWay default.");
        source[DrawingTextBox.TextProperty] = "indexed";
        Assert.AreEqual("indexed", source[DrawingTextBox.TextProperty]); Assert.AreEqual("indexed", label.Text);
        label.SetStyleValue(DrawingTextBlock.TextProperty, "style"); label.ClearBinding(DrawingTextBlock.TextProperty);
        Assert.AreEqual("style", label.Text);
        source.Text = "later"; Assert.AreEqual("style", label.Text);
    }

    [TestMethod]
    public void SourceDescriptorsSupportExplicitModesAndReusableDeclarations()
    {
        var source = new DrawingTextBox { Text = "one" };
        var declaration = source[DrawingTextBox.TextProperty.Bind(BindingMode.OneTime)];
        var once = new DrawingTextBox { [!DrawingTextBox.TextProperty] = declaration };
        var twice = new DrawingTextBlock { [!DrawingTextBlock.TextProperty] = declaration };
        source.Text = "two"; Assert.AreEqual("one", once.Text); Assert.AreEqual("one", twice.Text);
        var oneWay = new DrawingTextBox { [!DrawingTextBox.TextProperty] = source[DrawingTextBox.TextProperty.Bind().WithMode(BindingMode.OneWay)] };
        oneWay.Text = "only target"; Assert.AreEqual("two", source.Text);
        source.Text = "three"; Assert.AreEqual("three", oneWay.Text);
        var reverse = new DrawingTextBox { Text = "target first" };
        reverse[!DrawingTextBox.TextProperty] = source[DrawingTextBox.TextProperty.Bind(BindingMode.OneWayToSource)];
        Assert.AreEqual("target first", source.Text);
        source.Text = "source only"; Assert.AreEqual("target first", reverse.Text);
        reverse.Text = "push"; Assert.AreEqual("push", source.Text);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingTextBox.TextProperty.Bind((BindingMode)999));
    }

    [TestMethod]
    public void InvalidIndexerBindingsPreserveThePreviousExpression()
    {
        var source = new DrawingTextBox { Text = "valid" };
        var target = new DrawingTextBlock { [!DrawingTextBlock.TextProperty] = source[!DrawingTextBox.TextProperty] };
        Assert.ThrowsExactly<ArgumentException>(() => target[!DrawingTextBlock.TextProperty] = source[!DrawingElement.WidthProperty]);
        Assert.ThrowsExactly<ArgumentException>(() => target[DrawingButton.ContentProperty] = "wrong owner");
        source.Text = "still bound"; Assert.AreEqual("still bound", target.Text);
        var readOnly = BindableProperty.CreateReadOnly<BindableObject, bool>(Guid.NewGuid().ToString("N"), false);
        Assert.ThrowsExactly<InvalidOperationException>(() => source[!readOnly.BindableProperty] = source[!DrawingElement.IsVisibleProperty]);
        target.Dispose(); source.Text = "after disposal";
    }

    [TestMethod]
    public void TypedFactoryInfersSourceAndValueTypesAndIndexerTargetsAreCollectible()
    {
        var source = new DrawingTextBox { Text = "factory" };
        var target = new DrawingTextBox
        {
            [!DrawingTextBox.TextProperty] = TypedBinding.Create(source, static owner => owner.Text,
                nameof(DrawingTextBox.Text), static (owner, text) => owner.Text = text)
        };
        target.Text = "typed edit"; Assert.AreEqual("typed edit", source.Text);
        var weak = MakeTarget(source);
        for (var index = 0; index < 5 && weak.IsAlive; index++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive, "A long-lived source must not retain an unreferenced target.");
        source.Text = "source remains alive"; GC.KeepAlive(source);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference MakeTarget(DrawingTextBox source)
        => new(new DrawingTextBlock { [!DrawingTextBlock.TextProperty] = source[!DrawingTextBox.TextProperty] });

    [TestMethod]
    public void XamlShorthandLowersToTheSameStaticBindingsAsLongForm()
    {
        foreach (var (shortForm, longForm) in new[]
        {
            ("$self.Width", "Width, RelativeSource=Self"),
            ("#Editor.Width", "Width, ElementName=Editor"),
            ("$parent.Width", "Width, RelativeSource=Ancestor, AncestorType=DrawingElement, AncestorLevel=1, Tree=Logical"),
            ("$parent[0].Width", "Width, RelativeSource=Ancestor, AncestorType=DrawingElement, AncestorLevel=1, Tree=Logical"),
            ("$parent[1].Width", "Width, RelativeSource=Ancestor, AncestorType=DrawingElement, AncestorLevel=2, Tree=Logical"),
            ("$parent[DrawingStack].Width", "Width, RelativeSource=Ancestor, AncestorType=DrawingStack, AncestorLevel=1, Tree=Logical"),
            ("$parent[DrawingStack;1].Width", "Width, RelativeSource=Ancestor, AncestorType=DrawingStack, AncestorLevel=2, Tree=Logical")
        })
        {
            string Xaml(string path) => "<DrawingStack xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" Width=\"480\"><DrawingTextBox x:Name=\"Editor\" Width=\"42\"/><DrawingTextBlock Width=\"{Binding " + path + "}\"/></DrawingStack>";
            var original = BuiltInCompilerMetadataContractTests.Compile(Xaml(longForm));
            var shorthand = BuiltInCompilerMetadataContractTests.Compile(Xaml(shortForm));
            Assert.AreEqual(0, original.Code, original.Errors); Assert.AreEqual(0, shorthand.Code, shorthand.Errors);
            static string WithoutSourceMap(string code) => string.Join('\n', code.Split('\n').Where(line => !line.Contains("DrawingSourceMap.Register(")));
            Assert.AreEqual(WithoutSourceMap(original.Generated), WithoutSourceMap(shorthand.Generated), shortForm);
            Assert.IsFalse(shorthand.Generated.Contains("GetProperty("));
        }
        var alternate = DrawingXamlObjectCompiler.ParseBindingExpression("{Binding Mode=OneWay, Path = $parent[custom:Box;2].Width}");
        Assert.AreEqual("custom:Box", alternate.AncestorType); Assert.AreEqual(3, alternate.AncestorLevel);
        var identity = DrawingXamlObjectCompiler.ParseBindingExpression("{Binding #Editor}");
        Assert.AreEqual(".", identity.Path); Assert.AreEqual("Editor", identity.ElementName);
        var defaults = DrawingXamlObjectCompiler.ApplyDefaultBindingMode("{Binding #Editor.Text, Mode=Default}",
            new("global::MicroSugar.Mxui.DrawControls.DrawingTextBox.TextProperty", DrawingCssValueKind.String, DefaultBindingMode: "TwoWay"));
        Assert.AreEqual("TwoWay", DrawingXamlObjectCompiler.ParseBindingExpression(defaults).Mode);
    }

    [TestMethod]
    public void AnAttachedPropertyOfTheElementItselfIsABindingPath()
    {
        var assembly = CssPaintAndIndexedBindingContractTests.Compile("""
            <DrawingCanvas xmlns="urn:mxui:drawing"><DrawingBorder DrawingCanvas.Left="40"
                Width="{Binding (DrawingCanvas.Left), RelativeSource=Self}" /></DrawingCanvas>
            """, "namespace Example; public sealed class Model { }");
        using var canvas = (DrawingCanvas)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        var border = (DrawingBorder)canvas.Children[0];
        Assert.AreEqual(40, border.Width);
        DrawingCanvas.SetLeft(border, 60);
        Assert.AreEqual(60, border.Width);
    }

    [TestMethod]
    public void XamlShorthandRejectsAmbiguousSourcesAndInvalidAncestorIndices()
    {
        foreach (var path in new[] { "$parent[]", "$parent[-1]", "$parent[1;2]", "$parent[DrawingStack;-1]", "$parent[DrawingStack;2147483647]", "$parent[DrawingStack;0;1]", "$parent[Missing", "$root.Width", "#", "$self..Width", "$parent.", "$parent.Width, ElementName=Editor", "$self.Width, Source={StaticResource VM}", "$parent.Width, Tree=Visual", "$self.Width, Path=Text" })
            Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.ParseBindingExpression("{Binding " + path + "}"), path);
    }
}
