using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.DrawControls.TreeDataGrid.Styles;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class TreeDataGridMarkupTests
{
    private const string Models = """
        using System.Collections.ObjectModel;
        using System.ComponentModel;
        namespace TreeMarkup;
        public class Model:INotifyPropertyChanged {
          public ObservableCollection<Row> Items{get;}=new(){new Row()};
          private string _caption="Initial";public string Caption{get=>_caption;set{_caption=value;PropertyChanged?.Invoke(this,new(nameof(Caption)));}}
          public event PropertyChangedEventHandler? PropertyChanged;
        }
        public class Row:INotifyPropertyChanged {
          public string Name{get;set;}="row";public ObservableCollection<Row> Children{get;}=new(){ };
          public string Label { get; init; } = "initial";
          public bool HasChildren=>Children.Count>0;
          private bool _expanded;public bool Expanded{get=>_expanded;set{_expanded=value;PropertyChanged?.Invoke(this,new(nameof(Expanded)));}}
          public event PropertyChangedEventHandler? PropertyChanged;
        }
        """;
    private static (int Code, string Generated, string Errors) CompileMarkup(string xaml, out string[] references)
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-tree-markup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Concat(new[] { typeof(Markups.MarkupValueFactory).Assembly.Location, typeof(DrawingTreeDataGrid).Assembly.Location, typeof(DrawingPanel).Assembly.Location, typeof(MicroSugar.Mxui.BindableObject).Assembly.Location }).Distinct().ToArray();
            var model = Path.Combine(root, "Model.cs");
            File.WriteAllText(model, Models);
            var context = Path.Combine(root, "types.txt");
            File.WriteAllLines(context, references.Select(path => "R|" + path).Append("S|" + model));
            return BuiltInCompilerMetadataContractTests.Compile(xaml, discoveryContext: context);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static System.Reflection.Assembly Compile(string xaml)
    {
        var result = CompileMarkup(xaml, out var references);
        Assert.AreEqual(0, result.Code, result.Errors);
        var compilation = CSharpCompilation.Create("TreeMarkup" + Guid.NewGuid().ToString("N"), new[] { CSharpSyntaxTree.ParseText(Models), CSharpSyntaxTree.ParseText(result.Generated) }, references.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream();
        var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return System.Reflection.Assembly.Load(bytes.ToArray());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(", Mode=OneWay")]
    [DataRow(", Mode=TwoWay")]
    [DataRow(", Mode=OneWayToSource")]
    public void InitOnlyTreeColumnRejectsOnlyExplicitWrites(string mode)
    {
        var markup = $$"""
            <DrawingTreeDataGrid xmlns="http://www.microsugar.com/mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:m="using:TreeMarkup" x:DataType="m:Model" ItemsSource="{Binding Items}">
              <DrawingTreeDataGridTextColumn Binding="{Binding Label{{mode}}}"/>
            </DrawingTreeDataGrid>
            """;
        if (mode is "" or ", Mode=OneWay")
        {
            Compile(markup);
            return;
        }
        var result = CompileMarkup(markup, out _);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "Binding path 'Label' requires a public setter.");
        StringAssert.Contains(result.Errors, "Input.mxaml(2,");
    }

    [TestMethod]
    public void DeclarativeColumnsInferRowsSupportBindingElementsAndObserveOwnerProperties()
    {
        TestAppContext.EnsureInitialized();
        var assembly = Compile("""
            <DrawingTreeDataGrid xmlns="http://www.microsugar.com/mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:m="using:TreeMarkup" x:DataType="m:Model" ItemsSource="{Binding Items}">
              <DrawingTreeDataGridHierarchicalExpanderColumn ChildrenBinding="{Binding Children}" HasChildrenBinding="{Binding HasChildren}" IsExpandedBinding="{Binding Expanded,Mode=TwoWay}">
                <DrawingTreeDataGridTextColumn x:Name="NameColumn" Header="{Binding Caption}"><DrawingTreeDataGridTextColumn.Binding><Binding Path="Name"/></DrawingTreeDataGridTextColumn.Binding></DrawingTreeDataGridTextColumn>
              </DrawingTreeDataGridHierarchicalExpanderColumn>
            </DrawingTreeDataGrid>
            """);
        using var grid = (DrawingTreeDataGrid)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        var model = Activator.CreateInstance(assembly.GetType("TreeMarkup.Model")!)!;
        grid.DataContext = model;
        grid.Measure(960, 640);
        grid.Arrange(new Rect(0, 0, 960, 640));
        var column = ((DrawingTreeDataGridHierarchicalExpanderColumn)grid.Columns[0]).Inner!;
        Assert.AreEqual("Initial", column.Header);
        model.GetType().GetProperty("Caption")!.SetValue(model, "Changed");
        Assert.AreEqual("Changed", column.Header);
        Assert.AreSame(column, DrawingTree.GetNearestNameScope(grid)!.FindObject("NameColumn"));
        var expander = (DrawingTreeDataGridHierarchicalExpanderColumn)grid.Columns[0];
        var row = grid.Rows![0].Model!;
        expander.IsExpandedBinding!.Write(row, true);
        Assert.IsTrue((bool)row.GetType().GetProperty("Expanded")!.GetValue(row)!);
        ((DrawingTreeDataGridBoundColumn)column).Binding!.Write(row, "edited");
        Assert.AreEqual("edited", row.GetType().GetProperty("Name")!.GetValue(row));
    }

    [TestMethod]
    public void V12ColumnMarkupConvertsWithoutDroppingModelTypesBindingsOrTemplates()
    {
        var root = Path.Combine(Path.GetTempPath(), "mxui-tree-convert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Microsugar.Mxui.slnx")))
                directory = directory.Parent;
            Assert.IsNotNull(directory);
            var data = Path.Combine(directory.FullName, "Source/Tools/Mxui.Avalonia.Converter/Data");
            var path = Path.Combine(root, "Tree.axaml");
            var mapPath = Path.Combine(root, "map.json");
            File.WriteAllText(mapPath, "{}");
            File.WriteAllText(path, """
                <UserControl xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:m="using:TreeMarkup" x:DataType="m:Model">
                  <TreeDataGrid ItemsSource="{CompiledBinding Items}" SelectedIndex="0" SelectionMode="Row,Multiple">
                    <TreeDataGrid.Columns>
                      <TreeDataGridHierarchicalExpanderColumn Header="Tree" ChildrenBinding="{Binding Children}" HasChildrenBinding="{Binding HasChildren}" IsExpandedBinding="{Binding Expanded,Mode=TwoWay}">
                        <TreeDataGridHierarchicalExpanderColumn.Inner><TreeDataGridTextColumn x:Name="NameColumn"><TreeDataGridTextColumn.Binding><Binding Path="Name"/></TreeDataGridTextColumn.Binding></TreeDataGridTextColumn></TreeDataGridHierarchicalExpanderColumn.Inner>
                      </TreeDataGridHierarchicalExpanderColumn>
                      <TreeDataGridTemplateColumn><TreeDataGridTemplateColumn.Header><TextBlock Text="{Binding Caption}"/></TreeDataGridTemplateColumn.Header><TreeDataGridTemplateColumn.CellTemplate><DataTemplate x:DataType="m:Row"><TextBlock Text="{Binding Name}"/></DataTemplate></TreeDataGridTemplateColumn.CellTemplate></TreeDataGridTemplateColumn>
                    </TreeDataGrid.Columns>
                  </TreeDataGrid>
                </UserControl>
                """);
            var report = new MicroSugar.Mxui.AvaloniaConverter.ConversionReport();
            var converter = new MicroSugar.Mxui.AvaloniaConverter.PageConverter(MicroSugar.Mxui.AvaloniaConverter.LibraryMap.Load(mapPath), new(Path.Combine(data, "mxui.inventory.json")), MicroSugar.Mxui.AvaloniaConverter.MappingSeed.Load(Path.Combine(data, "mapping.seed.json")), report);
            var document = converter.Convert(path, null);
            StringAssert.Contains(report.Render("TreeGrid"), "Dropped items: 0");
            // Execute the converted control subtree; page code-behind creation is a separate compiler contract.
            var converted = new System.Xml.Linq.XElement(document.Root!.Elements().Single());
            foreach (var attribute in document.Root.Attributes().Where(a => a.IsNamespaceDeclaration || a.Name.LocalName == "DataType"))
                converted.SetAttributeValue(attribute.Name, attribute.Value);
            var assembly = Compile(converted.ToString());
            using var grid = (DrawingTreeDataGrid)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
            grid.DataContext = Activator.CreateInstance(assembly.GetType("TreeMarkup.Model")!);
            TestAppContext.EnsureInitialized();
            using var scene = new DrawingScene();
            scene.AnimationsEnabled = false;
            scene.Styles.Add(new MicroSugar.Mxui.DrawControls.Styles.AntDesignTheme());
            scene.Styles.Add(new MicroSugar.Mxui.DrawControls.TreeDataGrid.Styles.AntDesignTreeDataGridTheme());
            scene.Content = grid;
            scene.Measure(960, 640);
            scene.Arrange(new Rect(0, 0, 960, 640));
            scene.OnLoaded();
            scene.UpdateLayout();
            Assert.AreEqual("Initial", ((DrawingTextBlock)grid.Columns[1].Header!).Text);
            Assert.AreEqual(2, grid.Columns.Count);
            Assert.IsNotNull(((DrawingTreeDataGridTemplateColumn)grid.Columns[1]).CellTemplate);
            Assert.AreEqual(1, grid.Rows!.Count);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [TestMethod]
    public void NamedNonvisualColumnCanDriveAnOrdinaryVisualBinding()
    {
        var assembly = Compile("""
            <DrawingStack xmlns="http://www.microsugar.com/mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:m="using:TreeMarkup" x:DataType="m:Model">
              <DrawingTreeDataGrid ItemsSource="{Binding Items}" Height="200"><DrawingTreeDataGridTextColumn x:Name="NameColumn" Header="Name" Binding="{Binding Name}"/></DrawingTreeDataGrid>
              <DrawingContentControl Content="{Binding Header,ElementName=NameColumn}"/>
            </DrawingStack>
            """);
        using var root = (DrawingStack)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        var grid = (DrawingTreeDataGrid)root.Children[0];
        var text = (DrawingContentControl)root.Children[1];
        Assert.AreEqual("Name", text.Content);
        grid.Columns[0].Header = "Updated";
        Assert.AreEqual("Updated", text.Content);
    }

    [TestMethod]
    public void BoundTreeFormatUpdatesRealizedCell()
    {
        TestAppContext.EnsureInitialized();
        var assembly = Compile("""
            <DrawingTreeDataGrid xmlns="http://www.microsugar.com/mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:m="using:TreeMarkup" xmlns:k="using:MicroSugar.Mxui.Markups" x:DataType="m:Model" ItemsSource="{Binding Items}">
              <DrawingTreeDataGrid.Resources><x:String x:Key="fmt">A {0}</x:String></DrawingTreeDataGrid.Resources>
              <DrawingTreeDataGridTextColumn Binding="{Binding Name,StringFormat={k:Resource fmt, IsDynamic=True}}"/>
            </DrawingTreeDataGrid>
            """);
        using var grid = (DrawingTreeDataGrid)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        grid.DataContext = Activator.CreateInstance(assembly.GetType("TreeMarkup.Model")!);
        Assert.AreEqual("A {0}", ((DrawingTreeDataGridTextColumn)grid.Columns[0]).StringFormat);
        using var scene = new DrawingScene { AnimationsEnabled = false };
        scene.Styles.Add(new AntDesignTheme());
        scene.Styles.Add(new AntDesignTreeDataGridTheme());
        scene.Content = grid;
        scene.Measure(960, 640);
        scene.Arrange(new Rect(0, 0, 960, 640));
        scene.OnLoaded();
        string Text()
        {
            scene.UpdateLayout();
            var row = grid.RowsPresenter!.GetRealizedElements().Cast<DrawingTreeDataGridRow>().First();
            return ((DrawingTreeDataGridTextCell)row.TryGetCell(0)!).Value;
        }
        Assert.AreEqual("A row", Text());
        grid.Resources["fmt"] = "B {0}";
        Assert.AreEqual("B row", Text());
    }

    [TestMethod]
    [DataRow("""<DrawingTextBlock Text="{Binding Text, Source={x:Reference Chips}}"/>""")]
    [DataRow("""<DrawingTextBlock><DrawingTextBlock.Text><Binding Path="Text" Source="{x:Reference Chips}"/></DrawingTextBlock.Text></DrawingTextBlock>""")]
    [DataRow("""<DrawingTextBlock><DrawingTextBlock.Text><MultiBinding><Binding Path="Text" Source="{x:Reference Chips}"/></MultiBinding></DrawingTextBlock.Text></DrawingTextBlock>""")]

    [DataRow("""<DrawingTreeDataGrid><DrawingTreeDataGridTextColumn Header="{Binding Text, Source={x:Reference Chips}}"/></DrawingTreeDataGrid>""")]
    [DataRow("template")]
    public void ReferenceMatchesForwardElementName(string body)
    {
        const string target = "<DrawingTextBlock x:Name='Chips' Text='label'/>";
        var page = body == "template"
            ? "<DrawingButton><DrawingButton.Template><ControlTemplate><DrawingStack><DrawingTextBlock Text='{Binding Text, Source={x:Reference Chips}}'/>" + target +
                "</DrawingStack></ControlTemplate></DrawingButton.Template></DrawingButton>"
            : body + target;
        var xml = "<DrawingStack xmlns='http://www.microsugar.com/mxui' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" + page + "</DrawingStack>";
        var direct = CompileMarkup(xml.Replace("Source={x:Reference Chips}", "ElementName=Chips")
            .Replace("Source=\"{x:Reference Chips}\"", "ElementName=\"Chips\""), out _);
        Assert.AreEqual(0, direct.Code, direct.Errors);
        var reference = CompileMarkup(xml, out var references);
        Assert.AreEqual(0, reference.Code, reference.Errors);
        // Temporary input path, hash and character offsets differ between the two documents.
        static string[] Operations(string generated) => generated.Split('\n')
            .Where(line => !line.Contains("Input.mxaml", StringComparison.Ordinal)).ToArray();
        CollectionAssert.AreEqual(Operations(direct.Generated), Operations(reference.Generated));
        var compilation = CSharpCompilation.Create("ForwardReference",
            [CSharpSyntaxTree.ParseText(Models), CSharpSyntaxTree.ParseText(reference.Generated)],
            references.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.AreEqual(0, errors.Length, string.Join("\n", errors.Select(error => error.ToString())));
    }

    [TestMethod]
    public void ReferenceInDataGridColumn() => ReferenceMatchesForwardElementName("""
        <DrawingDataGrid><DrawingDataGrid.Columns>
          <DrawingDataGridTextColumn Header="{Binding Text, Source={x:Reference Chips}}"/>
        </DrawingDataGrid.Columns></DrawingDataGrid>
        """);

    [TestMethod]
    public void ReferenceDiagnosticsUseTheElementNameScope()
    {
        static string Error(string options)
        {
            var result = CompileMarkup("<DrawingTextBlock xmlns='http://www.microsugar.com/mxui' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Text='{Binding Text, " + options + "}'/>", out _);
            Assert.AreNotEqual(0, result.Code);
            return result.Errors.Split("error ").Last().Trim();
        }
        const string reference = "Source={x:Reference Chips}";
        Assert.AreEqual(Error("ElementName=Chips"), Error(reference));
        foreach (var other in new[] { "ElementName=Chips", "RelativeSource={RelativeSource Self}", "Source={StaticResource vm}" })
        {
            Error(reference + "," + other);
            Error(other + "," + reference);
        }
    }
}
