using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTypographyContractTests
{
    [TestMethod]
    public void TypographyInheritsPerPropertyAndRestoresAfterClearingLocalOverride()
    {
        using var root = new DrawingPanel
        {
            FontFamily = FontFamily.Installed("Example Sans"), FontSize = 18,
            FontWeight = FontWeight.Bold
        };
        using var nested = new DrawingPanel { FontSize = 22 };
        using var box = new DrawingTextBox();
        root.Children.Add(nested);
        nested.Children.Add(box);

        Assert.AreEqual(FontFamily.Installed("Example Sans"), box.TextStyle.Family);
        Assert.AreEqual(22d, box.TextStyle.FontSize);
        Assert.AreEqual(FontWeight.Bold, box.TextStyle.Weight);

        box.FontWeight = FontWeight.Normal;
        Assert.AreEqual(FontWeight.Normal, box.TextStyle.Weight);
        box.ClearValue(DrawingElement.FontWeightProperty);
        Assert.AreEqual(FontWeight.Bold, box.TextStyle.Weight);

        var explicitStyle = new FontDescriptor("Local", 12);
        box.TextStyle = explicitStyle;
        Assert.AreSame(explicitStyle, box.TextStyle);
        box.ClearValue(DrawingTextBox.TextStyleProperty);
        Assert.AreEqual("Example Sans", box.TextStyle.FontFamily);
    }
}
