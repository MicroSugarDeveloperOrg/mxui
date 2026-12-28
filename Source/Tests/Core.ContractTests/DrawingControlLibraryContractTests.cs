using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingControlLibraryContractTests
{
    private static Rect BoundsInButton(IDrawingElement child, DrawingButton button)
    {
        var x = child.LayoutRect.X; var y = child.LayoutRect.Y;
        for (var parent = child.VisualParent; parent is not null && !ReferenceEquals(parent, button); parent = parent.VisualParent)
        { x += parent.LayoutRect.X; y += parent.LayoutRect.Y; }
        return new Rect(x, y, child.LayoutRect.Width, child.LayoutRect.Height);
    }
    private static DrawingControlTemplate Presentation() => new(_ => new DrawingContentPresenter(),
        context => context.PresentContent((DrawingContentPresenter)context.Root));

    [TestMethod]
    public void ButtonFamilyUsesOneContentContractWithoutNativeHandlers()
    {
        Assert.IsTrue(typeof(DrawingContentControl).IsAssignableFrom(typeof(DrawingButton)));
        Assert.IsTrue(typeof(IDrawingContentControl).IsAssignableFrom(typeof(IDrawingButton)));
        Assert.IsFalse(typeof(IVirtualView).IsAssignableFrom(typeof(DrawingRadioButton)));
        Assert.AreEqual(typeof(object), DrawingButton.ContentProperty.PropertyType);
        using var button = new DrawingButton();
        Assert.AreEqual(HorizontalAlignment.Stretch, button.HorizontalAlignment);
        Assert.AreEqual(VerticalAlignment.Stretch, button.VerticalAlignment);
        Assert.AreEqual(HorizontalAlignment.Center, button.HorizontalContentAlignment);
        Assert.AreEqual(VerticalAlignment.Center, button.VerticalContentAlignment);
        Assert.IsNull(button.Template);
        Assert.IsNull(button.Background);
        Assert.AreEqual(ValueSource.Default, button.GetValueSource(DrawingButton.PaddingProperty));
    }

    [TestMethod]
    public void TextAndDataPresentationAreOwnedButUserContentIsBorrowed()
    {
        using var control = new DrawingContentControl { Content = "hello", Template = Presentation(), FontSize = 22, Foreground = Brushes.Blue };
        var presenter = (DrawingContentPresenter)control.TemplateRoot!;
        var text = (DrawingTextBlock)presenter.PresentedContent!;
        Assert.AreEqual("hello", text.Text);
        Assert.AreSame(presenter, text.LogicalParent);
        Assert.AreEqual(22d, text.FontSize);
        Assert.AreSame(Brushes.Blue, text.Foreground);
        using var child = new Cell(20, 10);
        control.Content = child;
        Assert.IsTrue(text.IsDisposed);
        Assert.AreSame(control, child.LogicalParent);
        control.Template = Presentation();
        Assert.IsFalse(child.IsDisposed);
        control.Content = null;
        Assert.IsNull(child.VisualParent);
        Assert.IsNull(child.LogicalParent);
        Assert.IsFalse(child.IsDisposed);
    }

    [TestMethod]
    public void DataTemplateRebuildsOnDataAndTemplateReplacementAndDisposesItsTree()
    {
        using var control = new DrawingContentControl { ContentTemplate = new DrawingDataTemplate(_ =>
        {
            var stack = new DrawingStack(); stack.Children.Add(new Cell(20, 10)); return stack;
        }), Content = new object(), Template = Presentation() };
        var presenter = (DrawingContentPresenter)control.TemplateRoot!;
        var root = (DrawingStack)presenter.PresentedContent!;
        var leaf = root.Children[0];
        Assert.AreSame(control.Content, root.DataContext);
        control.Content = new object();
        Assert.IsTrue(root.IsDisposed);
        Assert.IsTrue(leaf.IsDisposed);
        var replacement = presenter.PresentedContent!;
        control.Template = Presentation();
        Assert.IsTrue(replacement.IsDisposed);
        var final = ((DrawingContentPresenter)control.TemplateRoot!).PresentedContent!;
        control.Dispose();
        Assert.IsTrue(final.IsDisposed);
    }

    [TestMethod]
    public void DataTemplateCannotStealAnAttachedElement()
    {
        using var parent = new DrawingPanel(); using var child = new Cell(10, 10); parent.Children.Add(child);
        using var control = new DrawingContentControl { Content = new object(), ContentTemplate = new DrawingDataTemplate(_ => child) };
        Assert.ThrowsExactly<InvalidOperationException>(() => control.Template = Presentation());
        Assert.AreSame(parent, child.VisualParent);
        Assert.IsFalse(child.IsDisposed);
    }

    [TestMethod]
    public void ButtonProjectsRichContentThroughItsDefaultTemplate()
    {
        using var child = new Cell(20, 10);
        using var button = new DrawingButton { Content = child, Width = 100, Height = 60, Padding = new Thickness(10), Template = AntDesignButtonTemplate.Create() };
        button.Arrange(new Rect(0, 0, 100, 60));
        Assert.AreEqual(new Rect(40, 25, 20, 10), BoundsInButton(child, button));
        button.HorizontalContentAlignment = HorizontalAlignment.Right;
        button.VerticalContentAlignment = VerticalAlignment.Bottom;
        button.UpdateLayout();
        Assert.AreEqual(new Rect(70, 40, 20, 10), BoundsInButton(child, button));
        Assert.AreSame(button, child.LogicalParent);
        button.Dispose();
        Assert.IsFalse(child.IsDisposed);
    }

    [TestMethod]
    public void BorderSeparatesOuterAlignmentFromInnerAlignmentAndPadding()
    {
        using var child = new Cell(20, 10);
        using var border = new DrawingBorder { Child = child, Width = 100, Height = 60, BorderThickness = 2,
            Padding = new Thickness(10, 4, 20, 8), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom, HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Bottom };
        border.Arrange(new Rect(0, 0, 200, 100));
        Assert.AreEqual(new Rect(50, 40, 100, 60), border.LayoutRect);
        Assert.AreEqual(new Rect(35, 40, 20, 10), child.LayoutRect);
        Assert.AreSame(border, child.LogicalParent);
        border.Child = null;
        Assert.IsNull(child.LogicalParent);
        Assert.IsNull(child.VisualParent);
    }

    [TestMethod]
    public void CenteredContentRespectsItsMarginAndStretchCanFillTheSlot()
    {
        using var child = new Cell(20, 10) { Margin = new Thickness(2, 3) };
        using var border = new DrawingBorder { Child = child, Width = 100, Height = 60,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        border.Arrange(new Rect(0, 0, 100, 60));
        Assert.AreEqual(new Rect(40, 25, 20, 10), child.LayoutRect);
        border.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        border.VerticalContentAlignment = VerticalAlignment.Stretch;
        border.UpdateLayout();
        Assert.AreEqual(new Rect(2, 3, 96, 54), child.LayoutRect);
    }

    [TestMethod]
    public void ToggleHasThreeStatesAndEventsObserveTheNewState()
    {
        using var toggle = new DrawingToggleButton { IsThreeState = true };
        var states = new List<bool?>(); var clicks = new List<bool?>();
        toggle.IsCheckedChanged += (_, _) => states.Add(toggle.IsChecked);
        toggle.Click += (_, _) => clicks.Add(toggle.IsChecked);
        toggle.OnClick(); toggle.OnClick(); toggle.OnClick();
        CollectionAssert.AreEqual(new bool?[] { true, null, false }, states);
        CollectionAssert.AreEqual(states, clicks);
        Assert.AreEqual(BindingMode.TwoWay, DrawingToggleButton.IsCheckedProperty.DefaultBindingMode);
        toggle.IsEnabled = false; toggle.OnClick();
        Assert.AreEqual(3, clicks.Count);
        Assert.IsTrue(toggle.StyleStates.Contains("unchecked"));
        toggle.IsChecked = null;
        Assert.IsTrue(toggle.StyleStates.Contains("indeterminate"));
    }

    [TestMethod]
    public void UnnamedRadioGroupsAreLocalAndCannotBeUncheckedByClick()
    {
        using var root = new DrawingPanel(); using var otherRoot = new DrawingPanel();
        using var first = new DrawingRadioButton(); using var second = new DrawingRadioButton(); using var other = new DrawingRadioButton();
        root.Children.Add(first); root.Children.Add(second); otherRoot.Children.Add(other);
        first.OnClick(); other.OnClick(); second.OnClick(); second.OnClick();
        Assert.AreEqual(false, first.IsChecked); Assert.AreEqual(true, second.IsChecked); Assert.AreEqual(true, other.IsChecked);
    }

    [TestMethod]
    public void NamedRadioGroupsSpanLogicalContainersButNeverSeparateTrees()
    {
        using var root = new DrawingPanel(); using var left = new DrawingPanel(); using var right = new DrawingPanel();
        root.Children.Add(left); root.Children.Add(right);
        using var first = new DrawingRadioButton { GroupName = "group" };
        using var second = new DrawingRadioButton { GroupName = "group" };
        using var independent = new DrawingRadioButton { GroupName = "other" };
        left.Children.Add(first); right.Children.Add(second); right.Children.Add(independent);
        first.IsChecked = true; independent.IsChecked = true; second.IsChecked = true;
        Assert.AreEqual(false, first.IsChecked); Assert.AreEqual(true, independent.IsChecked);
        second.GroupName = "other";
        Assert.AreEqual(false, independent.IsChecked);
    }

    [TestMethod]
    public void RadioArrowKeysMoveFocusAndSelection()
    {
        using var scene = new DrawingScene(); using var first = new DrawingRadioButton(); using var second = new DrawingRadioButton();
        scene.Children.Add(first); scene.Children.Add(second); scene.Arrange(new Rect(0, 0, 200, 50));
        scene.OnGotFocus(EventArgs.Empty); first.Focus();
        var key = new KeyEventArgs(Key.Right); first.OnKeyDown(key);
        Assert.IsTrue(key.Handled); Assert.AreEqual(true, second.IsChecked); Assert.IsTrue(second.IsFocused);
        second.OnKeyDown(new KeyEventArgs(Key.Left));
        Assert.AreEqual(true, first.IsChecked); Assert.AreEqual(false, second.IsChecked);
    }

    [TestMethod]
    public void OptionalThemesSupplyTemplatesAndFollowLocalVariants()
    {
        using var root = new DrawingPanel(); using var check = new DrawingCheckBox { Content = "check" };
        using var radio = new DrawingRadioButton { Content = "radio" }; using var toggle = new DrawingToggleButton();
        root.Children.Add(check); root.Children.Add(radio); root.Children.Add(toggle);
        Assert.IsNull(check.Template);
        using var styles = AntDesignStyles.Attach(root);
        Assert.IsNotNull(check.Template); Assert.IsNotNull(radio.Template); Assert.IsNotNull(toggle.Template);
        check.IsChecked = true;
        var indicator = (DrawingCheckIndicator)check.TemplateNameScope!.Find("PART_Indicator")!;
        Assert.AreEqual(true, indicator.IsChecked);
        check.IsEnabled = false;
        Assert.IsTrue(indicator.TryFindResource("antd.text-disabled", out var disabledMarker));
        Assert.AreSame(disabledMarker, indicator.Foreground);
        check.IsEnabled = true;
        var light = check.Foreground;
        root.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreNotEqual(light, check.Foreground);
        Assert.AreEqual(true, indicator.IsChecked);
        styles.Dispose(); Assert.IsNull(check.Template);
    }

    [TestMethod]
    public void SemanticBridgeReportsMixedAndCheckedAndInvokesRadioSelection()
    {
        using var scene = new DrawingScene(); using var check = new DrawingCheckBox { Content = "check", IsChecked = null };
        using var radio = new DrawingRadioButton { Content = "radio" };
        scene.Children.Add(check); scene.Children.Add(radio); scene.Arrange(new Rect(0, 0, 200, 50));
        // This fixture tests semantic actions without a measured/template layout.
        // Give the peers visible bounds; root clipping correctly omits zero-area peers.
        check.Arrange(new Rect(0, 0, 80, 24)); radio.Arrange(new Rect(90, 0, 80, 24));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var mixed = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.CheckBox);
        Assert.IsTrue(mixed.IsCheckable); Assert.IsNull(mixed.IsChecked);
        Assert.IsTrue(bridge.Invoke(mixed.Id)); Assert.AreEqual(false, check.IsChecked);
        var choice = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.RadioButton);
        Assert.IsTrue(bridge.Select(choice.Id)); Assert.IsTrue(bridge.Select(choice.Id)); Assert.AreEqual(true, radio.IsChecked);
    }

    [TestMethod]
    public void SharedSampleUsesCompiledDataTemplatesAndTwoWayCheckBinding()
    {
        using var sample = new RenderSampleControlLibrary();
        using var styles = AntDesignStyles.Attach(sample);
        Assert.IsNotNull(sample.Toggle.Template);
        sample.Toggle.OnClick(); Assert.AreEqual(true, sample.Model.Enabled);
        sample.Model.Enabled = false; Assert.AreEqual(false, sample.Toggle.IsChecked);
        sample.LocalDark.IsChecked = true; Assert.AreEqual(ThemeVariant.Dark, sample.LibraryPanel.ActualThemeVariant);
        Assert.IsNull(sample.ThreeState.IsChecked);
        var dataButton = sample.LibraryPanel.Children.OfType<DrawingButton>().Single(button => button.Content is RenderSampleChoice);
        var dataPresenter = dataButton.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        Assert.AreEqual(sample.Model.Choice.Caption, ((DrawingTextBlock)dataPresenter.PresentedContent!).Text);
        Assert.AreSame(sample.Model.Choice, ((DrawingElement)dataPresenter.PresentedContent).DataContext);
    }

    [TestMethod]
    public void ADisabledContainerDisablesEditorsAndButtonsEvenWithLocalEnabledValues()
    {
        using var panel = new DrawingPanel(); using var button = new DrawingButton { IsEnabled = true };
        using var editor = new DrawingTextBox(); panel.Children.Add(button); panel.Children.Add(editor);
        var clicks = 0; button.Click += (_, _) => clicks++;
        using var styles = AntDesignStyles.Attach(panel);
        panel.IsEnabled = false;
        Assert.IsFalse(button.IsEnabledEffective); Assert.IsFalse(editor.IsInputEnabled); Assert.IsFalse(editor.IsSemanticEnabled);
        Assert.IsTrue(button.StyleStates.Contains("disabled"));
        Assert.IsTrue(button.TryFindResource("antd.surface-disabled", out var disabledBrush));
        Assert.AreSame(disabledBrush, button.TemplateNameScope!.Get<DrawingBorder>("PART_Container").Background);
        button.OnClick(); Assert.AreEqual(0, clicks);
        panel.IsEnabled = true; button.OnClick(); Assert.AreEqual(1, clicks); Assert.IsTrue(editor.IsInputEnabled);
    }

    [TestMethod]
    public void SingleChildDecoratorsRejectExtraChildrenAndInheritanceCycles()
    {
        using var border = new DrawingBorder(); using var first = new Cell(10, 10); using var second = new Cell(10, 10);
        border.Child = first;
        Assert.ThrowsExactly<InvalidOperationException>(() => border.Children.Add(second));
        Assert.AreSame(first, border.Child); Assert.IsNull(second.VisualParent);
        using var root = new DrawingPanel(); root.Children.Add(border);
        border.Child = root; // BindableObject rejects failed validation without changing the value.
        Assert.AreSame(first, border.Child);
    }

    [TestMethod]
    public void SemanticRadioGroupsHaveStableIdsAndRemainIndependent()
    {
        using var scene = new DrawingScene(); using var first = new DrawingRadioButton { GroupName = "a" };
        using var second = new DrawingRadioButton { GroupName = "a" }; using var third = new DrawingRadioButton { GroupName = "b" };
        scene.Children.Add(first); scene.Children.Add(second); scene.Children.Add(third);
        scene.Arrange(new Rect(0, 0, 100, 40));
        first.Arrange(new Rect(0, 0, 24, 24)); second.Arrange(new Rect(30, 0, 24, 24)); third.Arrange(new Rect(60, 0, 24, 24));
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        var nodes = bridge.Snapshot();
        Assert.AreEqual(nodes[0].SelectionGroupId, nodes[1].SelectionGroupId);
        Assert.AreNotEqual(nodes[0].SelectionGroupId, nodes[2].SelectionGroupId);
        Assert.AreEqual(nodes[0].SelectionGroupId, bridge.Snapshot()[0].SelectionGroupId);
    }

    [TestMethod]
    public void ContentRejectsAVisualOnlyAncestorBeforeChangingLogicalOwnership()
    {
        using var parent = new DrawingContentPresenter(); using var border = new DrawingBorder();
        parent.Children.Add(border);
        Assert.IsNull(border.LogicalParent);
        border.Child = parent;
        Assert.IsNull(border.Child); Assert.IsNull(parent.LogicalParent);
        parent.Children.Remove(border);
        using var button = new DrawingButton(); parent.Children.Add(button);
        button.Content = parent;
        Assert.IsNull(button.Content); Assert.IsNull(parent.LogicalParent);
    }

    [TestMethod]
    public void XamlAndCssDeclareControlAndContentAlignmentWithoutSymbols()
    {
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingScene xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingButton HorizontalAlignment="Center" VerticalAlignment="Bottom" HorizontalContentAlignment="Right" VerticalContentAlignment="Top">Label</DrawingButton>
              <DrawingCheckBox IsChecked="{x:Null}" IsThreeState="True" Content="check" />
              <DrawingRadioButton GroupName="g" IsChecked="False" />
              <DrawingBorder Padding="4"><DrawingTextBlock Text="child" /></DrawingBorder>
            </DrawingScene>
            """);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        StringAssert.Contains(xaml.Generated, "HorizontalContentAlignmentProperty");
        StringAssert.Contains(xaml.Generated, "ChildProperty");
        var css = BuiltInCompilerMetadataContractTests.Compile("""
            DrawingButton { horizontal-content-alignment: right; vertical-content-alignment: bottom; }
            DrawingCheckBox:checked { foreground: #1677ff; }
            """, extension: ".mxcss");
        Assert.AreEqual(0, css.Code, css.Errors);
    }

    [TestMethod]
    public void XamlContentPropertyAndNullableCssKeepObjectContentTyped()
    {
        var xaml = BuiltInCompilerMetadataContractTests.Compile("""
            <DrawingButton xmlns="urn:mxui:drawing">
              <DrawingButton.Content>Property text</DrawingButton.Content>
            </DrawingButton>
            """);
        Assert.AreEqual(0, xaml.Code, xaml.Errors);
        StringAssert.Contains(xaml.Generated, "\"Property text\"");
        var css = BuiltInCompilerMetadataContractTests.Compile("DrawingButton { content: \"CSS caption\"; content-template: null; }", extension: ".mxcss");
        Assert.AreEqual(0, css.Code, css.Errors);
        StringAssert.Contains(css.Generated, "ContentTemplateProperty");
    }

    [TestMethod]
    public void XamlCheckBindingUsesTwoWayDefaultButHonorsAnExplicitOneWayMode()
    {
        var objects = new Dictionary<string, DrawingXamlObjectSymbol>
        { ["DrawingCheckBox"] = new("global::MicroSugar.Mxui.DrawControls.DrawingCheckBox", DrawingXamlContentKind.None, ["IsChecked"]) };
        var properties = new Dictionary<string, DrawingCssPropertySymbol>
        { ["IsChecked"] = new("global::MicroSugar.Mxui.DrawControls.DrawingToggleButton.IsCheckedProperty", DrawingCssValueKind.Boolean,
            IsNullable: true, DefaultBindingMode: "TwoWay") };
        var sources = new Dictionary<string, DrawingXamlBindingSourceSymbol>
        { ["Enabled"] = new("global::Example.Model", "Enabled", DrawingCssValueKind.Boolean, IsNullable: true) };
        const string xaml = "<DrawingCheckBox xmlns=\"urn:mxui:drawing\" IsChecked=\"{Binding Enabled}\" />";
        var generated = DrawingXamlObjectCompiler.Compile(xaml, "Example", "Factory", objects, properties, bindingSources: sources);
        StringAssert.Contains(generated, "mode: global::MicroSugar.Mxui.Data.BindingMode.TwoWay");
        var oneWay = DrawingXamlObjectCompiler.Compile(xaml.Replace("Binding Enabled", "Binding Enabled, Mode=OneWay"),
            "Example", "Factory", objects, properties, bindingSources: sources);
        Assert.IsFalse(oneWay.Contains("BindingMode.TwoWay", StringComparison.Ordinal));
        Assert.IsFalse(oneWay.Contains(".Enabled =", StringComparison.Ordinal));
    }

    private sealed class Cell(double width, double height) : DrawingControl
    {
        protected override Size MeasureOverride(Size constraint) => new(Math.Min(width, constraint.Width), Math.Min(height, constraint.Height));
    }
}
