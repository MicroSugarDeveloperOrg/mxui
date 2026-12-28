namespace MicroSugar.Mxui.ContractTests;

/// <summary>3D transforms: XAML forms produced by the converter compile.</summary>
[TestClass]
public class Projection3DXamlContractTests
{
    [TestMethod]
    public void RenderTransformSourceWithRotate3DCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingBorder Width="120" Height="80" RenderTransformOrigin="50%,50%">
                <DrawingBorder.RenderTransformSource>
                  <Rotate3DTransform AngleY="35" Depth="300" />
                </DrawingBorder.RenderTransformSource>
              </DrawingBorder>
              <DrawingBorder Width="120" Height="80">
                <DrawingBorder.RenderTransformSource>
                  <TransformGroup><TranslateTransform X="4" /><Rotate3DTransform AngleX="20" CenterY="40" Depth="400" /></TransformGroup>
                </DrawingBorder.RenderTransformSource>
              </DrawingBorder>
              <DrawingBorder Width="40" Height="40" RenderTransform="rotate(10deg)" RenderTransformOrigin="50%,50%" />
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }

}
