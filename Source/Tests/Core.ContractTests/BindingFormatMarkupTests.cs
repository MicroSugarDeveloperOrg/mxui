using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class BindingFormatMarkupTests
{
    [TestMethod]
    [DataRow("""<DrawingTextBlock Text="{Binding FontSize, StringFormat={m:Resource fmt}}"/>""")]
    [DataRow("""<DrawingTextBlock><DrawingTextBlock.Text><Binding Path="FontSize" StringFormat="{m:Resource fmt}"/></DrawingTextBlock.Text></DrawingTextBlock>""")]
    [DataRow("""<DrawingTextBlock><DrawingTextBlock.Text><MultiBinding StringFormat="{m:Resource fmt}"><Binding Path="FontSize"/></MultiBinding></DrawingTextBlock.Text></DrawingTextBlock>""")]
    [DataRow("""<DrawingButton><DrawingButton.Template><ControlTemplate TargetType="DrawingButton"><DrawingTextBlock Text="{Binding FontSize, RelativeSource={RelativeSource TemplatedParent}, StringFormat={m:Resource fmt}}"/></ControlTemplate></DrawingButton.Template></DrawingButton>""")]
    [DataRow("""<DrawingStack.Styles><Style Selector="DrawingTextBlock"><Setter Property="Text" Value="{Binding FontSize, StringFormat={m:Resource fmt}}"/></Style></DrawingStack.Styles>""")]
    [DataRow("""<DrawingDataGrid><DrawingDataGrid.Columns><DrawingDataGridTextColumn Binding="{Binding FontSize, StringFormat={m:Resource fmt}}"/></DrawingDataGrid.Columns></DrawingDataGrid>""")]
    public void CompilesFormatFactory(string child)
    {
        var r = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                          xmlns:m="using:MicroSugar.Mxui.Markups" x:DataType="DrawingTextBlock">
            """ + child + "</DrawingStack>");
        Assert.AreEqual(0, r.Code, r.Errors);
        StringAssert.Contains(r.Generated, "MarkupValueFactory");
        StringAssert.Contains(r.Generated, "ResourceExtension");
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(Markups.MarkupValueFactory).Assembly.Location).Append(typeof(DrawingButton).Assembly.Location)
            .Distinct().Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("GeneratedFormat", [CSharpSyntaxTree.ParseText(r.Generated)],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.AreEqual(0, errors.Length, string.Join("\n", errors.Select(error => error.ToString())));
    }

    private sealed class Formats : IBindableValueFactory, IBindableValueSource
    {
        internal Action<bool, object?>? Signal;
        public object Evaluate(BindableObject target, BindableProperty property) => this;
        public IDisposable Subscribe(Action<bool, object?> publish)
        {
            Signal += publish;
            publish(true, "Count: {0}");
            return new Lease(() => Signal -= publish);
        }
        private sealed class Lease(Action release) : IDisposable { public void Dispose() => release(); }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void LanguageAndValueRefreshAndRecoverFromErrors(bool multi)
    {
        var format = new Formats();
        using var item = new DrawingTextBlock { Text = "2" };
        using var label = new DrawingTextBlock { DataContext = item };
        var path = new DrawingBindingPathSegment(typeof(DrawingTextBlock), static x => ((DrawingTextBlock)x).Text, "Text");
        if (multi) label.SetBinding(DrawingTextBlock.TextProperty, new DrawingMultiBinding(false, null, format,
            null, null, false, null, new DrawingMultiBindingChild(null, path)));
        else label.SetDataContextBinding(DrawingTextBlock.TextProperty,
            new DrawingBindingValueOptions(format, false, null, false, null), path);
        label.OnLoaded();
        Assert.AreEqual("Count: 2", label.Text);
        format.Signal!(true, "共 {0} 条");
        Assert.AreEqual("共 2 条", label.Text);
        item.Text = "3";
        Assert.AreEqual("共 3 条", label.Text);
        foreach (var bad in new string?[] { null, "{7}" })
        {
            format.Signal!(bad != null, bad);
            Assert.AreEqual("3", label.Text);
            Assert.AreEqual(DataValidationErrorKind.Conversion, label.ValidationErrors.Single().Kind);
            format.Signal!(true, "Count: {0}");
            Assert.IsFalse(label.HasValidationErrors);
            Assert.AreEqual("Count: 3", label.Text);
        }
        label.OnUnloaded();
        Assert.IsNull(format.Signal);
    }
}
