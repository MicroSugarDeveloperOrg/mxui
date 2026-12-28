using MicroSugar.Mxui.AvaloniaConverter;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Page-level selector styles convert to Mxui styles that compile.</summary>
[TestClass]
public sealed class ConverterStyleTests
{
    private static string? ConvertStylesFile(string styles)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Microsugar.Mxui.slnx"))) root = root.Parent;
        var data = Path.Combine(root!.FullName, "Source", "Tools", "Mxui.Avalonia.Converter", "Data");
        var path = Path.Combine(Path.GetTempPath(), "mxui-stylefile-" + Guid.NewGuid().ToString("N") + ".axaml");
        File.WriteAllText(path, styles);
        try
        {
            return new PageConverter(new LibraryMap(), new MxuiInventory(Path.Combine(data, "mxui.inventory.json")),
                MappingSeed.Load(Path.Combine(data, "mapping.seed.json")), new ConversionReport()).ConvertStyles(path)?.ToString();
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void ContainerQueriesAndElementReferencesConvert()
    {
        var (xml, report) = Convert("""
            <UserControl xmlns="https://github.com/avaloniaui">
              <UserControl.Styles>
                <ContainerQuery Name="card" Query="min-width:300 and max-width:600, max-height:200">
                  <Style Selector="TextBlock.caption"><Setter Property="FontSize" Value="12" /></Style>
                </ContainerQuery>
              </UserControl.Styles>
              <StackPanel Container.Name="card" Container.Sizing="Width">
                <TextBlock Classes="caption" Text="x" />
                <TextBox Name="Entry" />
                <Label Target="{ResolveByName Entry}" Content="Name" />
              </StackPanel>
            </UserControl>
            """);
        StringAssert.Contains(xml, "DrawingTextBlock.caption:container(card, min-width: 300):container(card, max-width: 600), DrawingTextBlock.caption:container(card, max-height: 200)", xml + report);
        StringAssert.Contains(xml, "Target=\"{Binding ElementName=Entry}\"", xml + report);
        var compiled = TemplatePartAliasContractTests.Compile(xml.Replace("http://www.microsugar.com/mxui", "urn:mxui:drawing"));
        Assert.AreEqual(0, compiled.Code, compiled.Errors);
    }

    // Avalonia's AncestorType=ItemsControl also finds a ListBox; in Mxui DrawingListBox is not a DrawingItemsControl, so the
    // converter takes the enclosing control of that kind from the source.
    [TestMethod]
    public void BaseAncestorTypesResolveToTheEnclosingControl()
    {
        var (xml, report) = Convert("""
            <UserControl xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <UserControl.Resources>
                <DataTemplate x:Key="Loose"><TextBlock IsVisible="{Binding IsEnabled, RelativeSource={RelativeSource AncestorType=ItemsControl}}" /></DataTemplate>
              </UserControl.Resources>
              <StackPanel>
                <ListBox>
                  <ListBox.ItemTemplate>
                    <DataTemplate><TextBlock IsVisible="{Binding SemanticCanSelectMultiple, RelativeSource={RelativeSource AncestorType=ItemsControl}}" /></DataTemplate>
                  </ListBox.ItemTemplate>
                </ListBox>
                <ComboBox>
                  <ComboBox.Template>
                    <ControlTemplate TargetType="ComboBox"><TextBlock IsVisible="{Binding IsDropDownOpen, RelativeSource={RelativeSource AncestorType=ItemsControl}}" /></ControlTemplate>
                  </ComboBox.Template>
                </ComboBox>
              </StackPanel>
            </UserControl>
            """);
        StringAssert.Contains(xml, "AncestorType=DrawingListBox", xml + report);
        StringAssert.Contains(report, "ancestor type DrawingItemsControl -> DrawingListBox");
        StringAssert.Contains(report, "do not derive from DrawingItemsControl", "A keyed template does not show its ancestor; it is reported.");
        StringAssert.Contains(xml, "AncestorType=DrawingComboBox", "A ControlTemplate counts as its target type.");
        var compiled = TemplatePartAliasContractTests.Compile(xml.Replace("http://www.microsugar.com/mxui", "urn:mxui:drawing"));
        Assert.AreEqual(0, compiled.Code, compiled.Errors);
    }

    [TestMethod]
    public void StylesFilesConvertTheirSelectorStyles()
    {
        var xml = ConvertStylesFile("""
            <Styles xmlns="https://github.com/avaloniaui">
              <Style Selector="Button.primary"><Setter Property="FontWeight" Value="Bold" /></Style>
              <Style Selector="TextBox.secret"><Setter Property="PasswordChar" Value="*" /></Style>
            </Styles>
            """);
        Assert.IsNotNull(xml);
        StringAssert.Contains(xml, "Selector=\"DrawingButton.primary\"");
        StringAssert.Contains(xml, "Property=\"IsPassword\" Value=\"True\"", "A password character in a style also masks.");
        Assert.IsNull(ConvertStylesFile("""<Styles xmlns="https://github.com/avaloniaui"></Styles>"""));
    }

    private static (string Xml, string Report) Convert(string page)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Microsugar.Mxui.slnx"))) root = root.Parent;
        var data = Path.Combine(root!.FullName, "Source", "Tools", "Mxui.Avalonia.Converter", "Data");
        var path = Path.Combine(Path.GetTempPath(), "mxui-styles-" + Guid.NewGuid().ToString("N") + ".axaml");
        File.WriteAllText(path, page);
        try
        {
            var report = new ConversionReport();
            var converter = new PageConverter(new LibraryMap(), new MxuiInventory(Path.Combine(data, "mxui.inventory.json")),
                MappingSeed.Load(Path.Combine(data, "mapping.seed.json")), report);
            return (converter.Convert(path, null).ToString(), report.Render("Test"));
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void SelectorStylesConvertAndCompile()
    {
        var (xml, report) = Convert("""
            <UserControl xmlns="https://github.com/avaloniaui">
              <UserControl.Styles>
                <Style Selector="TextBlock.title"><Setter Property="FontSize" Value="20" /><Setter Property="TextWrapping" Value="Wrap" /></Style>
                <Style Selector="Button">
                  <Setter Property="Grid.Row" Value="1" />
                  <Style Selector="^:pointerover"><Setter Property="Opacity" Value="0.8" /></Style>
                </Style>
                <Style Selector=":is(ItemsControl).list"><Setter Property="Margin" Value="4" /></Style>
                <Style Selector="StackPanel > Border#Card"><Setter Property="Background"><Setter.Value><SolidColorBrush Color="Red" /></Setter.Value></Setter></Style>
                <Style Selector="Border.fade">
                  <Style.Animations><Animation Duration="0:0:1" IterationCount="Infinite"><KeyFrame Cue="0%"><Setter Property="Opacity" Value="1" /></KeyFrame><KeyFrame Cue="100%"><Setter Property="Opacity" Value="0.2" /></KeyFrame></Animation></Style.Animations>
                </Style>
                <Style Selector="CustomThing"><Setter Property="Opacity" Value="1" /></Style>
              </UserControl.Styles>
              <StackPanel><TextBlock Classes="title" Text="Hi" /><ListBox Classes="list" /><Border Name="Card" /></StackPanel>
            </UserControl>
            """);
        StringAssert.Contains(xml, "Selector=\"DrawingTextBlock.title\"");
        StringAssert.Contains(xml, "Property=\"Wrapping\"", "Setters use the converted property names.");
        StringAssert.Contains(xml, "Property=\"DrawingGrid.Row\"");
        StringAssert.Contains(xml, "Selector=\"DrawingButton:pointerover\"", "Nested styles flatten.");
        StringAssert.Contains(xml, ":is(DrawingListBox).list", ":is() lists Mxui types outside the mapped base's hierarchy.");
        StringAssert.Contains(xml, "<SolidColorBrush Color=\"Red\" />");
        StringAssert.Contains(xml, "IterationCount=\"Infinite\"");
        StringAssert.Contains(report, "type CustomThing has no Mxui mapping");
        var compiled = TemplatePartAliasContractTests.Compile(xml.Replace("http://www.microsugar.com/mxui", "urn:mxui:drawing"));
        Assert.AreEqual(0, compiled.Code, compiled.Errors);
    }

    [TestMethod]
    public void UnqualifiedScrollViewerAttachedAndLibraryPageTypesAndFallbacksConvertAndCompile()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Microsugar.Mxui.slnx"))) root = root.Parent;
        var data = Path.Combine(root!.FullName, "Source", "Tools", "Mxui.Avalonia.Converter", "Data");
        var mapPath = Path.Combine(Path.GetTempPath(), "mxui-map-" + Guid.NewGuid().ToString("N") + ".json");
        var pagePath = Path.Combine(Path.GetTempPath(), "mxui-page-" + Guid.NewGuid().ToString("N") + ".axaml");
        File.WriteAllText(mapPath, """
            {
              "library": "Arc",
              "scopeClass": "arc",
              "namespaces": { "https://example.com/arc": "arc" },
              "types": { "arc:Tabs": "DrawingTabControl", "arc:TabItem": "DrawingTabHeader", "arc:Textarea": "DrawingTextBox" },
              "pageTypes": { "arc:TabItem": "DrawingTabItem" }
            }
            """);
        File.WriteAllText(pagePath, """
            <UserControl xmlns="https://github.com/avaloniaui" xmlns:arc="https://example.com/arc">
              <UserControl.Styles>
                <Style Selector="ScrollViewer">
                  <Setter Property="HorizontalScrollBarVisibility" Value="Disabled" />
                </Style>
              </UserControl.Styles>
              <ScrollViewer HorizontalScrollBarVisibility="Disabled" AllowAutoHide="False">
                <StackPanel>
                  <arc:Tabs>
                    <arc:TabItem Header="Members">
                      <arc:Textarea TextWrapping="Wrap" PlaceholderText="Notes" />
                    </arc:TabItem>
                  </arc:Tabs>
                </StackPanel>
              </ScrollViewer>
            </UserControl>
            """);
        try
        {
            var report = new ConversionReport();
            var converter = new PageConverter(LibraryMap.Load(mapPath), new MxuiInventory(Path.Combine(data, "mxui.inventory.json")),
                MappingSeed.Load(Path.Combine(data, "mapping.seed.json")), report);
            var xml = converter.Convert(pagePath, null).ToString();
            StringAssert.Contains(xml, "Property=\"DrawingScrollViewer.HorizontalScrollBarVisibility\" Value=\"Disabled\"", xml);
            StringAssert.Contains(xml, "DrawingScrollViewer.HorizontalScrollBarVisibility=\"Disabled\"", xml);
            StringAssert.Contains(xml, "DrawingScrollViewer.AutoHideScrollBars=\"False\"", xml);
            StringAssert.Contains(xml, "<DrawingTabItem Header=\"Members\" Classes=\"arc\">", xml);
            StringAssert.Contains(xml, "Wrapping=\"Wrap\"", xml);
            StringAssert.Contains(xml, "Placeholder=\"Notes\"", xml);
            var compiled = TemplatePartAliasContractTests.Compile(xml.Replace("http://www.microsugar.com/mxui", "urn:mxui:drawing"));
            Assert.AreEqual(0, compiled.Code, compiled.Errors);
            var themeCompile = TemplatePartAliasContractTests.Compile(ControlThemeCatalog.CreateResourceDictionary().ToString());
            Assert.AreEqual(0, themeCompile.Code, themeCompile.Errors);
        }
        finally
        {
            if (File.Exists(mapPath)) File.Delete(mapPath);
            if (File.Exists(pagePath)) File.Delete(pagePath);
        }
    }

    [TestMethod]
    public void KeyedSubPartControlThemesAreNotEmittedAsImplicitControlStyles()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Microsugar.Mxui.slnx"))) root = root.Parent;
        var data = Path.Combine(root!.FullName, "Source", "Tools", "Mxui.Avalonia.Converter", "Data");
        var mapPath = Path.Combine(Path.GetTempPath(), "mxui-map-" + Guid.NewGuid().ToString("N") + ".json");
        var themePath = Path.Combine(Path.GetTempPath(), "mxui-theme-" + Guid.NewGuid().ToString("N") + ".axaml");
        var mapWithTokens = """
            {
              "library": "Arc",
              "scopeClass": "arc",
              "brushKeyPrefix": "arc.",
              "namespaces": { "https://example.com/arc": "arc" },
              "types": { "Button": "DrawingButton", "arc:DrawerSurface": "DrawingDrawer" },
              "tokenExtensions": { "ArcDesignTokenResource": "arcDesign." },
              "tokens": { "arcDesign.Surface": { "brush": "#FFFFFF", "darkBrush": "#141414" } }
            }
            """;
        File.WriteAllText(mapPath, mapWithTokens);
        File.WriteAllText(themePath, """
            <ResourceDictionary xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:arc="https://example.com/arc">
              <ControlTheme x:Key="ArcDrawerCloseButtonTheme" TargetType="Button">
                <Setter Property="Width" Value="32" />
                <Setter Property="Height" Value="32" />
              </ControlTheme>
              <ControlTheme x:Key="{x:Type arc:DrawerSurface}" TargetType="arc:DrawerSurface">
                <Setter Property="ClipToBounds" Value="False" />
                <Setter Property="Background" Value="{arc:ArcDesignTokenResource Surface}" />
              </ControlTheme>
            </ResourceDictionary>
            """);
        try
        {
            var report = new ConversionReport();
            var converter = new ThemeConverter(LibraryMap.Load(mapPath), new MxuiInventory(Path.Combine(data, "mxui.inventory.json")), report);
            var sheet = converter.ConvertFile(themePath)?.ToString() ?? "";
            Assert.IsFalse(sheet.Contains("DrawingButton.arc", StringComparison.Ordinal), sheet);
            StringAssert.Contains(sheet, "Selector=\"DrawingDrawer.arc\"", sheet);
            StringAssert.Contains(report.Render("Arc"), "keyed sub-part ControlTheme ArcDrawerCloseButtonTheme");
            var tokensXml = converter.TokenDictionary().ToString();
            StringAssert.Contains(tokensXml, "<ThemeDictionary Variant=\"dark\">", tokensXml);
            StringAssert.Contains(tokensXml, "#141414", tokensXml);
            var tokenCompile = TemplatePartAliasContractTests.Compile(tokensXml);
            Assert.AreEqual(0, tokenCompile.Code, tokenCompile.Errors);
        }
        finally
        {
            if (File.Exists(mapPath)) File.Delete(mapPath);
            if (File.Exists(themePath)) File.Delete(themePath);
        }
    }

    [TestMethod]
    public void VariantClassScopedTypeMappingsIsolateThemesAndPageElements()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Microsugar.Mxui.slnx"))) root = root.Parent;
        var data = Path.Combine(root!.FullName, "Source", "Tools", "Mxui.Avalonia.Converter", "Data");
        var mapPath = Path.Combine(Path.GetTempPath(), "mxui-map-" + Guid.NewGuid().ToString("N") + ".json");
        var themePath = Path.Combine(Path.GetTempPath(), "mxui-theme-" + Guid.NewGuid().ToString("N") + ".axaml");
        var pagePath = Path.Combine(Path.GetTempPath(), "mxui-page-" + Guid.NewGuid().ToString("N") + ".axaml");
        File.WriteAllText(mapPath, """
            {
              "library": "Arc",
              "scopeClass": "arc",
              "namespaces": { "https://example.com/arc": "arc" },
              "types": {
                "arc:Button": "DrawingButton",
                "arc:FieldIconButton": "DrawingButton.field-icon"
              }
            }
            """);
        File.WriteAllText(themePath, """
            <ResourceDictionary xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:arc="https://example.com/arc">
              <ControlTheme x:Key="{x:Type arc:FieldIconButton}" TargetType="arc:FieldIconButton">
                <Setter Property="Width" Value="30" />
                <Style Selector="^:pointerover">
                  <Setter Property="Opacity" Value="0.8" />
                </Style>
              </ControlTheme>
            </ResourceDictionary>
            """);
        File.WriteAllText(pagePath, """
            <UserControl xmlns="https://github.com/avaloniaui" xmlns:arc="https://example.com/arc">
              <UserControl.Styles>
                <Style Selector="arc|FieldIconButton:pointerover">
                  <Setter Property="Opacity" Value="0.6" />
                </Style>
              </UserControl.Styles>
              <arc:FieldIconButton Content="Icon" Classes="compact" />
            </UserControl>
            """);
        try
        {
            var inventory = new MxuiInventory(Path.Combine(data, "mxui.inventory.json"));
            var map = LibraryMap.Load(mapPath);
            var report = new ConversionReport();
            var themeDoc = new ThemeConverter(map, inventory, report).ConvertFile(themePath);
            Assert.IsNotNull(themeDoc);
            var themeXml = themeDoc.ToString();
            StringAssert.Contains(themeXml, "Selector=\"DrawingButton.arc.field-icon\"", themeXml);
            StringAssert.Contains(themeXml, "Selector=\"DrawingButton.arc.field-icon:pointerover\"", themeXml);
            Assert.IsFalse(themeXml.Contains("Selector=\"DrawingButton.arc\"", StringComparison.Ordinal), themeXml);

            var pageXml = new PageConverter(map, inventory, MappingSeed.Load(Path.Combine(data, "mapping.seed.json")), report)
                .Convert(pagePath, "Demo.Pages").ToString();
            StringAssert.Contains(pageXml, "Classes=\"arc field-icon compact\"", pageXml);
            StringAssert.Contains(pageXml, "Selector=\"DrawingButton.field-icon:pointerover\"", pageXml);
        }
        finally
        {
            if (File.Exists(mapPath)) File.Delete(mapPath);
            if (File.Exists(themePath)) File.Delete(themePath);
            if (File.Exists(pagePath)) File.Delete(pagePath);
        }
    }

    [TestMethod]
    public void ThemeTransitionsSpringsAndAnimationsConvertAndCompile()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Microsugar.Mxui.slnx"))) root = root.Parent;
        var data = Path.Combine(root!.FullName, "Source", "Tools", "Mxui.Avalonia.Converter", "Data");
        var mapPath = Path.Combine(Path.GetTempPath(), "mxui-map-" + Guid.NewGuid().ToString("N") + ".json");
        var themePath = Path.Combine(Path.GetTempPath(), "mxui-theme-" + Guid.NewGuid().ToString("N") + ".axaml");
        File.WriteAllText(mapPath, """
            {
              "library": "Arc",
              "scopeClass": "arc",
              "namespaces": { "https://example.com/arc": "arc" },
              "types": { "arc:Button": "DrawingButton", "arc:Avatar": "DrawingAvatar" },
              "dropPseudoClasses": [ "motion-reduced" ],
              "pseudoRenames": { "motion-full": "", "press-scale": "" },
              "motionTweens": {
                "": { "duration": "0:0:0.16", "easing": "0.22,1,0.36,1" },
                "Fast": { "duration": "0:0:0.16", "easing": "0.22,1,0.36,1" },
                "Instant": { "duration": "0:0:0.12", "easing": "0.22,1,0.36,1" }
              },
              "motionSprings": {
                "Snappy": { "duration": "0:0:0.32", "easing": "0.22,1.18,0.36,1", "frequency": 3.205, "dampingRatio": 0.88 }
              },
              "staticEasings": {
                "{x:Static arc:ArcEasings.Standard}": "0.22,1,0.36,1"
              },
              "parts": {
                "DrawingButton": {
                  "Border#PART_Frame": {
                    "target": "/template/ DrawingBorder#PART_Container",
                    "targetType": "DrawingBorder",
                    "properties": { "BoxShadow": "BoxShadow", "Transitions": "Transitions" }
                  }
                }
              }
            }
            """);
        File.WriteAllText(themePath, """
            <ResourceDictionary xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:arc="https://example.com/arc">
              <ControlTheme x:Key="{x:Type arc:Button}" TargetType="arc:Button">
                <Setter Property="RenderTransformOrigin" Value="50%,50%" />
                <Style Selector="^:motion-full">
                  <Setter Property="RenderTransform" Value="scale(1)" />
                  <Setter Property="Transitions">
                    <Transitions>
                      <arc:ArcBrushTransition Property="Background" />
                      <arc:SpringDoubleTransition Property="Opacity" VisualDuration="0.3" Bounce="0" />
                      <arc:SpringTransformOperationsTransition Property="RenderTransform" Spring="Snappy" />
                      <arc:ArcDoubleTransition Property="NonExistentProperty" />
                    </Transitions>
                  </Setter>
                  <Style Selector="^ /template/ Border#PART_Frame">
                    <Setter Property="Transitions">
                      <Transitions>
                        <arc:ArcBoxShadowsTransition Property="BoxShadow" Tween="Fast" />
                      </Transitions>
                    </Setter>
                  </Style>
                  <Style Selector="^:press-scale:pressed">
                    <Setter Property="RenderTransform" Value="scale(0.97)" />
                  </Style>
                </Style>
                <Style Selector="^:motion-reduced">
                  <Setter Property="Transitions">
                    <Transitions><arc:ArcBrushTransition Property="Background" Tween="Instant" /></Transitions>
                  </Setter>
                </Style>
                <Style Selector="^:loading">
                  <Style.Animations>
                    <Animation Duration="0:0:0.8" IterationCount="Infinite" Easing="{x:Static arc:ArcEasings.Standard}">
                      <KeyFrame Cue="0%"><Setter Property="RotateTransform.Angle" Value="0" /></KeyFrame>
                      <KeyFrame Cue="100%"><Setter Property="RotateTransform.Angle" Value="360" /></KeyFrame>
                    </Animation>
                  </Style.Animations>
                </Style>
              </ControlTheme>
            </ResourceDictionary>
            """);
        try
        {
            var inventory = new MxuiInventory(Path.Combine(data, "mxui.inventory.json"));
            var map = LibraryMap.Load(mapPath);
            var report = new ConversionReport();
            var doc = new ThemeConverter(map, inventory, report).ConvertFile(themePath);
            Assert.IsNotNull(doc);
            var xml = doc.ToString();
            StringAssert.Contains(xml, "<BrushTransition Property=\"Background\" Duration=\"0:0:0.16\" Easing=\"0.22,1,0.36,1\" />", xml);
            StringAssert.Contains(xml, "<SpringTransition Property=\"Opacity\"", xml);
            StringAssert.Contains(xml, "<TransformOperationsTransition Property=\"RenderTransform\" Duration=\"0:0:0.32\" Easing=\"0.22,1.18,0.36,1\" />", xml);
            StringAssert.Contains(xml, "<BoxShadowsTransition Property=\"BoxShadow\" Duration=\"0:0:0.16\" Easing=\"0.22,1,0.36,1\" />", xml);
            StringAssert.Contains(xml, "Selector=\"DrawingButton.arc:pressed\"", xml);
            StringAssert.Contains(xml, "<Animation Duration=\"0:0:0.8\" IterationCount=\"Infinite\" Easing=\"0.22,1,0.36,1\">", xml);
            StringAssert.Contains(xml, "Property=\"RenderTransform\" Value=\"rotate(360deg)\"", xml);
            Assert.IsFalse(xml.Contains("Duration=\"0:0:0.12\"", StringComparison.Ordinal), ":motion-reduced must be dropped.");
            Assert.IsFalse(xml.Contains("NonExistentProperty", StringComparison.Ordinal), "Unknown transition properties must not emit.");

            var compiled = TemplatePartAliasContractTests.Compile(xml);
            Assert.AreEqual(0, compiled.Code, compiled.Errors);
            StringAssert.Contains(compiled.Generated, "new global::MicroSugar.Mxui.DrawControls.BrushTransition");
            StringAssert.Contains(compiled.Generated, "new global::MicroSugar.Mxui.DrawControls.SpringTransition");
            StringAssert.Contains(compiled.Generated, "new global::MicroSugar.Mxui.DrawControls.DrawingTransformTransition");
            StringAssert.Contains(compiled.Generated, "new global::MicroSugar.Mxui.DrawControls.BoxShadowsTransition");
        }
        finally
        {
            if (File.Exists(mapPath)) File.Delete(mapPath);
            if (File.Exists(themePath)) File.Delete(themePath);
        }
    }
}
