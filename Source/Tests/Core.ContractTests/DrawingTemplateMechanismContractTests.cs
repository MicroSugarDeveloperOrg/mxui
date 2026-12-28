using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTemplateMechanismContractTests
{
    [TestMethod]
    public void ThemePartRulesObserveOwnerClassesAndNeverLeakIntoNestedTemplatesOrContent()
    {
        using var button = new DrawingButton();
        using var borrowed = new DrawingTextBlock { StyleId = "label", Text = "borrowed" };
        button.Content = borrowed;
        DrawingTextBlock? part = null, nestedPart = null;
        var template = new DrawingControlTemplate(_ =>
        {
            var panel = new DrawingPanel();
            part = new DrawingTextBlock { StyleId = "label" };
            var inner = new DrawingButton
            {
                Template = new DrawingControlTemplate(_ => nestedPart = new DrawingTextBlock { StyleId = "label" })
            };
            panel.Children.Add(part); panel.Children.Add(inner); panel.Children.Add(new DrawingContentPresenter());
            return panel;
        }, context => context.PresentContent((DrawingContentPresenter)((DrawingPanel)context.Root).Children[2]));
        var selector = DrawingStyleSelector.ForType<DrawingTextBlock>().And(DrawingStyleSelector.ForId("label"))
            .TemplateOf(DrawingStyleSelector.Scope.And(DrawingStyleSelector.ForClass("primary")));
        button.Theme = new DrawingControlTheme(typeof(DrawingButton), new DrawingStyleSheet([
            new DrawingStyleRule(selector, [new DrawingStyleSetter(DrawingTextBlock.ForegroundProperty, Brushes.Red)])]), template);
        Assert.IsNull(part!.Foreground);
        button.StyleClasses.Add("primary");
        Assert.AreSame(Brushes.Red, part.Foreground);
        Assert.IsNull(nestedPart!.Foreground); Assert.IsNull(borrowed.Foreground);
        button.StyleClasses.Remove("primary"); Assert.IsNull(part.Foreground);
        button.StyleClasses.Add("primary");
        var old = part; button.Template = new DrawingControlTemplate(owner => template.Create(owner),
            context => context.PresentContent((DrawingContentPresenter)((DrawingPanel)context.Root).Children[2]));
        Assert.IsTrue(old.IsDisposed); Assert.AreSame(Brushes.Red, part!.Foreground);
        button.Theme = null; Assert.IsNull(part.Foreground); Assert.IsFalse(borrowed.IsDisposed);
    }

    [TestMethod]
    public void StyleTemplateBindingTracksOwnerAndReleasesOnlyItsContribution()
    {
        using var button = new DrawingButton { Foreground = Brushes.Red };
        DrawingTextBlock? part = null;
        button.Template = new DrawingControlTemplate(_ => part = new DrawingTextBlock());
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(
            DrawingStyleSelector.ForType<DrawingTextBlock>().TemplateOf(DrawingStyleSelector.Scope),
            [new DrawingStyleSetter(DrawingTextBlock.ForegroundProperty, DrawingStyleBinding.Template(DrawingContentControl.ForegroundProperty))])]);
        using var styles = sheet.AttachScope(button);
        Assert.AreSame(Brushes.Red, part!.Foreground);
        button.Foreground = Brushes.Blue; Assert.AreSame(Brushes.Blue, part.Foreground);
        part.Foreground = Brushes.Green; button.Foreground = Brushes.Black;
        Assert.AreSame(Brushes.Green, part.Foreground);
        part.ClearValue(DrawingTextBlock.ForegroundProperty); Assert.AreSame(Brushes.Black, part.Foreground);
        styles.Dispose(); Assert.IsNull(part.Foreground);
    }

    private sealed class Model : INotifyPropertyChanged
    {
        private string _label = "first";
        public string Label { get => _label; set { _label = value; PropertyChanged?.Invoke(this, new(nameof(Label))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
    [TestMethod]
    public void StyleBindingTracksReplacedDataContextAndStopsAfterStyleRemoval()
    {
        using var target = new DrawingTextBlock();
        var model = new Model(); target.DataContext = model;
        var binding = DrawingStyleBinding.DataContext(null,
            new DrawingBindingPathSegment(typeof(Model), source => ((Model)source).Label, nameof(Model.Label)));
        using var style = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
            [new DrawingStyleSetter(DrawingTextBlock.TextProperty, binding)])]).Attach(target);
        Assert.AreEqual("first", target.Text); model.Label = "updated"; Assert.AreEqual("updated", target.Text);
        target.DataContext = new Model { Label = "next" }; model.Label = "old"; Assert.AreEqual("next", target.Text);
        style.Dispose(); Assert.AreNotEqual("next", target.Text);
    }

    [TestMethod]
    public void IndependentPresentersSupportMultipleSlotsAndTemplateReplacementOfBorrowedContent()
    {
        using var button = new DrawingButton();
        using var content = new DrawingTextBlock { Text = "user" }; button.Content = content;
        DrawingContentPresenter? center = null, left = null, right = null;
        DrawingControlTemplate Template() => new(_ =>
        {
            var panel = new DrawingPanel();
            left = new(); center = new(); right = new();
            panel.Children.Add(left); panel.Children.Add(center); panel.Children.Add(right); return panel;
        }, context =>
        {
            context.Set(left!, DrawingContentPresenter.ContentProperty, "left");
            context.Bind(center!, DrawingContentPresenter.ContentProperty, DrawingContentControl.ContentProperty);
            context.Set(right!, DrawingContentPresenter.ContentProperty, 42);
        });
        button.Template = Template();
        Assert.AreEqual("left", ((DrawingTextBlock)left!.PresentedContent!).Text);
        Assert.AreEqual("42", ((DrawingTextBlock)right!.PresentedContent!).Text);
        Assert.AreSame(content, center!.PresentedContent); Assert.AreSame(button, content.LogicalParent);
        var previous = center; button.Template = Template();
        Assert.IsTrue(previous.IsDisposed); Assert.IsFalse(content.IsDisposed); Assert.AreSame(center, content.VisualParent);
        button.Template = null; Assert.IsNull(content.VisualParent); Assert.IsFalse(content.IsDisposed);
    }

    [TestMethod]
    public void ObjectResourceKeysAndStaticBorrowedSourcesAreObservedWithoutParsing()
    {
        using var target = new DrawingTextBlock(); var key = new object();
        target.Resources[key] = Brushes.Red;
        using var style = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
            [new DrawingStyleSetter(DrawingTextBlock.ForegroundProperty, new DrawingStyleResourceReference(key))])]).Attach(target);
        Assert.AreSame(Brushes.Red, target.Foreground); target.Resources[key] = Brushes.Blue; Assert.AreSame(Brushes.Blue, target.Foreground);
        var model = new Model();
        var factory = DrawingStyleBinding.ResourceSource(new DrawingBindingResourceSource((object)model, typeof(Model)), null,
            new DrawingBindingPathSegment(typeof(Model), source => ((Model)source).Label, nameof(Model.Label)));
        using var binding = BindableValueSubscription.Attach(target, DrawingTextBlock.TextProperty, factory, BindableValuePriority.Style);
        model.Label = "static source"; Assert.AreEqual("static source", target.Text);
    }

    [TestMethod]
    public void ThemePartTriggersOverrideTemplateDefaultsButPreserveLocalOverrides()
    {
        using var button = new DrawingButton { Background = Brushes.White };
        DrawingPanel? part = null;
        var template = new DrawingControlTemplate(_ => part = new DrawingPanel(),
            context => context.Bind(part!, DrawingElement.BackgroundProperty, DrawingElement.BackgroundProperty));
        button.Theme = new DrawingControlTheme(typeof(DrawingButton), new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPanel>().TemplateOf(
                DrawingStyleSelector.Scope.And(DrawingStyleSelector.ForClass("active"))),
                [new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Red)], BindableValuePriority.StyleTrigger)]), template);
        Assert.AreSame(Brushes.White, part!.Background);
        button.StyleClasses.Add("active"); Assert.AreSame(Brushes.Red, part.Background);
        part.Background = Brushes.Green; button.StyleClasses.Remove("active"); Assert.AreSame(Brushes.Green, part.Background);
        part.ClearValue(DrawingElement.BackgroundProperty); Assert.AreSame(Brushes.White, part.Background);
    }

    [TestMethod]
    public void SharedSampleUsesCompiledThreeSlotTemplateAndPartStateBindings()
    {
        using var scene = new DrawingScene(null);
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        using var page = new MicroSugar.Mxui.RenderSample.RenderSampleControlLibrary(); scene.Children.Add(page);
        page.Measure(640, 560); page.Arrange(new Rect(0, 0, 640, 560));
        var button = page.TemplateDemo;
        var chrome = (DrawingBorder)button.TemplateRoot!;
        var slots = ((DrawingGrid)chrome.Child!).Children.OfType<DrawingContentPresenter>().ToArray();
        Assert.AreEqual(3, slots.Length); Assert.AreEqual("Static XAML / three slots / hover part style", ((DrawingTextBlock)slots[1].PresentedContent!).Text);
        var normal = chrome.Background; button.OnPointerEntered();
        Assert.AreEqual(MicroSugar.Mxui.RenderSample.RenderSamplePalette.Current.Accent, chrome.Background);
        page.LocalDark.IsChecked = true;
        Assert.AreEqual(MicroSugar.Mxui.RenderSample.RenderSamplePalette.Current.Accent, chrome.Background);
        button.OnPointerExited(); Assert.AreSame(button.Background, chrome.Background);
        Assert.AreNotSame(normal, chrome.Background); // The local theme variant changed its surface token without replacing the template.
        Assert.AreEqual(1, page.Choices.SelectedIndex);
        page.Choices.SelectedIndex = 2; Assert.AreEqual(2, page.Model.SelectedChoiceIndex);
    }
}
