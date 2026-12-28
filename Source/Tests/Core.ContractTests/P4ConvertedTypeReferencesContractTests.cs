namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: converter output with Mxui type names in AncestorType / $parent[...] compiles.</summary>
[TestClass]
public class P4ConvertedTypeReferencesContractTests
{
    [TestMethod]
    public void RewrittenAncestorReferencesCompile()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingListBox xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingListBox.ItemTemplate>
                <DataTemplate>
                  <DrawingStack>
                    <DrawingTextBlock Text="{Binding StyleId, RelativeSource={RelativeSource AncestorType=DrawingListBox}}" />
                    <DrawingTextBlock Text="{Binding $parent[DrawingListBox].StyleId}" />
                  </DrawingStack>
                </DataTemplate>
              </DrawingListBox.ItemTemplate>
            </DrawingListBox>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}

[TestClass]
public class P4ConvertedValidationPathsContractTests
{
    [TestMethod]
    public void ValidationStateBindingsCompile()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingTextBox x:Name="Email" />
              <DrawingTextBlock Text="!" IsVisible="{Binding #Email.HasValidationErrors}" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
