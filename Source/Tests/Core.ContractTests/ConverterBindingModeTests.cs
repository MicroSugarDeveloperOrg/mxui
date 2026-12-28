using MicroSugar.Mxui.AvaloniaConverter;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Converted pages keep Avalonia's binding data flow where its default mode differs from Mxui's.</summary>
[TestClass]
public sealed class ConverterBindingModeTests
{
    [TestMethod]
    public void ConvertedPagesKeepAvaloniaBehaviourWhereMxuiDiffers()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Microsugar.Mxui.slnx"))) root = root.Parent;
        var data = Path.Combine(root!.FullName, "Source", "Tools", "Mxui.Avalonia.Converter", "Data");
        var page = Path.Combine(Path.GetTempPath(), "mxui-modes-" + Guid.NewGuid().ToString("N") + ".axaml");
        File.WriteAllText(page, """
            <UserControl xmlns="https://github.com/avaloniaui">
              <StackPanel>
                <SplitView IsPaneOpen="{Binding PaneOpen}" />
                <SplitView IsPaneOpen="{Binding PaneOpen, Mode=TwoWay}" />
                <ComboBox IsDropDownOpen="{Binding}" />
                <Calendar DisplayDate="{Binding Shown}" />
                <TextBox Text="{Binding Name}" />
                <ScrollBar />
                <ScrollBar Orientation="Horizontal" />
                <Popup />
                <DataGrid />
                <AutoCompleteBox />
                <TextBox PasswordChar="*" />
                <ProgressBar ProgressTextFormat="{}{1:0}% of {3}" />
              </StackPanel>
            </UserControl>
            """);
        try
        {
            var converter = new PageConverter(new LibraryMap(), new MxuiInventory(Path.Combine(data, "mxui.inventory.json")),
                MappingSeed.Load(Path.Combine(data, "mapping.seed.json")), new ConversionReport());
            var xml = converter.Convert(page, null).ToString();
            StringAssert.Contains(xml, "IsPaneOpen=\"{Binding PaneOpen, Mode=OneWay}\"");
            StringAssert.Contains(xml, "IsPaneOpen=\"{Binding PaneOpen, Mode=TwoWay}\"", "An explicit mode is kept.");
            StringAssert.Contains(xml, "IsDropDownOpen=\"{Binding Mode=OneWay}\"");
            StringAssert.Contains(xml, "DisplayDate=\"{Binding Shown, Mode=TwoWay}\"");
            StringAssert.Contains(xml, "Text=\"{Binding Name}\"", "Equal defaults are left alone.");
            StringAssert.Contains(xml, "UseLayoutRounding=\"True\"");
            StringAssert.Contains(xml, "<DrawingScrollBar Orientation=\"Vertical\" />", "Avalonia's vertical default is kept.");
            StringAssert.Contains(xml, "<DrawingScrollBar Orientation=\"Horizontal\" />");
            StringAssert.Contains(xml, "IsLightDismissEnabled=\"False\"");
            StringAssert.Contains(xml, "SelectionMode=\"Multiple\"");
            StringAssert.Contains(xml, "CanUserReorderColumns=\"False\"");
            StringAssert.Contains(xml, "MinimumPrefixLength=\"1\"");
            StringAssert.Contains(xml, "DrawingXYFocus.NavigationModes=\"Gamepad, Remote\"", "Avalonia's gamepad and remote focus navigation stays on.");
            StringAssert.Contains(xml, "IsPassword=\"True\"", "A password character masks the text in Avalonia.");
            StringAssert.Contains(xml, "ProgressTextFormat=\"{}{0:0}% of {2}\"", "Percent and maximum use Mxui's argument numbers.");
        }
        finally { File.Delete(page); }
    }

    [TestMethod]
    public void WrittenDefaultsCompile()
    {
        var result = TemplatePartAliasContractTests.Compile(
            """<DrawingPanel xmlns="urn:mxui:drawing" DrawingXYFocus.NavigationModes="Gamepad, Remote" UseLayoutRounding="True"><DrawingTextBox PasswordChar="*" IsPassword="True" /><DrawingProgressBar ProgressTextFormat="{}{0:0}% of {2}" /></DrawingPanel>""");
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
