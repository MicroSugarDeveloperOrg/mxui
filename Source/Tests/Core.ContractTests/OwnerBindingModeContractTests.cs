using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class OwnerBindingModeContractTests
{
    [TestMethod]
    public void TextDefaultModeFollowsTheTargetOwnerAndPreservesExplicitModes()
    {
        var fields = new Dictionary<string, string> { ["Editor"] = "Editor.TextProperty", ["Label"] = "Label.TextProperty" };
        var symbol = new DrawingCssPropertySymbol("", DrawingCssValueKind.String, OwnerFields: fields,
            OwnerBindingModes: new Dictionary<string, string> { ["Editor"] = "TwoWay", ["Label"] = "OneWay" });
        var editor = symbol.ForOwner("Editor"); var label = editor.ForOwner("Label");
        Assert.AreEqual("TwoWay", editor.DefaultBindingMode); Assert.AreEqual("OneWay", label.DefaultBindingMode);
        StringAssert.Contains(DrawingXamlObjectCompiler.ApplyDefaultBindingMode("{Binding Child.Text}", editor), "Mode=TwoWay");
        Assert.AreEqual("{Binding Child.Text}", DrawingXamlObjectCompiler.ApplyDefaultBindingMode("{Binding Child.Text}", label));
        var explicitMode = DrawingXamlObjectCompiler.ParseBindingExpression(DrawingXamlObjectCompiler.ApplyDefaultBindingMode("{Binding Child.Text, Mode=OneWay}", editor));
        Assert.AreEqual("OneWay", explicitMode.Mode); Assert.IsTrue(explicitMode.HasExplicitMode);
    }
}
