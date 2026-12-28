using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.DrawControls.Styles.Assists;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class AntDesignStylesContractTests
{
    [TestMethod]
    public void TextBlockThemeIsTypeKeyedAndExplicitNullRemovesItsDefaults()
    {
        using var scene = new DrawingScene(null);
        using var text = new DrawingTextBlock { Text = "Read-only" };
        scene.Children.Add(text);
        using var defaults = AntDesignStyles.Attach(scene);
        Assert.IsNotNull(text.Foreground);
        Assert.AreEqual(MicroSugar.Mxui.Data.ValueSource.Theme, text.GetValueSource(DrawingTextBlock.ForegroundProperty));
        text.Theme = null;
        Assert.IsNull(text.Foreground);
        Assert.AreEqual("Read-only", text.Text);
        text.ClearValue(DrawingControl.ThemeProperty);
        Assert.IsNotNull(text.Foreground);
    }

    [TestMethod]
    public void ReplacingThemeRevokesDefaultAppearanceIncludingActiveDisabledState()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton { IsEnabled = false };
        using var box = new DrawingTextBox { Text = "中文 preserved" };
        scene.Children.Add(button); scene.Children.Add(box);
        using var defaults = AntDesignStyles.Attach(scene);
        var old = button.TemplateRoot!;
        Assert.AreEqual(MicroSugar.Mxui.Data.ValueSource.ThemeTrigger, button.GetValueSource(DrawingElement.BackgroundProperty));
        Assert.AreEqual(button.GetValue(ControlAssist.DisabledBackgroundProperty), (button.TemplateNameScope!.Get<DrawingBorder>("PART_Container")).Background);
        var replacement = new DrawingControlTheme(typeof(DrawingButton), new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any, [new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Gold)])]),
            new DrawingControlTemplate(_ => new DrawingPanel()));
        button.Theme = replacement;
        Assert.AreEqual(Brushes.Gold, button.Background);
        Assert.IsNull(button.Foreground);
        Assert.IsNull(button.FocusIndicatorBrush);
        Assert.IsTrue(old.IsDisposed);
        button.IsEnabled = true; button.IsEnabled = false;
        Assert.AreEqual(Brushes.Gold, button.Background);
        button.Theme = null;
        Assert.IsNull(button.TemplateRoot); Assert.IsNull(button.Background);
        button.ClearValue(DrawingControl.ThemeProperty);
        Assert.IsNotNull(button.TemplateNameScope!.Find<DrawingBorder>("PART_Container"));
        var editorRoot = box.TemplateRoot!;
        box.Theme = new DrawingControlTheme(typeof(DrawingTextBox), template: MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingTextBoxResources.Create(), typeof(DrawingTextBox)));
        Assert.IsTrue(editorRoot.IsDisposed);
        Assert.IsNull(box.CaretBrush); Assert.IsNull(box.SelectionBrush);
        Assert.AreEqual("中文 preserved", box.Text);
    }

    [TestMethod]
    public void BasedOnRetainsDefaultsButOrdinaryStyleAndLocalValuesStillWin()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton(); scene.Children.Add(button);
        using var defaults = AntDesignStyles.Attach(scene);
        button.Theme = new DrawingControlTheme(typeof(DrawingButton), new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any, [new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Gold)])]),
            basedOn: AntDesignButtonTheme.Create());
        Assert.AreEqual(Brushes.Gold, button.Background);
        Assert.IsTrue(button.TryFindResource("antd.text", out var foreground));
        Assert.AreEqual(foreground, button.Foreground);
        using var style = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
            [new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Green)])]).Attach(button);
        button.IsEnabled = false;
        Assert.AreEqual(Brushes.Green, button.Background);
        button.Background = Brushes.Red;
        Assert.AreEqual(Brushes.Red, button.Background);
    }

    [TestMethod]
    public void GeneratedResourceDictionaryPreservesLightDarkBrushTokensAndIndependentInstances()
    {
        var first = AntDesignStyles.CreateResources();
        var second = AntDesignStyles.CreateResources();
        Assert.AreNotSame(first, second);
        Assert.IsTrue(first.TryFindResource(typeof(DrawingButton), out var buttonTheme));
        Assert.IsInstanceOfType<DrawingControlTheme>(buttonTheme);
        Assert.IsTrue(first.TryFindResource(typeof(DrawingTextBox), out var textBoxTheme));
        Assert.IsInstanceOfType<DrawingControlTheme>(textBoxTheme);
        Assert.IsTrue(first.ThemeDictionaries.ContainsKey(DrawingThemeVariants.Light));
        Assert.IsTrue(first.ThemeDictionaries.ContainsKey(DrawingThemeVariants.Dark));
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(0xe0, 0, 0, 0)), first["antd.text"]);
        Assert.IsTrue(first.TryFindResource("antd.text", DrawingThemeVariants.Dark, out var darkText));
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(0xe0, 255, 255, 255)), darkText);
        first["antd.primary"] = Brushes.Red;
        Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 0x16, 0x77, 0xff)), second["antd.primary"]);
    }

    [TestMethod]
    public void GeneratedSampleThemeAppliesButtonTemplateWithoutCss()
    {
        using var scene = RenderSampleScene.Create();
        using var button = new DrawingButton
        {
            Content = "XAML template", Background = Brushes.Blue,
            BorderBrush = Brushes.Red, BorderThickness = 2
        };
        scene.Children.Add(button);
        Assert.IsInstanceOfType<DrawingButtonPresenter>(button.TemplateRoot);
        var visual = (DrawingButtonPresenter)button.TemplateRoot!;
        Assert.AreEqual(Brushes.Blue, visual.Background);
        Assert.AreEqual(Brushes.Red, visual.BorderBrush);
        Assert.AreEqual(new Thickness(2d), visual.BorderThickness);
        button.Background = Brushes.Green;
        Assert.AreEqual(Brushes.Green, visual.Background);
        scene.Arrange(new Rect(0, 0, 160, 40));
        button.Arrange(new Rect(0, 0, 120, 32));
        Assert.AreSame(button, scene.HitTest(new Point(10, 10)), $"scene={scene.LayoutRect}; button={button.LayoutRect}; input={button.IsInputEnabled}; visible={button.IsVisible}");
    }

    [TestMethod]
    public void OptionalStylesFollowThemeAndLocalResourcesWin()
    {
        using var scene = new DrawingScene();
        var initialResources = scene.Resources.MergedDictionaries.ToArray();
        using var button = new DrawingButton { Content = "Confirm" }; button.StyleClasses.Add("primary");
        using var box = new DrawingTextBox { Text = "keep" };
        scene.Children.Add(button);
        scene.Children.Add(box);
        Assert.IsNull(button.Background);
        Assert.IsNull(button.Foreground);

        using (AntDesignStyles.Attach(scene))
        using (var theme = new DrawingThemeSession(scene, preference: DrawingThemePreference.Light))
        {
            Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 0x16, 0x77, 0xff)), button.Background);
            Assert.AreEqual(Brushes.White, button.Foreground);
            Assert.IsInstanceOfType<Brush>(button.BorderBrush);
            Assert.IsInstanceOfType<Brush>(button.FocusIndicatorBrush);
            Assert.IsInstanceOfType<Brush>(box.CaretBrush);
            Assert.IsInstanceOfType<Brush>(box.SelectionBrush);
            Assert.IsInstanceOfType<Brush>(box.PlaceholderBrush);
            Assert.AreEqual(new CornerRadius(6), button.CornerRadius);
            Assert.AreEqual(new Thickness(15, 0), button.Padding);
            Assert.AreEqual(32d, box.Height);
            Assert.IsNotNull(button.TemplateNameScope!.Find<DrawingBorder>("PART_Container"));
            Assert.IsInstanceOfType<AntDesignInputLayout>(box.TemplateRoot);
            var buttonChrome = button.TemplateNameScope!.Get<DrawingBorder>("PART_Container");
            var editorChrome = box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter");
            Assert.AreSame(buttonChrome, button.TemplateNameScope!.Get<DrawingBorder>("PART_Container"));
            Assert.AreSame(editorChrome, box.TemplateNameScope!.Get<DrawingTextBoxPresenter>("PART_TextPresenter"));
            Assert.IsFalse(buttonChrome.IsHitTestVisible);
            Assert.IsFalse(editorChrome.IsHitTestVisible);
            Assert.AreEqual(button.Background, buttonChrome.Background);
            var editorBorder = box.TemplateNameScope!.Get<AntDesignInteractionBorder>("PART_FocusHalo");
            Assert.AreEqual(box.Background, editorBorder.Background);
            Assert.AreEqual(button.CornerRadius, buttonChrome.CornerRadius);
            Assert.AreEqual(box.CornerRadius, editorBorder.CornerRadius);
            theme.Preference = DrawingThemePreference.Dark;
            Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 0x16, 0x68, 0xdc)), button.Background);
            Assert.AreSame(buttonChrome, button.TemplateNameScope!.Get<DrawingBorder>("PART_Container"));
            Assert.AreEqual(button.Background, buttonChrome.Background);
            Assert.AreEqual("keep", box.Text);
            button.Resources["antd.primary"] = Brushes.Red;
            Assert.AreEqual(Brushes.Red, button.Background);
        }
        Assert.IsNull(button.Background);
        Assert.IsNull(button.Foreground);
        Assert.IsNull(button.TemplateRoot);
        Assert.IsNull(box.TemplateRoot);
        CollectionAssert.AreEqual(initialResources, scene.Resources.MergedDictionaries.ToArray(),
            "Disposing optional styles must remove only their own resources, preserving the application fallback.");
    }

    [TestMethod]
    public void ExplicitButtonTemplateReplacesThemeVisualAndKeepsInputOnControl()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton { Content = "Confirm", Width = 120 };
        scene.Children.Add(button);
        using var appearance = AntDesignStyles.Attach(scene);
        Assert.IsNotNull(button.TemplateNameScope!.Find<DrawingBorder>("PART_Container"));
        var themedRoot = button.TemplateRoot!;
        var replacement = new DrawingControlTemplate(static _ => new DrawingPanel { IsHitTestVisible = false });
        button.Template = replacement;
        Assert.IsTrue(themedRoot.IsDisposed);
        Assert.IsInstanceOfType<DrawingPanel>(button.TemplateRoot);
        scene.Arrange(new Rect(0, 0, 160, 40));
        scene.OnLoaded();
        button.Arrange(new Rect(0, 0, 120, 32));
        Assert.AreSame(button, scene.HitTest(new Point(10, 10)), $"scene={scene.LayoutRect}; button={button.LayoutRect}; input={button.IsInputEnabled}; visible={button.IsVisible}; root={button.TemplateRoot!.LayoutRect}");
        button.ClearValue(DrawingTemplatedControl.TemplateProperty);
        Assert.IsNotNull(button.TemplateNameScope!.Find<DrawingBorder>("PART_Container"));
    }

    [TestMethod]
    public void TextBoxTemplateKeepsUnicodeEditingOnTheOwner()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { Text = "A" };
        scene.Children.Add(box);
        using var appearance = AntDesignStyles.Attach(scene);
        Assert.IsInstanceOfType<AntDesignInputLayout>(box.TemplateRoot);
        scene.Arrange(new Rect(0, 0, 160, 40));
        box.Arrange(new Rect(0, 0, 120, 32));
        Assert.AreSame(box, scene.HitTest(new Point(10, 10)));
        scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(1, 0);
        scene.OnTextInput(new TextInputEventArgs("中文"));
        Assert.AreEqual("A中文", box.Text);
        Assert.IsInstanceOfType<AntDesignInputLayout>(box.TemplateRoot);
    }

    [TestMethod]
    public void ContentControlUsesXamlCardTemplateWhileKeepingContentBorrowed()
    {
        using var scene = new DrawingScene();
        using var card = new DrawingContentControl();
        using var content = new DrawingPanel();
        card.Content = content;
        card.Background = Brushes.Red;
        scene.Children.Add(card);
        Assert.IsNull(card.TemplateRoot);
        Assert.IsNull(content.VisualParent);
        using (AntDesignStyles.Attach(scene))
        using (var theme = new DrawingThemeSession(scene, preference: DrawingThemePreference.Light))
        {
            Assert.IsInstanceOfType<DrawingContentPresenter>(card.TemplateRoot);
            var presenter = (DrawingContentPresenter)card.TemplateRoot!;
            Assert.AreSame(content, presenter.PresentedContent);
            Assert.AreSame(card, content.LogicalParent);
            Assert.AreEqual(new Thickness(12), card.Padding);
            Assert.AreEqual(card.Padding, presenter.Padding);
            Assert.AreEqual(Brushes.Red, presenter.Background);
            card.Arrange(new Rect(0, 0, 120, 70));
            Assert.AreEqual(new Rect(13, 13, 94, 44), content.LayoutRect);
            card.BorderThickness = 3;
            card.Arrange(new Rect(0, 0, 120, 70));
            Assert.AreEqual(new Rect(15, 15, 90, 40), content.LayoutRect);
            card.ClearValue(DrawingElement.BorderThicknessProperty);
            card.Padding = new Thickness(8, 4);
            Assert.AreEqual(card.Padding, presenter.Padding);
            card.Arrange(new Rect(0, 0, 120, 70));
            Assert.AreEqual(new Rect(9, 5, 102, 60), content.LayoutRect);
            card.ClearValue(DrawingContentControl.PaddingProperty);
            theme.Preference = DrawingThemePreference.Dark;
            card.ClearValue(DrawingElement.BackgroundProperty);
            Assert.AreEqual(new SolidColorBrush(Color.FromArgb(255, 0x14, 0x14, 0x14)),
                presenter.Background);
        }
        Assert.IsNull(card.TemplateRoot);
        Assert.IsNull(content.VisualParent);
        Assert.AreSame(card, content.LogicalParent);
        Assert.IsFalse(content.IsDisposed);
    }
}
