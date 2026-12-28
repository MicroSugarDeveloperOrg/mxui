using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingPropertySelectorContractTests
{
    [TestMethod]
    public void TwoWayTemplateBindingCanReplaceItsOwnTreeDuringSourceWrite()
    {
        using var owner = new DrawingToggleButton();
        DrawingToggleButton? part = null;
        var initial = new DrawingControlTemplate(_ => part = new DrawingToggleButton { Theme = null }, context =>
            context.Bind(part!, DrawingToggleButton.IsCheckedProperty, DrawingToggleButton.IsCheckedProperty, BindingMode.TwoWay));
        var expanded = new DrawingControlTemplate(_ => new DrawingBorder());
        owner.Theme = new DrawingControlTheme(typeof(DrawingToggleButton), new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Scope.And(DrawingStyleSelector.PropertyEquals(DrawingToggleButton.IsCheckedProperty, true)),
                [new DrawingStyleSetter(DrawingTemplatedControl.TemplateProperty, expanded)], BindableValuePriority.StyleTrigger)
        ]), initial);
        var previous = part!;
        previous.IsChecked = true;
        Assert.IsTrue(owner.IsChecked);
        Assert.IsTrue(previous.IsDisposed);
        Assert.IsInstanceOfType<DrawingBorder>(owner.TemplateRoot);
        owner.IsChecked = false;
        Assert.IsInstanceOfType<DrawingToggleButton>(owner.TemplateRoot);
        Assert.IsFalse(part!.IsChecked);
    }

    [TestMethod]
    public void PropertySelectorsTrackLocalBindingAndAncestorValuesAndReleaseSubscriptions()
    {
        using var button = new DrawingButton();
        DrawingBorder? part = null;
        button.Template = new DrawingControlTemplate(_ => part = new DrawingBorder());
        var selector = DrawingStyleSelector.OfType<DrawingBorder>().TemplateOf(DrawingStyleSelector.Scope
            .And(DrawingStyleSelector.PropertyEquals(DrawingTemplatedControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Left)));
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(selector,
            [new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Red)], BindableValuePriority.StyleTrigger)]);
        using var lease = sheet.AttachScope(button);
        Assert.IsNull(part!.Background);
        button.HorizontalContentAlignment = HorizontalAlignment.Left; Assert.AreSame(Brushes.Red, part.Background);
        button.HorizontalContentAlignment = HorizontalAlignment.Center; Assert.IsNull(part.Background);
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        lease.Dispose(); Assert.IsNull(part.Background);
        button.HorizontalContentAlignment = HorizontalAlignment.Center; Assert.IsNull(part.Background);
    }

    [TestMethod]
    public void AttachedPropertiesAndNullableValuesUseEffectivePropertyValue()
    {
        using var button = new DrawingToggleButton();
        var row = DrawingStyleSelector.PropertyEquals(DrawingGrid.RowProperty, 2);
        var checkedNull = DrawingStyleSelector.PropertyEquals(DrawingToggleButton.IsCheckedProperty, null);
        using var styles = new DrawingStyleSheet([new DrawingStyleRule(row.And(checkedNull),
            [new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Gold)])]).Attach(button);
        DrawingGrid.SetRow(button, 2); Assert.IsNull(button.Background);
        button.IsChecked = null; Assert.AreSame(Brushes.Gold, button.Background);
        DrawingGrid.SetRow(button, 1); Assert.IsNull(button.Background);
        Assert.ThrowsExactly<ArgumentException>(() => DrawingStyleSelector.PropertyEquals(DrawingGrid.RowProperty, "2"));
    }

    [TestMethod]
    public void ExactTypeAndIsSelectorsHaveDistinctSemantics()
    {
        using var toggle = new DrawingToggleButton();
        Assert.IsFalse(DrawingStyleSelector.OfType<DrawingButton>().Matches(toggle));
        Assert.IsTrue(DrawingStyleSelector.ForType<DrawingButton>().Matches(toggle));
    }

    [TestMethod]
    public void CompilerUsesTypedFieldsAndQuotedCommasDoNotSplitSelectors()
    {
        var types = new Dictionary<string,string> { ["DrawingButton"] = "global::MicroSugar.Mxui.DrawControls.DrawingButton" };
        var properties = new Dictionary<string,DrawingCssPropertySymbol> {
            ["Content"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl.ContentProperty", DrawingCssValueKind.Object, true),
            ["IsEnabled"] = new("global::MicroSugar.Mxui.DrawControls.DrawingControl.IsEnabledProperty", DrawingCssValueKind.Boolean),
            ["DrawingGrid.Row"] = new("global::MicroSugar.Mxui.DrawControls.DrawingGrid.RowProperty", DrawingCssValueKind.Integer),
            ["Background"] = new("global::MicroSugar.Mxui.DrawControls.DrawingElement.BackgroundProperty", DrawingCssValueKind.Brush, true)
        };
        var generated = DrawingXamlStyleCompiler.Compile("""
            <StyleSheet xmlns="urn:mxui:drawing-style">
              <Style Selector="DrawingButton[IsEnabled=False][(DrawingGrid.Row)=2][Content='one, two']">
                <Setter Property="Background" Value="Red"/>
              </Style>
              <Style Selector=":is(DrawingButton)[IsEnabled=True]"><Setter Property="Background" Value="Blue"/></Style>
            </StyleSheet>
            """, "Generated", "Selectors", types, properties);
        StringAssert.Contains(generated, "OfType<"); StringAssert.Contains(generated, "ForType<");
        StringAssert.Contains(generated, "PropertyEquals("); StringAssert.Contains(generated, "\"one, two\"");
        Assert.IsFalse(generated.Contains("Reflection", StringComparison.Ordinal));
        foreach(var selector in new[] { "DrawingButton[Missing=True]", "DrawingButton[IsEnabled]", "DrawingButton[IsEnabled=invalid]", "DrawingButton[IsEnabled=True" })
            Assert.ThrowsExactly<FormatException>(() => DrawingXamlStyleCompiler.Compile(
                "<StyleSheet xmlns=\"urn:mxui:drawing-style\"><Style Selector=\"" + selector + "\"><Setter Property=\"Background\" Value=\"Red\"/></Style></StyleSheet>",
                "Generated", "Invalid", types, properties));
    }
}
