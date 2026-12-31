using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML MultiBinding: several DataContext paths combined by StringFormat or a multi-value converter.</summary>
[TestClass]
public class DrawingMultiBindingContractTests
{
    public TestContext TestContext { get; set; } = null!;

    public sealed class Person : INotifyPropertyChanged
    {
        private string _first = "", _last = "";
        public string First { get => _first; set { _first = value; PropertyChanged?.Invoke(this, new(nameof(First))); } }
        public string Last { get => _last; set { _last = value; PropertyChanged?.Invoke(this, new(nameof(Last))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private sealed class Initials : IMultiValueConverter
    {
        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
            string.Concat(values.Select(value => value is string text && text.Length > 0 ? text[0].ToString() : "")) + parameter;
    }

    private static DrawingMultiBindingChild Child(Func<Person, string> read, string name) =>
        new(null, new DrawingBindingPathSegment(typeof(Person), source => read((Person)source), name));

    [TestMethod]
    public void MultiBindingConvertsRawTextButNotConverterOutput()
    {
        using var button = new DrawingButton { DataContext = new Person { First = "12" } };
        var child = Child(p => p.First, nameof(Person.First));
        button.SetBinding(DrawingElement.WidthProperty,
            new DrawingMultiBinding(null, null, null, true, 5d, false, null, child));
        Assert.AreEqual(12d, button.Width);
        button.SetBinding(DrawingElement.WidthProperty,
            new DrawingMultiBinding(new Initials(), null, null, true, 5d, false, null, child));
        Assert.AreEqual(5d, button.Width);
    }

    [TestMethod]
    public void StringFormatCombinesAndFollowsChanges()
    {
        using var block = new DrawingTextBlock();
        block.SetBinding(DrawingTextBlock.TextProperty, new DrawingMultiBinding(null, null, "{0} {1}", true, "(nobody)", false, null,
            Child(p => p.First, nameof(Person.First)), Child(p => p.Last, nameof(Person.Last))));
        Assert.AreEqual("(nobody)", block.Text, "Fallback until every child resolves.");
        var person = new Person { First = "Ada", Last = "Lovelace" };
        block.DataContext = person;
        Assert.AreEqual("Ada Lovelace", block.Text);
        person.Last = "Byron";
        Assert.AreEqual("Ada Byron", block.Text, "A child change recombines.");
    }

    [TestMethod]
    public void XamlMultiBindingCompiles()
    {
        const string head = """<DrawingStack xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">""";
        var formatted = TemplatePartAliasContractTests.Compile(head + """
            <DrawingTextBlock x:DataType="DrawingTextBlock"><DrawingTextBlock.Text>
              <MultiBinding StringFormat="{}{0} ({1})" FallbackValue="-"><Binding Path="Text" /><Binding Path="FontSize" /></MultiBinding>
            </DrawingTextBlock.Text></DrawingTextBlock></DrawingStack>
            """);
        TestContext.WriteLine(formatted.Code == 0 ? "" : formatted.Errors);
        Assert.AreEqual(0, formatted.Code, formatted.Errors);
        StringAssert.Contains(formatted.Generated, "new global::MicroSugar.Mxui.DrawControls.DrawingMultiBinding(null, null, \"{0} ({1})\", true, \"-\"");
        StringAssert.Contains(formatted.Generated, "new global::MicroSugar.Mxui.DrawControls.DrawingMultiBindingChild(");

        var converted = TemplatePartAliasContractTests.Compile(head + """
            <DrawingTextBlock x:DataType="DrawingTextBlock"><DrawingTextBlock.Text>
              <MultiBinding Converter="{StaticResource Initials}" ConverterParameter="."><Binding Path="Text" /><Binding Path="Text" /></MultiBinding>
            </DrawingTextBlock.Text></DrawingTextBlock></DrawingStack>
            """);
        Assert.AreEqual(0, converted.Code, converted.Errors);
        StringAssert.Contains(converted.Generated, "typeof(global::MicroSugar.Mxui.Data.IMultiValueConverter)");

        Assert.AreNotEqual(0, TemplatePartAliasContractTests.Compile(head + """
            <DrawingTextBlock x:DataType="DrawingTextBlock"><DrawingTextBlock.Text><MultiBinding><Binding Path="Text" /><Binding Path="Text" /></MultiBinding></DrawingTextBlock.Text></DrawingTextBlock></DrawingStack>
            """).Code, "Several children need a converter or a format.");
        Assert.AreNotEqual(0, TemplatePartAliasContractTests.Compile(head + """
            <DrawingTextBlock x:DataType="DrawingTextBlock"><DrawingTextBlock.Text><MultiBinding Mode="TwoWay" StringFormat="{}{0}"><Binding Path="Text" /></MultiBinding></DrawingTextBlock.Text></DrawingTextBlock></DrawingStack>
            """).Code, "MultiBinding is OneWay.");
    }

    [TestMethod]
    public void ConverterReceivesAllValuesAndTheParameter()
    {
        using var block = new DrawingTextBlock();
        block.SetBinding(DrawingTextBlock.TextProperty, new DrawingMultiBinding(new Initials(), ".", null, false, null, false, null,
            Child(p => p.First, nameof(Person.First)), Child(p => p.Last, nameof(Person.Last))));
        block.DataContext = new Person { First = "Grace", Last = "Hopper" };
        Assert.AreEqual("GH.", block.Text);
    }

    [TestMethod]
    public void WrongConvertedValueFallsBackThenClearsValidation()
    {
        var model = new Person { First = "bad" };
        using var block = new DrawingTextBlock { DataContext = model };
        block.SetDataContextBinding(DrawingTextBlock.TextProperty,
            new DrawingBindingValueOptions(true, "fallback", false, null,
                new DrawingBindingValueConverter(value => value is "bad" ? 42 : value)),
            new DrawingBindingPathSegment(typeof(Person), source => ((Person)source).First, nameof(Person.First)));
        Assert.AreEqual(DataValidationErrorKind.Conversion, block.ValidationErrors.Single().Kind);
        Assert.AreEqual("fallback", block.Text);
        model.First = "valid";
        Assert.AreEqual("valid", block.Text);
        Assert.IsFalse(block.HasValidationErrors);
    }

    private sealed class Choose : IMultiValueConverter
    {
        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
            values[0] is true ? values[1] : 42;
    }

    [TestMethod]
    [DataRow(BindableValuePriority.Style)]
    [DataRow(BindableValuePriority.Template)]
    [DataRow(BindableValuePriority.Local)]
    public void MixedSourcesCombineAndWithdrawWithTheirOwner(BindableValuePriority priority)
    {
        var model = new Person { First = "one" };
        using var block = new DrawingTextBlock { DataContext = model, IsVisible = false };
        var self = new DrawingMultiBindingChild(DrawingStyleBinding.Source(DrawingSourceReference.Self,
            element => ((DrawingTextBlock)element).IsVisible, nameof(DrawingElement.IsVisible)));
        var name = Child(p => p.First, nameof(Person.First));
        using var local = new DrawingMultiBinding(new Choose(), null, null, true, "fallback", false, null, self, name);
        using var lease = priority == BindableValuePriority.Local ? null :
            BindableValueSubscription.Attach(block, DrawingTextBlock.TextProperty,
                DrawingStyleBinding.Multi(new Choose(), null, null, true, "fallback", false, null, self, name), priority);
        if (lease is null) block.SetBinding(DrawingTextBlock.TextProperty, local);
        Assert.AreEqual("fallback", block.Text);
        Assert.AreEqual(DataValidationErrorKind.Conversion, block.ValidationErrors.Single().Kind);
        block.IsVisible = true;
        Assert.AreEqual("one", block.Text);
        Assert.IsFalse(block.HasValidationErrors);
        model.First = "two";
        Assert.AreEqual("two", block.Text);
        if (lease is null) local.Dispose(); else lease.Dispose();
        model.First = "late";
        Assert.AreNotEqual("late", block.Text);
        block.IsVisible = false;
        Assert.IsFalse(block.HasValidationErrors);
    }

    [TestMethod]
    public void NamedChildFollowsScopeAndStopsReadingWhenSelectorWithdraws()
    {
        using var root = new DrawingPanel();
        using var button = new DrawingButton { Theme = null };
        using var source = new DrawingTextBlock { Text = "one" };
        var scope = new DrawingNameScope();
        DrawingTree.SetNameScope(root, scope);
        root.Children.Add(button);
        root.Children.Add(source);
        var reads = 0;
        var child = new DrawingMultiBindingChild(DrawingStyleBinding.Source(
            DrawingSourceReference.ElementName("caption"), item => { reads++; return ((DrawingTextBlock)item).Text; },
            nameof(DrawingTextBlock.Text)));
        var recipe = DrawingStyleBinding.Multi(null, null, "{0}", true, "waiting", false, null, child);
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForClass("active"), [
                new(DrawingButton.ContentProperty, new DrawingStyleValueFactory((target, property) => recipe.Evaluate(target, property)))])]);
        using var lease = sheet.Attach(button);
        button.StyleClasses.Add("active");
        Assert.AreEqual("waiting", button.Content);
        scope.Register("caption", source);
        Assert.AreEqual("one", button.Content);
        scope.Unregister("caption", source);
        root.Children.Remove(source);
        Assert.AreEqual("waiting", button.Content);
        source.Text = "two";
        root.Children.Add(source);
        scope.Register("caption", source);
        Assert.AreEqual("two", button.Content);
        button.StyleClasses.Remove("active");
        Assert.IsNull(button.Content);
        var previous = reads;
        source.Text = "three";
        Assert.AreEqual(previous, reads);
        button.StyleClasses.Add("active");
        Assert.AreEqual("three", button.Content);
        button.Dispose();
        previous = reads;
        source.Text = "late";
        Assert.AreEqual(previous, reads);
    }
}
