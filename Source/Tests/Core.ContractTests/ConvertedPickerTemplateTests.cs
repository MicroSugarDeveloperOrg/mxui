namespace MicroSugar.Mxui.ContractTests;

/// <summary>Converted Avalonia picker templates (PART_ButtonContentGrid replaced by the required PART_TextBox) compile.</summary>
[TestClass]
public sealed class ConvertedPickerTemplateTests
{
    [TestMethod]
    public void ReplacedPickerContentCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingStack.Resources>
                <ControlTemplate TargetType="DrawingDatePicker" x:Key="Converted">
                  <DrawingGrid>
                    <DrawingButton x:Name="PART_DropDownButton" />
                    <DrawingTextBox x:Name="PART_TextBox" />
                  </DrawingGrid>
                </ControlTemplate>
              </DrawingStack.Resources>
              <DrawingDatePicker Template="{StaticResource Converted}" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
