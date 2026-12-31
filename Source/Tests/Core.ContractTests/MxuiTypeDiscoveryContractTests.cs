using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class MxuiTypeDiscoveryContractTests
{
    [TestMethod]
    [DataRow("e:Generated", 1, "OneWay", true)]
    [DataRow("e:Generated", 1, "TwoWay", true)]
    [DataRow("DrawingUserControl", 1, "TwoWay", true)]
    [DataRow("DrawingPanel", 2, "OneWay", true)]
    [DataRow("e:Unrelated", 1, "OneWay", false)]
    public void HeaderAncestorClassUsesRootDataType(string ancestor, int level, string mode, bool valid)
    {
        using var inputs = new Inputs();
        File.WriteAllText(inputs.Source, """
            using MicroSugar.Mxui.DrawControls;
            namespace Example;
            public partial class Generated : DrawingUserControl { }
            public class Unrelated : DrawingUserControl { }
            public class Model { public bool IsAllSelected { get; set; } }
            public class Inner { }
            """);
        var result = BuiltInCompilerMetadataContractTests.Compile($$$"""
            <DrawingUserControl xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Example.Generated" x:DataType="e:Model">
              <DrawingStack x:DataType="e:Inner">
                <DrawingDataGrid>
                  <DrawingDataGrid.Columns>
                    <DrawingDataGridTextColumn>
                      <DrawingDataGridTextColumn.HeaderTemplate>
                        <DataTemplate>
                          <DrawingCheckBox IsChecked="{Binding DataContext.IsAllSelected, RelativeSource={RelativeSource FindAncestor, AncestorType={x:Type {{{ancestor}}}}, AncestorLevel={{{level}}}}, Mode={{{mode}}}}" />
                        </DataTemplate>
                      </DrawingDataGridTextColumn.HeaderTemplate>
                    </DrawingDataGridTextColumn>
                  </DrawingDataGrid.Columns>
                </DrawingDataGrid>
              </DrawingStack>
            </DrawingUserControl>
            """, discoveryContext: inputs.Context);
        if (!valid)
        {
            Assert.AreNotEqual(0, result.Code);
            StringAssert.Contains(result.Errors, "DataContext.IsAllSelected");
            StringAssert.Contains(result.Errors, "not readable");
            return;
        }
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "global::Example.Model");
        inputs.AssertCompiles(result.Generated, File.ReadAllText(inputs.Source));
    }

    [TestMethod]
    [DataRow("Position", "Name")]
    [DataRow("Row", "Name")]
    [DataRow("ValueRow", "Name")]
    [DataRow("Derived", "Name")]
    [DataRow("Parent", "Child.Name")]
    [DataRow("GetterOnly", "Name")]
    public void ReadOnlyBindingPathsRespectTargetDefault(string type, string path)
    {
        using var inputs = new Inputs();
        const string source = """
            namespace Example;
            public class GetterOnly { public string Name => "test"; }
            public record Position(string Name);
            public class Row { public required string Name { get; init; } }
            public readonly record struct ValueRow(string Name);
            public class Derived : Row { }
            public class Parent { public Row Child { get; } = new Row { Name = "test" }; }
            """;
        File.WriteAllText(inputs.Source, source);
        foreach (var mode in new[] { "", ", Mode=OneWay", ", Mode=TwoWay", ", Mode=OneWayToSource" })
        {
            var binding = $"{{Binding {path}{mode}}}";
            const string declarations = "xmlns=\"http://www.microsugar.com/mxui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:e=\"using:Example\"";
            foreach (var (xaml, defaultsToTwoWay) in new[]
            {
                ($"<DrawingDataGrid {declarations}><DrawingDataGrid.Columns><DrawingDataGridTextColumn x:DataType=\"e:{type}\" Binding=\"{binding}\"/></DrawingDataGrid.Columns></DrawingDataGrid>", false),
                ($"<DrawingTextBox {declarations} x:DataType=\"e:{type}\" Text=\"{binding}\"/>", true)
            })
            {
                var result = BuiltInCompilerMetadataContractTests.Compile(xaml, discoveryContext: inputs.Context);
                var implicitWrite = defaultsToTwoWay && mode.Length == 0;
                if (implicitWrite || mode is ", Mode=TwoWay" or ", Mode=OneWayToSource")
                {
                    Assert.AreNotEqual(0, result.Code, xaml);
                    StringAssert.Contains(result.Errors, $"Binding path '{path}' requires a public setter.");
                    const string hint = "Write Mode=OneWay to display it only.";
                    Assert.AreEqual(implicitWrite, result.Errors.Contains(hint, StringComparison.Ordinal), result.Errors);
                    StringAssert.Contains(result.Errors, "Input.mxaml(1,");
                }
                else
                {
                    Assert.AreEqual(0, result.Code, result.Errors);
                    inputs.AssertCompiles(result.Generated, source);
                }
            }
        }
    }

    [TestMethod]
    [DataRow("local", true)]
    [DataRow("external", false)]
    public void LocalStyleChecksOnlyKnownResourceTypes(string key, bool mismatch)
    {
        using var inputs = new Inputs(twoDimensionalOnly: true);
        var result = BuiltInCompilerMetadataContractTests.Compile($$"""
            <DrawingUserControl xmlns="http://www.microsugar.com/mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Example.Generated">
              <DrawingUserControl.Resources><x:Double x:Key="local">2</x:Double></DrawingUserControl.Resources>
              <DrawingUserControl.Styles>
                <Style Selector="DrawingButton"><Setter Property="Background" Value="{StaticResource {{key}}}" /></Style>
              </DrawingUserControl.Styles>
              <DrawingButton/>
            </DrawingUserControl>
            """, discoveryContext: inputs.Context);
        if (!mismatch) { Assert.AreEqual(0, result.Code, result.Errors); return; }
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "local");
        StringAssert.Contains(result.Errors, "double");
        StringAssert.Contains(result.Errors, "Brush");
    }

    [TestMethod]
    public void BatchKeepsAncestorAliasesLocalAcrossParallelAndReorderedDocuments()
    {
        using var inputs = new Inputs();
        var requests = new List<string[]>();
        var expected = new List<byte[]>();
        foreach (var property in new[] { "ViewportWidth", "ExtentWidth", "ViewportHeight" })
        {
            var page = Path.Combine(inputs.Root, property + ".mxaml");
            File.WriteAllText(page, $$$"""
                <DrawingScrollViewer xmlns="http://www.microsugar.com/mxui">
                  <DrawingBorder Width="{Binding {{{property}}}, RelativeSource={RelativeSource AncestorType=DrawingScrollViewer}}" />
                </DrawingScrollViewer>
                """);
            string[] request = [page, "", page + ".cs", "Example", property, ""];
            Assert.AreEqual(0, DrawingCompilerDriver.Run([.. request, "", "", inputs.Context]));
            requests.Add(request);
            expected.Add(File.ReadAllBytes(request[2]));
        }

        var batch = Path.Combine(inputs.Root, "batch.txt");
        using var session = new DrawingCompilerSession();
        foreach (var order in new[] { requests.ToArray(), requests.AsEnumerable().Reverse().ToArray() })
        {
            foreach (var request in requests) File.Delete(request[2]);
            File.WriteAllLines(batch, new[] { "V|1", "T|" + inputs.Context }
                .Concat(order.Select(request => "S|" + string.Join("|", request))));
            Assert.AreEqual(0, session.CompileBatch(batch));
            for (int i = 0; i < requests.Count; ++i)
                CollectionAssert.AreEqual(expected[i], File.ReadAllBytes(requests[i][2]));
        }
    }

    [TestMethod]
    public void ViewportWidthAncestorBindingFillsWideAndScrollsNarrow()
    {
        using var inputs = new Inputs();
        const string xaml = """
            <DrawingScrollViewer xmlns="http://www.microsugar.com/mxui" HorizontalScrollBarVisibility="Auto">
              <DrawingBorder MinWidth="856" Width="{Binding ViewportWidth, RelativeSource={RelativeSource AncestorType=DrawingScrollViewer}}" />
            </DrawingScrollViewer>
            """;
        var result = BuiltInCompilerMetadataContractTests.Compile(xaml, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        var compilation = CSharpCompilation.Create("ScrollMarkup" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(result.Generated)], inputs.References.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream(); var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        using var root = (DrawingScrollViewer)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        root.OnLoaded();
        foreach (var width in new[] { 1000, 600, 1050 })
        {
            root.Measure(width, 300);
            root.Arrange(new Rect(0, 0, width, 300));
            root.UpdateLayout();
            var child = (DrawingBorder)root.Content!;
            Assert.AreEqual((double)width, root.ViewportWidth);
            Assert.AreEqual(root.ViewportWidth, child.Width);
            Assert.AreEqual(Math.Max(856d, width), child.LayoutRect.Width);
            Assert.AreEqual(Math.Max(0d, 856 - width), root.ScrollableWidth);
            root.ScrollTo(2000, 0);
            Assert.AreEqual(root.ScrollableWidth, root.HorizontalOffset);
        }
    }

    [TestMethod]
    public void ItemTemplateAlternationSelectorAlsoWorksInCss()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile(
            "DrawingItemContainer[DrawingItemsControl.AlternationIndex=1] DrawingBorder.row { background: #FAFBFC; }",
            extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingItemsControl.AlternationIndexProperty");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ItemTemplateAlternationReadsContainerRatherThanTemplateRoot(bool selector)
    {
        using var inputs = new Inputs();
        var styles = selector ? """
            <DrawingItemsControl.Styles>
              <Style Selector="DrawingItemContainer[DrawingItemsControl.AlternationIndex=1] DrawingBorder.row">
                <Setter Property="Background" Value="#FAFBFC"/>
              </Style>
            </DrawingItemsControl.Styles>
            """ : "";
        var background = selector ? "" : """
            Background="{Binding (DrawingItemsControl.AlternationIndex), RelativeSource={RelativeSource AncestorType=DrawingItemContainer}, Converter=e:Converters.Alternate}"
            """;
        var result = BuiltInCompilerMetadataContractTests.Compile($$"""
            <DrawingItemsControl xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" AlternationCount="2">
              {{styles}}
              <DrawingItemsControl.ItemTemplate>
                <DataTemplate x:DataType="e:Model"><DrawingBorder Classes="row" {{background}}/></DataTemplate>
              </DrawingItemsControl.ItemTemplate>
            </DrawingItemsControl>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingItemContainer");
        StringAssert.Contains(result.Generated, "DrawingItemsControl.AlternationIndexProperty");
        var compilation = CSharpCompilation.Create("Alternation" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(Code), CSharpSyntaxTree.ParseText(result.Generated)],
            inputs.References.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream();
        var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        using var items = (DrawingItemsControl)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        object Row() => Activator.CreateInstance(assembly.GetType("Example.Model")!)!;
        var rows = new System.Collections.ObjectModel.ObservableCollection<object> { Row(), Row(), Row() };
        items.ItemsSource = rows;
        void Check()
        {
            Assert.AreEqual(rows.Count, items.ItemContainers.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                var container = items.ItemContainers[i];
                container.ApplyTemplate();
                container.Measure(320, 48);
                var root = container.TemplateRoot as DrawingBorder ??
                    (DrawingBorder)((IDrawingContainer)container.TemplateRoot!).Children[0];
                Assert.AreEqual(i % 2 == 1, root.Background != null, $"row {i}");
            }
        }
        Check();
        rows.Insert(0, Row()); Check();
        rows.Move(0, 3); Check();
        rows.RemoveAt(1); Check();
    }

    [TestMethod]
    public void DisplayMemberCanBeUsedInsideATypedDataTemplate()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingContentControl xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingContentControl.ContentTemplate>
                <DataTemplate x:DataType="e:Model">
                  <DrawingComboBox ItemsSource="{Binding Entries}" DisplayMemberPath="Caption"/>
                </DataTemplate>
              </DrawingContentControl.ContentTemplate>
            </DrawingContentControl>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingStyleBinding.DataContext");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void AlternationCanBeReadInACompiledStyleSelector()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTheme xmlns="urn:mxui:drawing-theme" xmlns:d="using:MicroSugar.Mxui.DrawControls"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="{x:Type d:DrawingListBoxItem}">
              <Style Selector="^[DrawingItemsControl.AlternationIndex=1]">
                <Setter Property="Opacity" Value="0.8" />
              </Style>
            </ControlTheme>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingItemsControl.AlternationIndexProperty");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("x:ItemType=\"e:Model\" DisplayMemberPath=\"Child.Caption\"")]
    [DataRow("DisplayMemberPath=\"Child.Caption\"")]
    [DataRow("DisplayMemberBinding=\"{Binding Child.Caption}\"")]
    public void DisplayMemberUsesTheCollectionElementType(string member)
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile($$"""
            <DrawingListBox xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model"
                     {{member}} AlternationCount="3" ItemsSource="{Binding Entries}"/>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingStyleBinding.DataContext");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("DisplayMemberPath=\"Caption\"", "x:ItemType")]
    [DataRow("x:ItemType=\"e:Model\" DisplayMemberPath=\"Missing\"", "Missing")]
    [DataRow("x:ItemType=\"e:Model\" DisplayMemberPath=\"Caption\" ItemTemplate=\"{StaticResource Row}\"", "ItemTemplate")]
    public void DisplayMemberDiagnosesMissingTypePathAndTemplateConflict(string attributes, string expected)
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile($$"""
            <DrawingItemsControl xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example"
                     xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" {{attributes}}/>
            """, discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, expected);
    }

    [TestMethod]
    public void DataGridDeclarationsCompileAndBindTheRealGalleryViewModel()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingDataGrid xmlns="http://www.microsugar.com/mxui"
                             xmlns:m="using:MicroSugar.Mxui.RenderSample"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             x:DataType="m:RenderSampleDataGridModel"
                             ItemsSource="{Binding Items}"
                             MergedCellsSource="{Binding MergeRegions}"
                             GroupDescriptionsSource="{Binding GroupDefinitions}"
                             ExpandedRowDetailsSource="{Binding DetailRows}"
                             PageGrouping="{Binding PageGroups}">
              <DrawingDataGrid.Columns>
                <DrawingDataGridTextColumn Header="Name" Width="120"/>
                <DrawingDataGridTextColumn Header="Status" Width="120"/>
              </DrawingDataGrid.Columns>
            </DrawingDataGrid>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
        StringAssert.Contains(result.Generated, "DrawingDataGridPageGrouping");
        var compilation = CSharpCompilation.Create("DataGridMarkup" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(Code), CSharpSyntaxTree.ParseText(result.Generated)],
            inputs.References.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream(); var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        using var grid = (DrawingDataGrid)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        grid.Theme = null;
        var merge = new DrawingDataGridMerge(0, 0, 2, 1);
        var model = new RenderSampleDataGridModel
        {
            Items = Enumerable.Range(0, 6).Select(index => new RenderSampleDataGridRowModel { Id = index, Status = index < 3 ? "a" : "b" }).ToArray(),
            MergeRegions = new[] { merge },
            GroupDefinitions = new[] { new DrawingDataGridGroupDescription(
                new DrawingDataGridValueAccessor<RenderSampleDataGridRowModel, string>(row => row.Status)) },
            DetailRows = new[] { 1 }
        };
        grid.DataContext = model;
        grid.Measure(1100, 700); grid.Arrange(new Rect(0, 0, 1100, 700));
        Assert.AreEqual(2, grid.Groups.Count); Assert.AreSame(merge, grid.MergedCells.Single());
        Assert.IsTrue(grid.IsRowDetailsExpanded(1));
        grid.SetRowDetailsExpanded(3, true);
        CollectionAssert.AreEqual(new[] { 1, 3 }, model.DetailRows.ToArray(), "MXAML's default binding direction must write user state back.");
        model.MergeRegions = Array.Empty<DrawingDataGridMerge>();
        grid.Measure(1100, 700);
        Assert.AreEqual(0, grid.MergedCells.Count, "The generated binding must observe ViewModel replacement.");
        var replacement = new RenderSampleDataGridModel
        {
            Items = Enumerable.Range(0, 4).Select(index => new RenderSampleDataGridRowModel { Id = index }).ToArray(),
            DetailRows = new[] { 2 }
        };
        grid.DataContext = replacement;
        grid.Measure(1100, 700);
        Assert.IsTrue(grid.IsRowDetailsExpanded(2)); Assert.IsFalse(grid.IsRowDetailsExpanded(1));
        CollectionAssert.AreEqual(new[] { 2 }, replacement.DetailRows.ToArray(), "Changing context must not overwrite incoming state with the retired view state.");
    }

    [TestMethod]
    [DataRow("Binding ElementName=Target")]
    [DataRow("x:Reference Target")]
    public void PagesCompileCompositingSnapAndTileBrushMembers(string visualReference)
    {
        using var inputs = new Inputs();
        const string markup = """
            <DrawingStack xmlns="http://www.microsugar.com/mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingBorder x:Name="Target" BlendMode="Multiply">
                <DrawingBorder.OpacityMask>
                  <LinearGradientBrush StartPoint="0,0" EndPoint="1,0"><GradientStop Offset="0" Color="Black" /><GradientStop Offset="1" Color="Transparent" /></LinearGradientBrush>
                </DrawingBorder.OpacityMask>
              </DrawingBorder>
              <DrawingScrollViewer HorizontalSnapPointsType="MandatorySingle" VerticalSnapPointsAlignment="Center" IsScrollChainingEnabled="False" />
              <DrawingBorder>
                <DrawingBorder.Background>
                  <DrawingBrush TileMode="Tile" DestinationRect="0%,0%,50%,50%">
                    <GeometryDrawing Brush="Red" Geometry="M0,0 L10,0 L10,10 Z" />
                  </DrawingBrush>
                </DrawingBorder.Background>
              </DrawingBorder>
              <DrawingBorder>
                <DrawingBorder.Background><VisualBrush Visual="{Binding ElementName=Target}" Stretch="Fill" /></DrawingBorder.Background>
              </DrawingBorder>
            </DrawingStack>
            """;
        var result = BuiltInCompilerMetadataContractTests.Compile(markup.Replace("{Binding ElementName=Target}", "{" + visualReference + "}"), discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
        var compilation = CSharpCompilation.Create("PageMembers" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(Code), CSharpSyntaxTree.ParseText(result.Generated)],
            inputs.References.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream(); var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        using var root = (DrawingStack)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        var target = (DrawingBorder)root.Children[0];
        Assert.AreEqual(MicroSugar.Mxui.Rendering.DrawingBlendMode.Multiply, target.BlendMode);
        Assert.IsInstanceOfType<MicroSugar.Mxui.Media.LinearGradientBrush>(target.OpacityMask);
        var viewer = (DrawingScrollViewer)root.Children[1];
        Assert.AreEqual(SnapPointsType.MandatorySingle, viewer.HorizontalSnapPointsType);
        Assert.AreEqual(SnapPointsAlignment.Center, viewer.VerticalSnapPointsAlignment);
        Assert.IsFalse(viewer.IsScrollChainingEnabled);
        Assert.IsInstanceOfType<DrawingBrush>(((DrawingBorder)root.Children[2]).Background);
        Assert.AreSame(target, ((DrawingVisualBrush)((DrawingBorder)root.Children[3]).Background!).Visual);
    }

    [TestMethod]
    public void BindingShorthandsInferAncestorAndForwardNameContextsInTheirOwnScopes()
    {
        using var inputs = new Inputs();
        const string markup = """
            <DrawingStack xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example"
                          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model">
              <e:Badge x:DataType="e:Other">
                <DrawingTextBlock Text="{Binding $parent[e:Badge].DataContext.Caption}"/>
                <DrawingTextBlock Text="{Binding $parent[DrawingStack].DataContext.Caption}"/>
                <DrawingTextBlock Text="{Binding $parent[1].DataContext.Caption}"/>
                <DrawingTextBlock Text="{Binding $self.DataContext.Caption}"/>
                <DrawingTextBlock Text="{Binding #Later.DataContext.Caption}"/>
              </e:Badge>
              <DrawingStack x:Name="Later" x:DataType="e:Other"/>
            </DrawingStack>
            """;
        var result = BuiltInCompilerMetadataContractTests.Compile(markup, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
        StringAssert.Contains(result.Generated, "typeof(global::Example.Model)");
        StringAssert.Contains(result.Generated, "typeof(global::Example.Other)");
        var compilation = CSharpCompilation.Create("BindingScopes" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(Code), CSharpSyntaxTree.ParseText(result.Generated)],
            inputs.References.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream(); var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        using var root = (DrawingStack)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        object Context(string type, string caption)
        {
            var value = Activator.CreateInstance(assembly.GetType("Example." + type)!)!;
            value.GetType().GetProperty("Caption")!.SetValue(value, caption); return value;
        }
        var inner = (DrawingPanel)root.Children[0]; var later = (DrawingStack)root.Children[1];
        root.DataContext = Context("Model", "outer"); inner.DataContext = Context("Other", "inner"); later.DataContext = Context("Other", "named");
        CollectionAssert.AreEqual(new[] { "inner", "outer", "outer", "inner", "named" }, inner.Children.Cast<DrawingTextBlock>().Select(text => text.Text).ToArray());
        var alternate = new DrawingStack { DataContext = Context("Model", "replacement") };
        root.Children.Remove(inner); alternate.Children.Add(inner);
        Assert.AreEqual("replacement", ((DrawingTextBlock)inner.Children[1]).Text);
        Assert.AreEqual("replacement", ((DrawingTextBlock)inner.Children[2]).Text);
        alternate.Children.Remove(inner); root.Children.Add(inner);
        Assert.AreEqual("outer", ((DrawingTextBlock)inner.Children[1]).Text);
    }

    [TestMethod]
    public void RealHotReloadEditorMarkupCreatesAndScrollsWithoutAnExtraChild()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        const string relative = "Source/Samples/HotReload/HotReloadSample.Shared/Views/Pages/EditorPage.mxaml";
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, relative))) directory = directory.Parent;
        Assert.IsNotNull(directory, "Locate the actual sample markup in the repository.");
        using var inputs = new Inputs();
        var markup = File.ReadAllText(Path.Combine(directory.FullName, relative));
        var output = Path.Combine(inputs.Root, "EditorPage.g.cs");
        Assert.AreEqual(0, DrawingCompilerDriver.Run([
            Path.Combine(directory.FullName, relative), "-", output, "Example", "Generated", "", "", "", inputs.Context]));
        var compilation = CSharpCompilation.Create("HotReloadSampleMarkup" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(File.ReadAllText(output))], inputs.References.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream(); var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        using var root = (DrawingScrollViewer)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        var content = (DrawingStack)root.Content!;
        Assert.AreEqual(System.Xml.Linq.XDocument.Parse(markup).Root!.Elements().Single().Elements().Count(), content.Children.Count);
        root.Measure(900, 350); root.Arrange(new Rect(0, 0, 900, 350));
        root.ScrollTo(100); Assert.AreEqual(100d, root.VerticalOffset);
        root.Measure(700, 250); root.Arrange(new Rect(0, 0, 700, 250));
        Assert.AreSame(content, root.Content);
        foreach (var child in content.Children.ToArray()) child.Dispose(); content.Dispose();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ScrollViewerImplicitAndExplicitContentBuildAndScrollThroughTheContentSlot(bool explicitContent)
    {
        using var inputs = new Inputs();
        var body = "<DrawingStack><DrawingBorder Height=\"1200\"/></DrawingStack>";
        var xaml = "<DrawingScrollViewer xmlns=\"http://www.microsugar.com/mxui\">" +
            (explicitContent ? "<DrawingScrollViewer.Content>" + body + "</DrawingScrollViewer.Content>" : body) + "</DrawingScrollViewer>";
        var result = BuiltInCompilerMetadataContractTests.Compile(xaml, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
        StringAssert.Contains(result.Generated, "node0.Content = node1;");
        var compilation = CSharpCompilation.Create("ScrollMarkup" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(result.Generated)], inputs.References.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream(); var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        using var root = (DrawingScrollViewer)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        Assert.IsInstanceOfType<DrawingStack>(root.Content);
        root.Measure(500, 300); root.Arrange(new Rect(0, 0, 500, 300)); root.ScrollTo(200);
        Assert.AreEqual(200d, root.VerticalOffset); Assert.IsTrue(root.ExtentHeight >= 1200);
        var mixed = BuiltInCompilerMetadataContractTests.Compile(xaml.Replace("</DrawingScrollViewer>", "<DrawingBorder/></DrawingScrollViewer>", StringComparison.Ordinal), discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, mixed.Code);
    }

    [TestMethod]
    public void ScrollViewerContentNullAndResourceUseClrSetter()
    {
        using var inputs = new Inputs();
        var empty = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScrollViewer xmlns="http://www.microsugar.com/mxui">
              <DrawingScrollViewer.Content>{x:Null}</DrawingScrollViewer.Content>
            </DrawingScrollViewer>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, empty.Code, empty.Errors); inputs.AssertCompiles(empty.Generated);
        StringAssert.Contains(empty.Generated, "node0.Content = null;");
        var resource = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScrollViewer xmlns="http://www.microsugar.com/mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingScrollViewer.Resources><DrawingTextBlock x:Key="body" Text="body"/></DrawingScrollViewer.Resources>
              <DrawingScrollViewer.Content>{StaticResource body}</DrawingScrollViewer.Content>
            </DrawingScrollViewer>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, resource.Code, resource.Errors); inputs.AssertCompiles(resource.Generated);
        StringAssert.Contains(resource.Generated, "node0.Content = ");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ScrollViewerTemplateContentPreservesNamedDescendantsAndTheirBindings(bool explicitContent)
    {
        using var inputs = new Inputs();
        var body = "<d:DrawingStack><d:DrawingTextBlock x:Name=\"label\" Foreground=\"{TemplateBinding Foreground}\"/></d:DrawingStack>";
        var xaml = "<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"using:MicroSugar.Mxui.DrawControls\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"d:DrawingContentControl\"><d:DrawingScrollViewer>" +
            (explicitContent ? "<d:DrawingScrollViewer.Content>" + body + "</d:DrawingScrollViewer.Content>" : body) + "</d:DrawingScrollViewer></ControlTemplate>";
        var result = BuiltInCompilerMetadataContractTests.Compile(xaml, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
        var compilation = CSharpCompilation.Create("ScrollTemplate" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(result.Generated)], inputs.References.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream(); var emitted = compilation.Emit(bytes);
        Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        var template = (DrawingControlTemplate)assembly.GetType("Example.Generated")!.GetMethod("Create")!.Invoke(null, null)!;
        using var control = new DrawingContentControl { Foreground = Brushes.Red, Template = template };
        using var scene = new DrawingScene(null); scene.Children.Add(control);
        var scroll = (DrawingScrollViewer)control.TemplateRoot!; Assert.IsInstanceOfType<DrawingStack>(scroll.Content);
        var label = control.TemplateNameScope!.Get<DrawingTextBlock>("label"); Assert.AreEqual(Brushes.Red, label.Foreground);
        control.Foreground = Brushes.Blue; Assert.AreEqual(Brushes.Blue, label.Foreground);
        control.Template = new DrawingControlTemplate(_ => new DrawingPanel()); Assert.IsTrue(scroll.IsDisposed); Assert.IsTrue(label.IsDisposed);
    }

    [TestMethod]
    public void InlineScrollContentPresenterBindsToTemplateOwnerAndGeneratedCodeCompiles()
    {
        using var inputs = new Inputs(twoDimensionalOnly: true);
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="using:MicroSugar.Mxui.DrawControls"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="d:DrawingContentControl">
              <d:DrawingScrollViewer>
                <d:DrawingScrollViewer.Content>
                  <d:DrawingContentPresenter x:Name="PART_ContentPresenter" Content="{TemplateBinding Content}"
                      ContentTemplate="{TemplateBinding ContentTemplate}" Foreground="{TemplateBinding Foreground}" />
                </d:DrawingScrollViewer.Content>
              </d:DrawingScrollViewer>
            </ControlTemplate>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        inputs.AssertCompiles(xaml.Generated);
        StringAssert.Contains(xaml.Generated, "context.Bind(");
        StringAssert.Contains(xaml.Generated, "PART_ContentPresenter");
    }
    [TestMethod]
    public void NavigationAndTransitionSlidePoliciesAreStaticallyDiscoveredAndGeneratedCodeCompiles()
    {
        using var inputs = new Inputs(twoDimensionalOnly: true);
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingStack xmlns="http://www.microsugar.com/mxui">
              <DrawingTransitionContentControl PageTransition="Slide" SlideEffect="FromBottom"/>
              <DrawingNavigationView PageTransition="Slide" SlideEffect="FromLeft" IsTransitionReversed="True"/>
            </DrawingStack>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, xaml.Code, xaml.Errors); inputs.AssertCompiles(xaml.Generated);
        var css = BuiltInCompilerMetadataContractTests.Compile("DrawingNavigationView { slide-effect: from-right; page-transition: slide; }",
            extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, css.Code, css.Errors); inputs.AssertCompiles(css.Generated);
        StringAssert.Contains(css.Generated, "DrawingSlideNavigationTransitionEffect.FromRight");
    }

    [TestMethod]
    public void ShadowingClrWrapperKeepsTheBindablePropertyNullabilityForTransitions()
    {
        // In preview.5, an Avalonia-compat control hides RenderTransform with a nullable
        // wrapper of another type. Markup still assigns DrawingElement.RenderTransformProperty (non-nullable), so a
        // transform transition must compile, as in preview.4.
        const string code = """
            #nullable enable
            namespace Compat;
            public sealed class CompatTransform { }
            public class ArcGlyph : MicroSugar.Mxui.DrawControls.DrawingBorder
            {
                public new CompatTransform? RenderTransform { get => null; set { } }
            }
            """;
        using var inputs = new Inputs();
        File.WriteAllText(inputs.Source, code);
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingStack xmlns="http://www.microsugar.com/mxui" xmlns:c="using:Compat">
              <c:ArcGlyph Width="20" Height="20">
                <c:ArcGlyph.Transitions>
                  <Transitions><TransformOperationsTransition Property="RenderTransform" Duration="0:0:0.2" /></Transitions>
                </c:ArcGlyph.Transitions>
              </c:ArcGlyph>
            </DrawingStack>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        inputs.AssertCompiles(xaml.Generated, code);
        StringAssert.Contains(xaml.Generated, "DrawingTransformTransition { Property = global::MicroSugar.Mxui.DrawControls.DrawingElement.RenderTransformProperty");
    }

    [TestMethod]
    public void InteractionPropertiesAndNewControlsGenerateStaticXamlAndCss()
    {
        using var inputs = new Inputs();
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="http://www.microsugar.com/mxui">
              <DrawingStack>
                <DrawingTextBox IsPassword="True" PasswordChar="•" UndoGroupingEnabled="True" UndoGroupingInterval="800" IsSelectionHandlesEnabled="False"/>
                <DrawingScrollViewer IsInertiaEnabled="False" Height="120"><DrawingSpatialItemsControl Layout="UniformGrid" Columns="10" ItemWidth="80" ItemHeight="30" Overscan="2"/></DrawingScrollViewer>
                <DrawingVirtualizingItemsControl AutoEstimateItemExtent="True"/>
                <DrawingTreeView SelectionMode="Multiple" IsReorderEnabled="True"/>
                <DrawingTabControl IsTabCloseEnabled="True" IsTabReorderEnabled="True"/>
                <DrawingNavigationView CacheLimit="4"/>
              </DrawingStack>
            </DrawingScene>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, xaml.Code, xaml.Errors); inputs.AssertCompiles(xaml.Generated);
        StringAssert.Contains(xaml.Generated, "(char)0x2022"); StringAssert.Contains(xaml.Generated, "DrawingSpatialLayout.UniformGrid");
        var css = BuiltInCompilerMetadataContractTests.Compile("DrawingTextBox { PasswordChar: \"*\"; UndoGroupingEnabled: true; }", extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, css.Code, css.Errors); inputs.AssertCompiles(css.Generated); StringAssert.Contains(css.Generated, "(char)0x002A");
        var invalid = BuiltInCompilerMetadataContractTests.Compile("<DrawingTextBox xmlns=\"http://www.microsugar.com/mxui\" PasswordChar=\"😀\"/>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, invalid.Code); StringAssert.Contains(invalid.Errors, "character");
    }
    [TestMethod]
    public void DiscoveredTemplateContractsRejectMissingAndWrongPartsWithoutInheritingListBoxParts()
    {
        using var inputs = new Inputs();
        string Xaml(string target, string child) => $"<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"http://www.microsugar.com/mxui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"d:{target}\">{child}</ControlTemplate>";
        var missing = BuiltInCompilerMetadataContractTests.Compile(Xaml("DrawingListBox", "<d:DrawingPanel/>"), discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, missing.Code); StringAssert.Contains(missing.Errors, "PART_ItemsPresenter");
        var wrong = BuiltInCompilerMetadataContractTests.Compile(Xaml("DrawingListBox", "<d:DrawingButton x:Name=\"PART_ItemsPresenter\"/>"), discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, wrong.Code); StringAssert.Contains(wrong.Errors, "expected");
        var combo = BuiltInCompilerMetadataContractTests.Compile(Xaml("DrawingComboBox", "<d:DrawingPanel/>"), discoveryContext: inputs.Context);
        Assert.AreEqual(0, combo.Code, combo.Errors); inputs.AssertCompiles(combo.Generated);
        var tab = BuiltInCompilerMetadataContractTests.Compile(Xaml("DrawingTabControl", "<d:DrawingTabStripPresenter x:Name=\"PART_TabStrip\"/>"), discoveryContext: inputs.Context);
        Assert.AreEqual(0, tab.Code, tab.Errors); inputs.AssertCompiles(tab.Generated);
    }
    [TestMethod]
    public void SourceContractsReplaceBaseRequirementsAndConditionalThemeModesAreChecked()
    {
        using var inputs = new Inputs();
        var source = Code.Replace("namespace Example {", """
            namespace Example {
              [DrawingTemplateContract]
              [DrawingTemplatePart("PART_Action", typeof(DrawingButton), DrawingTemplatePartRequirement.Required)]
              public class ContractControl : DrawingListBox {
                private static readonly System.Collections.Generic.IReadOnlyList<DrawingTemplatePart> Parts =
                  System.Array.AsReadOnly(new[] { DrawingTemplatePart.Create<DrawingButton>("PART_Action", DrawingTemplatePartRequirement.Required) });
                public override System.Collections.Generic.IReadOnlyList<DrawingTemplatePart> TemplateParts => Parts;
              }
              [DrawingTemplateContract]
              public class EmptyContract : ContractControl {
                public override System.Collections.Generic.IReadOnlyList<DrawingTemplatePart> TemplateParts => System.Array.Empty<DrawingTemplatePart>();
              }
            """, StringComparison.Ordinal);
        File.WriteAllText(inputs.Source, source);
        var valid = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="http://www.microsugar.com/mxui" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="e:ContractControl">
              <d:DrawingRepeatButton x:Name="PART_Action"/>
            </ControlTemplate>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, valid.Code, valid.Errors); inputs.AssertCompiles(valid.Generated, source); // Button subclass, no ListBox presenter required.
        var empty = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="http://www.microsugar.com/mxui" xmlns:e="using:Example" TargetType="e:EmptyContract"><d:DrawingPanel/></ControlTemplate>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, empty.Code, empty.Errors); inputs.AssertCompiles(empty.Generated, source);
        var condition = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTheme xmlns="urn:mxui:drawing-theme" xmlns:d="using:MicroSugar.Mxui.DrawControls" TargetType="d:DrawingComboBox">
              <Setter Property="IsEditable" Value="True"/>
              <Setter Property="Template"><ControlTemplate><d:DrawingPanel/></ControlTemplate></Setter>
            </ControlTheme>
            """, discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, condition.Code); StringAssert.Contains(condition.Errors, "PART_EditableTextBox");
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ToolBarInterfacePartsAreCheckedForSourceAndReferenceAssemblyTypes(bool referenceAssembly)
    {
        using var inputs = new Inputs();
        var source = Code.Replace("namespace Example {", """
            namespace Example {
              public class ForeignStrip : DrawingPanel, IDrawingToolBarPresenter {
                static ForeignStrip() { throw new System.Exception("discovery must not execute this"); }
                public ForeignStrip() : base(DrawingChildRelationship.Visual) { }
                public bool IsBorrowedChild(IDrawingElement child) => false;
                public void PresentItems(System.Collections.Generic.IReadOnlyList<IDrawingElement> items) { }
                public System.IDisposable Attach(IDrawingToolBarPresentationContext context) => new Lease();
                private sealed class Lease : System.IDisposable { public void Dispose() { } }
              }
            """, StringComparison.Ordinal);
        File.WriteAllText(inputs.Source, source);
        var references = inputs.References;
        if (referenceAssembly)
        {
            var compilation = CSharpCompilation.Create("ForeignParts", [CSharpSyntaxTree.ParseText(source)],
                references.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var dll = Path.Combine(inputs.Root, "ForeignParts.dll");
            using (var stream = File.Create(dll))
            {
                var emit = compilation.Emit(stream);
                Assert.IsTrue(emit.Success, string.Join("\n", emit.Diagnostics));
            }
            references = references.Append(dll).ToArray();
            File.WriteAllLines(inputs.Context, references.Select(path => "R|" + path));
        }
        string Template(string child) => $"""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="http://www.microsugar.com/mxui" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="d:DrawingToolBar">{child}</ControlTemplate>
            """;
        var valid = BuiltInCompilerMetadataContractTests.Compile(Template("<e:ForeignStrip x:Name=\"PART_ItemsPresenter\"/>"), discoveryContext: inputs.Context);
        Assert.AreEqual(0, valid.Code, valid.Errors);
        if (referenceAssembly)
        {
            var generated = CSharpCompilation.Create("Consumer", [CSharpSyntaxTree.ParseText(valid.Generated)],
                references.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            Assert.IsFalse(generated.GetDiagnostics().Any(error => error.Severity == DiagnosticSeverity.Error), string.Join("\n", generated.GetDiagnostics()));
        }
        else inputs.AssertCompiles(valid.Generated, source);
        var wrong = BuiltInCompilerMetadataContractTests.Compile(Template("<d:DrawingPanel x:Name=\"PART_ItemsPresenter\"/>"), discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, wrong.Code); StringAssert.Contains(wrong.Errors, "IDrawingToolBarPresenter");
        var optional = BuiltInCompilerMetadataContractTests.Compile(Template("""
            <d:DrawingStack><e:ForeignStrip x:Name="PART_ItemsPresenter"/><d:DrawingPanel x:Name="PART_OverflowPresenter"/></d:DrawingStack>
            """), discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, optional.Code); StringAssert.Contains(optional.Errors, "IDrawingBorrowedItemsPresenter");
        var missing = BuiltInCompilerMetadataContractTests.Compile(Template("<d:DrawingPanel/>"), discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, missing.Code); StringAssert.Contains(missing.Errors, "PART_ItemsPresenter");
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FunctionalEditorPartsAcceptSourceAndReferenceTypesWithoutExecutingThem(bool referenceAssembly)
    {
        using var inputs = new Inputs();
        var source = Code.Replace("namespace Example {", """
            namespace Example {
              public class ForeignEditor : global::MicroSugar.Mxui.RenderSample.RenderSampleTextEditor {
                static ForeignEditor() { throw new System.Exception("discovery must not execute this"); }
              }
            """, StringComparison.Ordinal);
        File.WriteAllText(inputs.Source, source);
        var references = inputs.References;
        if (referenceAssembly)
        {
            var compilation = CSharpCompilation.Create("ForeignEditors", [CSharpSyntaxTree.ParseText(source)],
                references.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var dll = Path.Combine(inputs.Root, "ForeignEditors.dll");
            using (var stream = File.Create(dll))
            {
                var emitted = compilation.Emit(stream);
                Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
            }
            references = references.Append(dll).ToArray();
            File.WriteAllLines(inputs.Context, references.Select(path => "R|" + path));
        }
        string Template(string target, string part, string type) => $"""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="http://www.microsugar.com/mxui" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="d:{target}">
              <{type} x:Name="{part}"/>
            </ControlTemplate>
            """;
        foreach (var (target, part) in new[] { ("DrawingNumericUpDown", "PART_TextBox"), ("DrawingDatePicker", "PART_TextBox"), ("DrawingTimePicker", "PART_TextBox"), ("DrawingComboBox", "PART_EditableTextBox") })
        {
            var valid = BuiltInCompilerMetadataContractTests.Compile(Template(target, part, "e:ForeignEditor"), discoveryContext: inputs.Context);
            Assert.AreEqual(0, valid.Code, valid.Errors);
            if (!referenceAssembly) inputs.AssertCompiles(valid.Generated, source);
            else
            {
                var generated = CSharpCompilation.Create("EditorConsumer", [CSharpSyntaxTree.ParseText(valid.Generated)],
                    references.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
                Assert.IsFalse(generated.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error), string.Join("\n", generated.GetDiagnostics()));
            }
            var wrong = BuiltInCompilerMetadataContractTests.Compile(Template(target, part, "d:DrawingTextBlock"), discoveryContext: inputs.Context);
            Assert.AreNotEqual(0, wrong.Code); StringAssert.Contains(wrong.Errors, "IDrawingTextEditorPart");
        }
        var conditional = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTheme xmlns="urn:mxui:drawing-theme" xmlns:d="http://www.microsugar.com/mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="d:DrawingComboBox">
              <Setter Property="IsEditable" Value="True"/>
              <Setter Property="Template"><ControlTemplate><d:DrawingPanel/></ControlTemplate></Setter>
            </ControlTheme>
            """, discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, conditional.Code); StringAssert.Contains(conditional.Errors, "PART_EditableTextBox");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FunctionalPresenterContractsAcceptIndependentSourceAndAssemblyTypes(bool referenceAssembly)
    {
        using var inputs = new Inputs();
        var source = Code.Replace("namespace Example {", """
            namespace Example {
              public class ForeignList : global::MicroSugar.Mxui.RenderSample.RenderSampleListPresenter { static ForeignList() { throw new System.Exception("metadata only"); } }
              public class ForeignMenu : global::MicroSugar.Mxui.RenderSample.RenderSampleMenuPresenter { static ForeignMenu() { throw new System.Exception("metadata only"); } }
              public class ForeignTabs : global::MicroSugar.Mxui.RenderSample.RenderSampleTabPresenter { static ForeignTabs() { throw new System.Exception("metadata only"); } }
              public class ForeignCalendar : global::MicroSugar.Mxui.RenderSample.RenderSampleCalendarPresenter { static ForeignCalendar() { throw new System.Exception("metadata only"); } }
              public class ForeignText : global::MicroSugar.Mxui.RenderSample.RenderSampleTextPresenter { static ForeignText() { throw new System.Exception("metadata only"); } }
              public class ForeignTree : global::MicroSugar.Mxui.RenderSample.RenderSampleTreePresenter { static ForeignTree() { throw new System.Exception("metadata only"); } }
                public class ForeignPagination : global::MicroSugar.Mxui.RenderSample.RenderSamplePaginationPresenter { static ForeignPagination() { throw new System.Exception("metadata only"); } }
                public class ForeignTable : global::MicroSugar.Mxui.RenderSample.RenderSampleDataGridPresenter { static ForeignTable() { throw new System.Exception("metadata only"); } }
            """, StringComparison.Ordinal);
        File.WriteAllText(inputs.Source, source);
        var references = inputs.References;
        if (referenceAssembly)
        {
            var compilation = CSharpCompilation.Create("ForeignPresenters", [CSharpSyntaxTree.ParseText(source)],
                references.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var dll = Path.Combine(inputs.Root, "ForeignPresenters.dll");
            using (var stream = File.Create(dll))
            { var emitted = compilation.Emit(stream); Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics)); }
            references = references.Append(dll).ToArray(); File.WriteAllLines(inputs.Context, references.Select(path => "R|" + path));
        }
        foreach (var (target, part, type, protocol) in new[]
        {
            ("DrawingListBox", "PART_ItemsPresenter", "ForeignList", "IDrawingListBoxPresenter"),
            ("DrawingMenu", "PART_ItemsPresenter", "ForeignMenu", "IDrawingMenuPresenter"),
            ("DrawingContextMenu", "PART_ItemsPresenter", "ForeignMenu", "IDrawingMenuPresenter"),
            ("DrawingTabControl", "PART_TabStrip", "ForeignTabs", "IDrawingTabStripPresenter"),
            ("DrawingCalendar", "PART_Days", "ForeignCalendar", "IDrawingCalendarPresenter"),
            ("DrawingTextBox", "PART_TextPresenter", "ForeignText", "IDrawingTextBoxPresenter"),
            ("DrawingTreeView", "PART_ItemsPresenter", "ForeignTree", "IDrawingTreeViewPresenter"),
            ("DrawingPagination", "PART_Pages", "ForeignPagination", "IDrawingPaginationPresenter"),
            ("DrawingDataGrid", "PART_DataGridPresenter", "ForeignTable", "IDrawingDataGridPresenter")
        })
        {
            string Template(string child) => $"""
                <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="http://www.microsugar.com/mxui" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="d:{target}">{child}</ControlTemplate>
                """;
            var valid = BuiltInCompilerMetadataContractTests.Compile(Template($"<e:{type} x:Name=\"{part}\"/>"), discoveryContext: inputs.Context);
            Assert.AreEqual(0, valid.Code, valid.Errors);
            if (!referenceAssembly) inputs.AssertCompiles(valid.Generated, source);
            else
            {
                var generated = CSharpCompilation.Create("PresenterConsumer", [CSharpSyntaxTree.ParseText(valid.Generated)],
                    references.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
                Assert.IsFalse(generated.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error), string.Join("\n", generated.GetDiagnostics()));
            }
            var wrong = BuiltInCompilerMetadataContractTests.Compile(Template($"<d:DrawingPanel x:Name=\"{part}\"/>"), discoveryContext: inputs.Context);
            if (target is "DrawingTreeView" or "DrawingPagination")
            {
                var legacyType = target == "DrawingTreeView" ? "DrawingListBox" : "DrawingStack";
                var legacy = BuiltInCompilerMetadataContractTests.Compile(Template($"<d:{legacyType} x:Name=\"{part}\"/>"), discoveryContext: inputs.Context);
                Assert.AreEqual(0, legacy.Code, legacy.Errors);
                if (!referenceAssembly) inputs.AssertCompiles(legacy.Generated, source);
            }
            Assert.AreNotEqual(0, wrong.Code); StringAssert.Contains(wrong.Errors, protocol);
            var missing = BuiltInCompilerMetadataContractTests.Compile(Template("<d:DrawingPanel/>"), discoveryContext: inputs.Context);
            if (target == "DrawingTextBox") { Assert.AreEqual(0, missing.Code, missing.Errors); }
            else { Assert.AreNotEqual(0, missing.Code); StringAssert.Contains(missing.Errors, part); }
        }
    }

    [TestMethod]
    public void StyleNativeOptInIsStaticallyDiscoveredForCssXamlObjectsAndSetters()
    {
        using var inputs = new Inputs(twoDimensionalOnly: true);
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingUserControl xmlns="http://www.microsugar.com/mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Example.Generated">
              <DrawingUserControl.Styles>
                <Style Selector="DrawingPanel.active">
                  <Setter Property="DrawingComposition.PreferNativeStyleAnimations" Value="True"/>
                  <Style.Animations><Animation Duration="0:0:1" FillMode="Both">
                    <KeyFrame Cue="0%"><Setter Property="Opacity" Value="1"/></KeyFrame>
                    <KeyFrame Cue="100%"><Setter Property="Opacity" Value="0.2"/></KeyFrame>
                  </Animation></Style.Animations>
                </Style>
              </DrawingUserControl.Styles>
              <DrawingPanel DrawingComposition.PreferNativeStyleAnimations="True" IsHitTestVisible="False"/>
            </DrawingUserControl>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, xaml.Code, xaml.Errors); inputs.AssertCompiles(xaml.Generated);
        StringAssert.Contains(xaml.Generated, "DrawingComposition.PreferNativeStyleAnimationsProperty");
        var css = BuiltInCompilerMetadataContractTests.Compile("""
            @keyframes fade { from { opacity: 1; } to { opacity: 0.2; } }
            DrawingPanel.active { DrawingComposition.PreferNativeStyleAnimations: true; animation: fade 1s linear both; }
            """, extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, css.Code, css.Errors); inputs.AssertCompiles(css.Generated);
        StringAssert.Contains(css.Generated, "DrawingComposition.PreferNativeStyleAnimationsProperty");
        StringAssert.Contains(css.Generated, "DrawingCssKeyframeTrack.Create");
    }
    [TestMethod]
    public void ShapeGeometryXamlAndCssAreDiscoveredWithoutSymbolFiles()
    {
        using var inputs = new Inputs(twoDimensionalOnly: true);
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingPanel xmlns="http://www.microsugar.com/mxui">
              <DrawingPathShape Data="F0 M0 0L10 0L0 10Z" Fill="Blue" Stretch="Uniform" StrokeLineCap="Round"/>
              <DrawingPolygon Points="0,0 10,0 0,10" FillRule="EvenOdd" StrokeDashArray="2,1"/>
              <DrawingRectangle RadiusX="4" RadiusY="2" Clip="F0 M0 0H10V10H0Z"/>
            </DrawingPanel>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, xaml.Code, xaml.Errors); inputs.AssertCompiles(xaml.Generated);
        StringAssert.Contains(xaml.Generated, "DrawingGeometry.Parse"); StringAssert.Contains(xaml.Generated, "DrawingPoints.Parse");
        var css = BuiltInCompilerMetadataContractTests.Compile("""
            DrawingPathShape { data: geometry("M0 0 H10 V10 Z"); stroke: Blue; stroke-thickness: 2; clip: geometry("M0 0 H8 V8 Z"); }
            DrawingPolygon { points: points("0,0 10,0 0,10"); fill-rule: fill-rule(EvenOdd); stroke-dash-array: dash-array("2,1"); }
            """, extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, css.Code, css.Errors); inputs.AssertCompiles(css.Generated);
        StringAssert.Contains(css.Generated, "DrawingPathShape.DataProperty"); StringAssert.Contains(css.Generated, "DrawingPolyline.PointsProperty");
        StringAssert.Contains(css.Generated, "DrawingGeometry.Parse(\"M0 0 H10 V10 Z\")");
        StringAssert.Contains(css.Generated, "DrawingPoints.Parse(\"0,0 10,0 0,10\")");
        StringAssert.Contains(css.Generated, "DrawingDashArray.Parse(\"2,1\")");
        StringAssert.Contains(css.Generated, "DrawingElement.ClipProperty");
    }
    [TestMethod]
    [DataRow("Bold", "FontWeight.Bold")]
    [DataRow("{x:Null}", "WeightProperty, null")]
    public void NullableAttachedFontWeightCompiles(string value, string expected)
    {
        using var inputs = new Inputs(twoDimensionalOnly: true);
        var source = Code + Environment.NewLine + """
            namespace Assists {
                using MicroSugar.Mxui.Typography;
                public static class TypographyOptions {
                    public static readonly BindableProperty<DrawingElement, FontWeight?> WeightProperty =
                        BindableProperty<DrawingElement, FontWeight?>.CreateAttached(typeof(TypographyOptions), "Weight", null);
                    public static FontWeight? GetWeight(DrawingElement element) => element.GetValue(WeightProperty);
                    public static void SetWeight(DrawingElement element, FontWeight? value) => element.SetValue(WeightProperty, value);
                }
            }
            """;
        File.WriteAllText(inputs.Source, source);
        var xaml = BuiltInCompilerMetadataContractTests.Compile($"""
            <DrawingButton xmlns="urn:mxui:drawing" xmlns:a="using:Assists" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                a:TypographyOptions.Weight="{value}"/>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        StringAssert.Contains(xaml.Generated, "global::Assists.TypographyOptions.WeightProperty");
        StringAssert.Contains(xaml.Generated, expected);
        inputs.AssertCompiles(xaml.Generated, source);
    }

    [TestMethod]
    public void DistinctDeclaringTypesCompileStaticDescriptorsForTheSameAttachedName()
    {
        using var inputs = new Inputs(twoDimensionalOnly: true);
        const string helpers = """
            namespace AssistsA {
                public static class Foo {
                    public static readonly BindableProperty<DrawingElement, int> ValueProperty =
                        BindableProperty<DrawingElement, int>.CreateAttached(typeof(Foo), "Value", 0);
                    public static int GetValue(DrawingElement element) => element.GetValue(ValueProperty);
                    public static void SetValue(DrawingElement element, int value) => element.SetValue(ValueProperty, value);
                }
            }
            namespace AssistsB {
                public static class Bar {
                    public static readonly BindableProperty<DrawingElement, int> ValueProperty =
                        BindableProperty<DrawingElement, int>.CreateAttached(typeof(Bar), "Value", 0);
                    public static int GetValue(DrawingElement element) => element.GetValue(ValueProperty);
                    public static void SetValue(DrawingElement element, int value) => element.SetValue(ValueProperty, value);
                }
            }
            """;
        var source = Code + Environment.NewLine + helpers;
        File.WriteAllText(inputs.Source, source);

        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingButton xmlns="urn:mxui:drawing" xmlns:a="using:AssistsA" xmlns:b="using:AssistsB"
                a:Foo.Value="12" b:Bar.Value="34"/>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        inputs.AssertCompiles(xaml.Generated, source);
        StringAssert.Contains(xaml.Generated, "global::AssistsA.Foo.ValueProperty");
        StringAssert.Contains(xaml.Generated, "global::AssistsB.Bar.ValueProperty");

        var css = BuiltInCompilerMetadataContractTests.Compile("""
            DrawingButton { Foo.Value: 56; Bar.Value: 78; }
            """, extension: ".mxcss", discoveryContext: inputs.Context);
        Assert.AreEqual(0, css.Code, css.Errors);
        inputs.AssertCompiles(css.Generated, source);
        StringAssert.Contains(css.Generated, "global::AssistsA.Foo.ValueProperty");
        StringAssert.Contains(css.Generated, "global::AssistsB.Bar.ValueProperty");
    }

    [TestMethod]
    public void ConditionalClassesUseTypedBindingsAndCompileInBothTemplateKinds()
    {
        using var inputs = new Inputs(twoDimensionalOnly: true);
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingContentControl xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model"
                Classes="active" Classes.active="{Binding Active}" Classes.nonempty="{Binding Caption, Converter=e:Converters.NonEmpty}"
                StyleClass.Prefix="state-" StyleClass.Value="{Binding Caption}">
              <DrawingContentControl.ContentTemplate>
                <DataTemplate x:DataType="e:Model"><DrawingTextBlock Classes.running="{Binding Active}" Text="{Binding Caption}"/></DataTemplate>
              </DrawingContentControl.ContentTemplate>
            </DrawingContentControl>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        inputs.AssertCompiles(xaml.Generated);
        StringAssert.Contains(xaml.Generated, "StyleClass.ConditionProperty(\"active\")");
        StringAssert.Contains(xaml.Generated, "StyleClass.ValueProperty");
        StringAssert.Contains(xaml.Generated, "CanRebindDataContext = true");
        var template = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                x:DataType="e:Model" TargetType="DrawingContentControl">
              <d:DrawingPanel Classes.running="{Binding Active}"/>
            </ControlTemplate>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, template.Code, template.Errors);
        inputs.AssertCompiles(template.Generated);
        StringAssert.Contains(template.Generated, "context.BindDataContext");
    }

    [TestMethod]
    [DataRow("Classes.0invalid=\"{Binding Active}\"", true, "Invalid CSS class name")]
    [DataRow("Classes.running=\"{Binding Caption}\"", true, "requires a converter")]
    [DataRow("Classes.running=\"{Binding Active}\"", false, "requires x:DataType")]
    public void ConditionalClassInvalidDeclarationsReportSourceLocations(string attribute, bool typed, string message)
    {
        using var inputs = new Inputs(twoDimensionalOnly: true);
        var data = typed ? "x:DataType=\"e:Model\"" : "";
        var xaml = BuiltInCompilerMetadataContractTests.Compile($"""
            <DrawingButton xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" {data}
                {attribute}/>
            """, discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, xaml.Code);
        StringAssert.Contains(xaml.Errors, message);
        StringAssert.Contains(xaml.Errors, "(2,");
    }

    [TestMethod]
    public void ReusedDiscoveryDoesNotLeakDocumentSpecificSymbols()
    {
        using var inputs = new Inputs();
        var discovery = MxuiTypeDiscovery.FromContext(inputs.Context);
        var first = System.Xml.Linq.XDocument.Parse("""
            <DrawingScene xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingButton x:DataType="e:Model" Content="{Binding Caption}" Background="{x:Static e:Values.Accent}"/>
            </DrawingScene>
            """);
        var second = System.Xml.Linq.XDocument.Parse("""
            <DrawingScene xmlns="http://www.microsugar.com/mxui"><DrawingTextBlock Text="Plain"/></DrawingScene>
            """);
        // Discovery deliberately rewrites binding/static expressions in the supplied document.
        // Each normal compilation parses a fresh document, even when the catalog is shared.
        var original = first.ToString();
        var before = discovery.Discover(first);
        var retained = before.ToJsonString();
        var reused = discovery.Discover(second);
        var fresh = MxuiTypeDiscovery.FromContext(inputs.Context).Discover(second);
        Assert.IsTrue(System.Text.Json.Nodes.JsonNode.DeepEquals(fresh, reused), "Bindings, static members and markup scopes must remain document-local.");
        Assert.AreEqual(retained, before.ToJsonString(), "A later discovery must not mutate a prior result.");
        Assert.IsTrue(System.Text.Json.Nodes.JsonNode.DeepEquals(before, discovery.Discover(System.Xml.Linq.XDocument.Parse(original))), "A fresh parse of the same source must have the same contextual symbols.");
        before.Clear();
        Assert.IsTrue(System.Text.Json.Nodes.JsonNode.DeepEquals(fresh, discovery.Discover(second)), "Caller edits to an earlier result must not alter the cached base catalogue.");
    }

    [TestMethod]
    public void DataGridColumnsCompileTypedReadWriteAndInlineCellTemplatesWithoutSymbols()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingDataGrid SelectionUnit="Cell">
                <DrawingDataGrid.Columns>
                  <DrawingDataGridTextColumn x:DataType="e:Model" Header="Name" Width="2*" CanUserReorder="False" Binding="{Binding Caption}"/>
                  <DrawingDataGridTextColumn x:DataType="e:Model" Header="Count" Binding="{Binding Count, Mode=TwoWay}" StringFormat="{}{0:F2}" HorizontalContentAlignment="Right"/>
                  <DrawingDataGridTextColumn x:DataType="e:Model" Header="Readonly" Binding="{Binding ReadOnly, Mode=OneWay}"/>
                  <DrawingDataGridTemplateColumn Header="Template">
                    <DrawingDataGridTemplateColumn.CellTemplate>
                      <DataTemplate x:DataType="e:Model"><DrawingTextBlock Text="{Binding Caption}"/></DataTemplate>
                    </DrawingDataGridTemplateColumn.CellTemplate>
                  </DrawingDataGridTemplateColumn>
                </DrawingDataGrid.Columns>
              </DrawingDataGrid>
            </DrawingScene>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
        StringAssert.Contains(result.Generated, "DrawingDataGridValueAccessor<global::Example.Model, object?>");
        StringAssert.Contains(result.Generated, "DrawingDataGridValueParsers.Int32");
        StringAssert.Contains(result.Generated, ".Caption = (string)value!");
        StringAssert.Contains(result.Generated, ".CellTemplate = global::");
        StringAssert.Contains(result.Generated, ".CanUserReorder = false;");
        Assert.IsFalse(result.Generated.Contains("GetProperty(", StringComparison.Ordinal));
    }
    [TestMethod]
    public void DataGridColumnTwoWayRejectsReadonlyMembersAtBuildTime()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingDataGrid xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingDataGrid.Columns><DrawingDataGridTextColumn x:DataType="e:Model" Binding="{Binding ReadOnly, Mode=TwoWay}"/></DrawingDataGrid.Columns>
            </DrawingDataGrid>
            """, discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code); StringAssert.Contains(result.Errors, "public setter");
    }
    [TestMethod]
    public void DataGridNestedRowPathsAndResourceCellTemplatesCompileWithinDataTemplates()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingContentControl xmlns="http://www.microsugar.com/mxui" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingContentControl.ContentTemplate><DataTemplate x:DataType="e:Model">
                <DrawingDataGrid>
                  <DrawingDataGrid.Resources><DataTemplate x:Key="caption" x:DataType="e:Model"><DrawingTextBlock Text="{Binding Caption}"/></DataTemplate></DrawingDataGrid.Resources>
                  <DrawingDataGrid.Columns>
                    <DrawingDataGridTextColumn Binding="{Binding Child.Caption}"/>
                    <DrawingDataGridTemplateColumn CellTemplate="{StaticResource caption}"/>
                  </DrawingDataGrid.Columns>
                </DrawingDataGrid>
              </DataTemplate></DrawingContentControl.ContentTemplate>
            </DrawingContentControl>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
        StringAssert.Contains(result.Generated, "DrawingDataGridBindingPathSegment[]"); StringAssert.Contains(result.Generated, "TryFindResource(\"caption\"");
    }
    [TestMethod]
    public void DiscoveredMediaTypesKeepGradientSyntaxInStandaloneResourceDictionaries()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:d="urn:mxui:drawing"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:m="using:MicroSugar.Mxui.Media">
              <m:LinearGradientBrush x:Key="{x:Type d:DrawingBorder}" StartPoint="0,0" EndPoint="1,1">
                <m:GradientStop Offset="0" Color="#1677FF" />
                <m:GradientStop Offset="1" Color="#722ED1" />
              </m:LinearGradientBrush>
            </ResourceDictionary>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
        StringAssert.Contains(result.Generated, "new global::MicroSugar.Mxui.Media.LinearGradientBrush(");
        StringAssert.Contains(result.Generated, "typeof(global::MicroSugar.Mxui.DrawControls.DrawingBorder)");
    }

    [TestMethod]
    public void PropertySelectorsConditionalTemplatesAndTwoWayCompileAndRunWithoutSymbols()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:d="using:MicroSugar.Mxui.DrawControls"
                xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <ControlTheme x:Key="toggle.normal" TargetType="{x:Type d:DrawingToggleButton}">
                <Setter Property="Background" Value="Blue"/>
              </ControlTheme>
              <ControlTheme x:Key="toggle.expanded" TargetType="{x:Type d:DrawingToggleButton}">
                <Setter Property="Background" Value="Red"/>
              </ControlTheme>
              <ControlTheme x:Key="{x:Type e:Expander}" TargetType="{x:Type e:Expander}">
                <Setter Property="Template"><ControlTemplate><d:DrawingBorder Name="PART_default"/></ControlTemplate></Setter>
                <Style Selector="^[ExpandDirection=Left]">
                  <Setter Property="Template">
                    <ControlTemplate>
                      <d:DrawingBorder Background="{TemplateBinding Background}">
                        <d:DrawingGrid ColumnDefinitions="*,Auto">
                          <d:DrawingToggleButton Name="PART_toggle" DrawingGrid.Column="1"
                              IsChecked="{TemplateBinding IsExpanded, Mode=TwoWay}" Theme="{StaticResource toggle.normal}"/>
                          <d:DrawingContentPresenter Name="PART_ContentPresenter" Content="{TemplateBinding Content}"
                              ContentTemplate="{TemplateBinding ContentTemplate}" IsVisible="{TemplateBinding IsExpanded}"/>
                        </d:DrawingGrid>
                      </d:DrawingBorder>
                    </ControlTemplate>
                  </Setter>
                  <Style Selector="^:expanded /template/ d|DrawingToggleButton#PART_toggle">
                    <Setter Property="Theme" Value="{StaticResource toggle.expanded}"/>
                  </Style>
                </Style>
              </ControlTheme>
            </ResourceDictionary>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
        StringAssert.Contains(result.Generated, "PropertyEquals(global::Example.Expander.ExpandDirectionProperty");
        StringAssert.Contains(result.Generated, "BindingMode.TwoWay");
        Assert.IsFalse(result.Generated.Contains("global::System.Reflection.", StringComparison.Ordinal));
        Assert.IsFalse(result.Generated.Contains("GetProperty(", StringComparison.Ordinal));
        Assert.IsFalse(result.Generated.Contains("GetField(", StringComparison.Ordinal));
        var compilation = CSharpCompilation.Create("TemplateCompatibility" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(Code), CSharpSyntaxTree.ParseText(result.Generated)],
            inputs.References.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream();
        var emitted = compilation.Emit(bytes); Assert.IsTrue(emitted.Success, string.Join("\n", emitted.Diagnostics));
        // Reflection is only the test harness for executing a newly emitted assembly, never generated framework code.
        var assembly = System.Reflection.Assembly.Load(bytes.ToArray());
        var factory = assembly.GetTypes().Single(type => type.FullName == "Example.Generated");
        var resources = (DrawingResourceDictionary)factory.GetMethod("Create")!.Invoke(null, null)!;
        var type = assembly.GetType("Example.Expander")!;
        using var control = (DrawingContentControl)Activator.CreateInstance(type)!;
        using var scene = new DrawingScene(null); scene.Resources.MergedDictionaries.Add(resources); scene.Children.Add(control);
        var original = control.TemplateRoot!;
        var direction = (MicroSugar.Mxui.Data.BindableProperty)type.GetField("ExpandDirectionProperty")!.GetValue(null)!;
        var expanded = (MicroSugar.Mxui.Data.BindableProperty)type.GetField("IsExpandedProperty")!.GetValue(null)!;
        control.SetValue(direction, Enum.Parse(assembly.GetType("Example.ExpandDirection")!, "Left"));
        Assert.IsTrue(original.IsDisposed);
        var toggle = control.TemplateNameScope!.Get<DrawingToggleButton>("PART_toggle");
        Assert.AreEqual(Brushes.Blue, toggle.Background); Assert.AreEqual(false, toggle.IsChecked);
        toggle.IsChecked = true;
        Assert.AreEqual(true, control.GetValue(expanded)); Assert.AreEqual(Brushes.Red, toggle.Background);
        control.SetValue(expanded, false);
        Assert.AreEqual(false, toggle.IsChecked); Assert.AreEqual(Brushes.Blue, toggle.Background);
        var conditional = control.TemplateRoot!;
        control.SetValue(direction, Enum.Parse(assembly.GetType("Example.ExpandDirection")!, "Right"));
        Assert.IsTrue(conditional.IsDisposed); Assert.IsTrue(toggle.IsDisposed);
        Assert.IsNotNull(control.TemplateNameScope!.Find("PART_default"));
    }

    [TestMethod]
    public void XamlStyleThemeDiscoversAttachedPropertiesStaticSourcesAndMultiplePresenters()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTheme xmlns="urn:mxui:drawing-theme" xmlns:d="using:MicroSugar.Mxui.DrawControls"
                xmlns:e="using:Example" xmlns:m="using:MicroSugar.Mxui.Media"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="{x:Type d:DrawingButton}">
              <ControlTheme.Resources>
                <ResourceDictionary><m:SolidColorBrush x:Key="{x:Static e:Palette.SurfaceKey}" Color="Red" /></ResourceDictionary>
              </ControlTheme.Resources>
              <Setter Property="Background" Value="{DynamicResource {x:Static e:Palette.SurfaceKey}}" />
              <Setter Property="Template">
                <ControlTemplate>
                  <d:DrawingGrid ColumnDefinitions="Auto,*,Auto">
                    <d:DrawingContentPresenter Content="left" d:DrawingGrid.Column="0" />
                    <d:DrawingContentPresenter Name="PART_Center" Content="{TemplateBinding Content}"
                        Foreground="{TemplateBinding Foreground}" d:DrawingGrid.Column="1" />
                    <d:DrawingContentPresenter Content="right" d:DrawingGrid.Column="2" />
                  </d:DrawingGrid>
                </ControlTemplate>
              </Setter>
              <Style Selector="^.primary">
                <Setter Property="e:ButtonAssists.HoverBrush" Value="{Binding Path=Accent, Source={x:Static e:Palette.Current}}" />
                <Style Selector="^:disabled">
                  <Style Selector="^ /template/ DrawingContentPresenter#PART_Center">
                    <Setter Property="Foreground" Value="{TemplateBinding e:ButtonAssists.HoverBrush}" />
                    <Setter Property="Background" Value="{Binding Background, RelativeSource={RelativeSource TemplatedParent}}" />
                  </Style>
                </Style>
              </Style>
            </ControlTheme>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, ".TemplateOf(");
        StringAssert.Contains(result.Generated, "DrawingStyleBinding.Template(global::Example.ButtonAssists.HoverBrushProperty, new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueOptions(false, null, false, null))");
        StringAssert.Contains(result.Generated, "((global::Example.Model)source).Accent");
        StringAssert.Contains(result.Generated, "(object)global::Example.Palette.Current");
        StringAssert.Contains(result.Generated, "DrawingGrid.ColumnProperty");
        Assert.IsFalse(result.Generated.Contains("global::System.Reflection.", StringComparison.Ordinal));
        Assert.IsFalse(result.Generated.Contains("GetProperty(", StringComparison.Ordinal));
        Assert.IsFalse(result.Generated.Contains("GetField(", StringComparison.Ordinal));
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void NewTemplateTargetResolvesUsingAndXTypeFromReferencedAssemblies()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="using:MicroSugar.Mxui.DrawControls"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="{x:Type d:DrawingListBoxItem}">
              <d:DrawingContentPresenter />
            </ControlTemplate>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void SourceControlAndInheritedFieldsNeedNoSymbols()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Badge xmlns="using:Example" xmlns:d="using:MicroSugar.Mxui.DrawControls" Accent="{x:Null}" Margin="4">
              <d:DrawingTextBlock Text="discovered"/>
            </Badge>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Example.Badge.AccentProperty, null");
        StringAssert.Contains(result.Generated, "DrawingElement.MarginProperty");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void DataTypeDiscoversReferencePathsConvertersResourcesAndNullableWriteback()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model">
              <DrawingScene.Resources><Brush x:Key="fallback">Red</Brush></DrawingScene.Resources>
              <DrawingTextBlock Foreground="{Binding Accent, Mode=TwoWay, Converter=e:Converters.Identity, ConverterParameter={x:Null}, FallbackValue={StaticResource fallback}, TargetNullValue={x:Null}}"
                FontFamily="{Binding Family}" Margin="{Binding Insets}" MaxLines="{Binding Lines, Mode=TwoWay}"/>
              <DrawingImageView Source="{Binding Child.Icon, Converter=e:Converters.Image, TargetNullValue={x:Null}}"/>
            </DrawingScene>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "MicroSugar.Mxui.Media.Brush");
        StringAssert.Contains(result.Generated, "MicroSugar.Mxui.ImageSource");
        StringAssert.Contains(result.Generated, "IdentityBack");
        StringAssert.Contains(result.Generated, ".Accent = (global::MicroSugar.Mxui.Media.Brush)value!");
        StringAssert.Contains(result.Generated, ".Lines = (int?)value!");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void SamePathInDifferentDataTypeScopesGetsSeparateTypedContracts()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingTextBlock x:DataType="e:Model" Text="{Binding Caption}"/>
              <DrawingTextBlock x:DataType="e:Other" Text="{Binding Path=Caption}"/>
            </DrawingScene>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Example.Model");
        StringAssert.Contains(result.Generated, "Example.Other");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void NonNullableConverterInputsAndPropertyElementBindingsCompile()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model" x:Name="caption" Classes="primary compact primary" HorizontalAlignment="Center">
              <DrawingTextBlock.MaxLines>{Binding Count, Mode=TwoWay, Converter=e:Converters.Number}</DrawingTextBlock.MaxLines>
            </DrawingTextBlock>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "int input = (int)value");
        StringAssert.Contains(result.Generated, "StyleClasses.Add");
        StringAssert.Contains(result.Generated, "StyleIdProperty");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void SourceXmlnsDefinitionsAreDiscovered()
    {
        using var inputs = new Inputs();
        File.WriteAllText(inputs.Source, Code.Replace("namespace Example {", "[assembly: MicroSugar.Mxui.Markup.XmlnsDefinition(\"urn:example\", \"Example\")]\nnamespace Example {", StringComparison.Ordinal));
        var result = BuiltInCompilerMetadataContractTests.Compile("<Badge xmlns=\"urn:example\" Accent=\"{x:Null}\"/>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void ProjectDefinesAndGeneratedPageBaseAreUsedDuringDiscovery()
    {
        using var inputs = new Inputs();
        File.AppendAllText(inputs.Source, "\n#if MXUI_FEATURE\nnamespace Example { public class Conditional : MicroSugar.Mxui.DrawControls.DrawingPanel {} public partial class Page {} }\n#endif\n");
        var page = Path.Combine(inputs.Root, "Page.mxaml");
        File.WriteAllText(page, "<DrawingUserControl xmlns=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" x:Class=\"Example.Page\"/>");
        File.AppendAllLines(inputs.Context, ["D|MXUI_FEATURE", "X|" + page]);
        var discovered = MxuiTypeDiscovery.FromContext(inputs.Context).Discover();
        Assert.IsNotNull(discovered["objects"]?["{using:Example}Conditional"]);
        Assert.IsNotNull(discovered["objects"]?["{using:Example}Page"]);
    }

    [TestMethod]
    public void GridCollectionsAndNonvisualDefinitionPathsAreDiscovered()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingGrid xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model" ColumnDefinitions="{Binding Columns}">
              <DrawingGrid.RowDefinitions><RowDefinition Height="{Binding TrackHeight}"/></DrawingGrid.RowDefinitions>
            </DrawingGrid>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingGrid.ColumnDefinitionsProperty");
        StringAssert.Contains(result.Generated, "BindDefinition(");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void GridDefinitionCollectionsCanBeSharedResourcesAndTemplateInputs()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingGrid xmlns="urn:mxui:drawing" xmlns:c="using:MicroSugar.Mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" RowDefinitions="{DynamicResource rows}">
              <DrawingGrid.Resources><c:RowDefinitionCollection x:Key="rows"><c:RowDefinition Height="30"/><c:RowDefinition Height="*"/></c:RowDefinitionCollection></DrawingGrid.Resources>
              <DrawingGrid.ColumnDefinitions><c:ColumnDefinitionCollection><c:ColumnDefinition Width="80"/><c:ColumnDefinition Width="*"/></c:ColumnDefinitionCollection></DrawingGrid.ColumnDefinitions>
            </DrawingGrid>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
        var template = BuiltInCompilerMetadataContractTests.Compile("""
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model" TargetType="DrawingContentControl">
              <d:DrawingGrid ColumnDefinitions="{Binding Columns}"><d:DrawingGrid.RowDefinitions><d:RowDefinition Height="{Binding TrackHeight}"/></d:DrawingGrid.RowDefinitions></d:DrawingGrid>
            </ControlTemplate>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, template.Code, template.Errors); inputs.AssertCompiles(template.Generated);
    }

    [TestMethod]
    public void NativeGridUsesInlineCollectionsAndDiscoveredStaticCollections()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <Window xmlns="using:MicroSugar.Mxui" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Grid>
                <Grid.ColumnDefinitions>{x:Static e:Values.Columns}</Grid.ColumnDefinitions>
                <Grid.RowDefinitions><RowDefinitionCollection><RowDefinition Height="32"/></RowDefinitionCollection></Grid.RowDefinitions>
                <Button Content="native" Grid.Column="1"/>
              </Grid>
            </Window>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors); inputs.AssertCompiles(result.Generated);
    }
    [TestMethod]
    public void StandaloneGridCollectionResourcesAndStyleSettersCompile()
    {
        using var inputs = new Inputs();
        var resources = BuiltInCompilerMetadataContractTests.Compile("""
            <ResourceDictionary xmlns="urn:mxui:drawing-resources" xmlns:c="using:MicroSugar.Mxui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <c:RowDefinitionCollection x:Key="rows"><c:RowDefinition Height="Auto"/><c:RowDefinition Height="*"/></c:RowDefinitionCollection>
            </ResourceDictionary>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, resources.Code, resources.Errors); inputs.AssertCompiles(resources.Generated);
        var styles = BuiltInCompilerMetadataContractTests.Compile("""
            <Styles xmlns="urn:mxui:application"><Style Selector="DrawingGrid">
              <Setter Property="ColumnDefinitions" Value="{DynamicResource columns}"/>
            </Style></Styles>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, styles.Code, styles.Errors); inputs.AssertCompiles(styles.Generated);
    }
    [TestMethod]
    [DataRow("{Binding Columns, Mode=TwoWay}")]
    [DataRow("{Binding Columns, Mode=OneWayToSource}")]
    public void GridCollectionWritebackModesFailAtBuildTime(string expression)
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile($"<DrawingGrid xmlns=\"urn:mxui:drawing\" xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" x:DataType=\"e:Model\" ColumnDefinitions=\"{expression}\"/>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
    }
    [TestMethod]
    public void LegacyObjectPropertyRestrictionsDoNotReceiveImplicitStyleId()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Name="root"/>
            """, extensions: """
            {"objects":{"DrawingPanel":{"type":"global::MicroSugar.Mxui.DrawControls.DrawingPanel","content":"Children","properties":["Width"]}}}
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        Assert.IsFalse(result.Generated.Contains("StyleIdProperty", StringComparison.Ordinal));
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ExplicitAndImportedAliasesRemainCompatibleWithDiscovery(bool imported)
    {
        using var inputs = new Inputs();
        const string symbols = """
            {"staticMembers":{"Legacy.Accent":{"type":"global::Example.Values","member":"Accent","kind":"Brush"}},
             "bindingConverters":{"LegacyNumber":{"type":"global::Example.Converters","method":"Number","from":"Integer","to":"Integer","inputNullable":false}}}
            """;
        string[]? indexes = null;
        if (imported)
        {
            var source = Path.Combine(inputs.Root, "Symbols.json");
            var index = Path.Combine(inputs.Root, "Compat.mxuimetadata.json");
            File.WriteAllText(source, symbols);
            MxuiCompilerMetadata.Export("Compat", index, [source]);
            indexes = [index];
        }
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model"
                Foreground="{x:Static Legacy.Accent}" MaxLines="{Binding Count, Converter=LegacyNumber}"/>
            """, extensions: imported ? null : symbols, metadataIndexes: indexes, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ExplicitAndImportedBindableAliasesKeepNamedAndRelativeBindingContracts(bool imported)
    {
        using var inputs = new Inputs();
        const string symbols = """
            {"properties":{
              "content":{"field":"global::MicroSugar.Mxui.DrawControls.DrawingButton.ContentProperty","kind":"String","nullable":true},
              "width":{"field":"global::MicroSugar.Mxui.DrawControls.DrawingElement.WidthProperty","kind":"Double"}},
             "objects":{
              "DrawingButton":{"type":"global::MicroSugar.Mxui.DrawControls.DrawingButton","content":"None","properties":["content","width"]},
              "DrawingPanel":{"type":"global::MicroSugar.Mxui.DrawControls.DrawingPanel","content":"Children","properties":["width"]}}}
            """;
        string[]? indexes = null;
        if (imported)
        {
            var source = Path.Combine(inputs.Root, "Symbols.json");
            var index = Path.Combine(inputs.Root, "Compat.mxuimetadata.json");
            File.WriteAllText(source, symbols);
            MxuiCompilerMetadata.Export("Compat", index, [source]);
            indexes = [index];
        }
        foreach (var xaml in new[]
        {
            """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Name="root" width="124">
              <DrawingButton x:Name="source" content="Hello"/>
              <DrawingButton width="{Binding content, ElementName=source, Converter=e:Converters.Length}"/>
              <DrawingButton content="Self" width="{Binding content, RelativeSource=Self, Converter=e:Converters.Length}"/>
              <DrawingButton width="{Binding width, RelativeSource=Ancestor, AncestorType=DrawingPanel}"/>
              <DrawingTextBlock Width="{Binding Width, ElementName=root}"/>
            </DrawingPanel>
            """,
            """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing" xmlns:e="using:Example" TargetType="d:DrawingButton">
              <d:DrawingButton width="{Binding content, RelativeSource=TemplatedParent, Converter=e:Converters.Length}"/>
            </ControlTemplate>
            """
        })
        {
            var result = BuiltInCompilerMetadataContractTests.Compile(xaml, extensions: imported ? null : symbols,
                metadataIndexes: indexes, discoveryContext: inputs.Context);
            Assert.AreEqual(0, result.Code, result.Errors);
            StringAssert.Contains(result.Generated, "ContentProperty");
            StringAssert.Contains(result.Generated, "Example.Converters.Length");
            inputs.AssertCompiles(result.Generated);
        }
    }

    [TestMethod]
    public void LocalNamespaceAliasesDoNotOverwriteConvertersOrStaticMembers()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:e="using:Example" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:DataType="e:Model">
              <DrawingTextBlock MaxLines="{Binding Count, Converter=e:Converters.Number}" Foreground="{x:Static e:Values.Accent}"/>
              <DrawingTextBlock xmlns:e="using:OtherExample" MaxLines="{Binding Count, Converter=e:Converters.Number}" Foreground="{x:Static e:Values.Accent}"/>
            </DrawingScene>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "Example.Converters.Number");
        StringAssert.Contains(result.Generated, "OtherExample.Converters.Number");
        StringAssert.Contains(result.Generated, "Example.Values.Accent");
        StringAssert.Contains(result.Generated, "OtherExample.Values.Accent");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void TypedResourcesAreSharedByObjectBindingsAndStyles()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:m="using:MicroSugar.Mxui" xmlns:t="using:MicroSugar.Mxui.Typography" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingScene.Resources>
                <m:Thickness x:Key="space">4</m:Thickness>
                <t:FontWeight x:Key="weight">bold</t:FontWeight>
                <m:HorizontalAlignment x:Key="align">Center</m:HorizontalAlignment>
              </DrawingScene.Resources>
              <DrawingTextBlock Margin="{StaticResource space}" FontWeight="{DynamicResource weight}" HorizontalAlignment="{StaticResource align}"/>
            </DrawingScene>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    public void StaticBrushIsDiscoveredWithoutAnAliasTable()
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing" xmlns:e="using:Example" Foreground="{x:Static e:Values.Accent}"/>
            """, discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "global::Example.Values.Accent");
        inputs.AssertCompiles(result.Generated);
    }

    [TestMethod]
    [DataRow("{Binding Missing}")]
    [DataRow("{Binding ReadOnly, Mode=TwoWay}")]
    [DataRow("{Binding Accent, Converter=e:Converters.Missing}")]
    public void InvalidDiscoveredMembersFailBeforeGeneratedCode(string expression)
    {
        using var inputs = new Inputs();
        var result = BuiltInCompilerMetadataContractTests.Compile($"<DrawingTextBlock xmlns=\"urn:mxui:drawing\" xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" x:DataType=\"e:Model\" Text=\"{expression}\"/>", discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
    }

    [TestMethod]
    public void UnresolvedBindingTypeReportsTheMissingReference()
    {
        using var inputs = new Inputs();
        // Dropping the assembly that declares MicroSugar.Mxui.Media.Brush reproduces a reference lost
        // from the discovery context: the model member degrades to an unresolved type. That must read as
        // a missing reference, not as an unsupported binding path (the XAML below is correct).
        File.WriteAllLines(inputs.Context, inputs.References.Where(path => path != typeof(Brush).Assembly.Location)
            .Select(path => "R|" + path).Append("S|" + inputs.Source));
        var result = BuiltInCompilerMetadataContractTests.Compile(
            "<DrawingTextBlock xmlns=\"urn:mxui:drawing\" xmlns:e=\"using:Example\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" x:DataType=\"e:Model\" Text=\"{Binding Caption}\" Foreground=\"{Binding Accent}\"/>",
            discoveryContext: inputs.Context);
        Assert.AreNotEqual(0, result.Code);
        StringAssert.Contains(result.Errors, "has the unresolved type 'Brush'");
        StringAssert.Contains(result.Errors, "missing from the compiler reference list");
    }

    [TestMethod]
    public void ReferenceAssemblyDiscoveryDoesNotExecuteUserInitializers()
    {
        using var inputs = new Inputs();
        var compilation = CSharpCompilation.Create("MetadataLibrary", [CSharpSyntaxTree.ParseText(Code.Replace("public class Badge : DrawingPanel {", "public class Badge : DrawingPanel { static Badge() { throw new System.Exception(\"must not execute\"); }", StringComparison.Ordinal))],
            inputs.References.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var dll = Path.Combine(inputs.Root, "MetadataLibrary.dll");
        using (var stream = File.Create(dll)) Assert.IsTrue(compilation.Emit(stream).Success);
        File.WriteAllLines(inputs.Context, inputs.References.Select(path => "R|" + path).Append("R|" + dll));
        var result = BuiltInCompilerMetadataContractTests.Compile("<Badge xmlns=\"using:Example\" Accent=\"{x:Null}\"/>", discoveryContext: inputs.Context);
        Assert.AreEqual(0, result.Code, result.Errors);
    }

    [TestMethod]
    public void GeneratedSampleReferenceBindingUpdatesWithoutManualSymbols()
    {
        TestAppContext.EnsureInitialized();
        using var window = new RenderSampleWindow();
        var stack = (DrawingStack)window.DiscoveredBindingScene.Children.Single();
        var text = stack.Children.OfType<DrawingTextBlock>().Single();
        Assert.AreSame(window.BindingExample.Accent, text.Foreground);
        window.BindingExample.ToggleAccent();
        Assert.IsNull(text.Foreground);
        window.BindingExample.ToggleAccent();
        Assert.AreSame(window.BindingExample.Accent, text.Foreground);
        Assert.IsNull(stack.Children.OfType<DrawingImageView>().Single().Source);
    }

    [TestMethod]
    public void CssTypedVariablesAndExplicitNullFallbackCompileAndResolve()
    {
        var result = BuiltInCompilerMetadataContractTests.Compile("""
            :root { --brush: brush(red); --image: image-source(asset("icon.png")); --space: thickness(4); --corners: corner-radius(2);
                    --font: font-family(system); --weight: font-weight(bold); --style: font-style(italic); --track: grid-length(2*); --empty: null; }
            DrawingTextBlock { foreground: var(--brush, null); background: var(--missing, null); margin: var(--space, 0); corner-radius: var(--corners, 0);
                               font-family: var(--font, system); font-weight: var(--weight, normal); font-style: var(--style, normal); }
            DrawingImageView { source: var(--image, null); }
            """, extension: ".mxcss");
        Assert.AreEqual(0, result.Code, result.Errors);
        Assert.AreNotEqual(0, BuiltInCompilerMetadataContractTests.Compile("DrawingTextBlock { font-size: var(--missing, null); }", extension: ".mxcss").Code);
        using var block = new DrawingTextBlock();
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>(), [
            new DrawingStyleSetter(DrawingElement.BackgroundProperty, new DrawingStyleVariableReference("--empty")),
            new DrawingStyleSetter(DrawingTextBlock.ForegroundProperty, new DrawingStyleVariableReference("--missing", null)),
            new DrawingStyleSetter(DrawingElement.MarginProperty, new DrawingStyleVariableReference("--space"))])], [
            new DrawingStyleVariable("--empty", null), new DrawingStyleVariable("--space", new Thickness(4))]);
        using (sheet.Attach(block))
        {
            Assert.IsNull(block.Background); Assert.IsNull(block.Foreground); Assert.AreEqual(new Thickness(4), block.Margin);
        }
    }
}
