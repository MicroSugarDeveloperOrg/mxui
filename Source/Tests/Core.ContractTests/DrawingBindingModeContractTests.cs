using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingBindingModeContractTests
{
    private sealed class Model : INotifyPropertyChanged
    {
        private string? _caption;
        public int PropertyChangedSubscriberCount => PropertyChanged?.GetInvocationList().Length ?? 0;
        public string? Caption
        {
            get => _caption;
            set
            {
                _caption = value?.ToUpperInvariant();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Caption)));
            }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private static DrawingBindingPathSegment CaptionPath() =>
        new(typeof(Model), static source => ((Model)source).Caption, nameof(Model.Caption),
            static (source, value) => ((Model)source).Caption = (string?)value);

    private static DrawingBindingValueOptions Options(BindingMode mode) =>
        new(false, null, false, null, mode: mode);

    private sealed class Counter : INotifyPropertyChanged
    {
        private int _count;
        public int Count { get => _count; set { _count = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    // The converter the compiler writes for <TextBox Text="{Binding Count, Mode=TwoWay}"/> on an int (standard implicit text).
    [TestMethod]
    public void ImplicitTextBindingRoundTripsAndReportsUnparsableInput()
    {
        using var panel = new DrawingPanel();
        using var text = new DrawingTextBlock();
        panel.Children.Add(text);
        var model = new Counter { Count = 5 };
        panel.DataContext = model;
        text.SetDataContextBinding(DrawingTextBlock.TextProperty,
            new DrawingBindingValueOptions(false, null, false, null,
                new DrawingBindingValueConverter(static value => BindingText.Format(value), static value => BindingText.ParseInteger(value, false)), mode: BindingMode.TwoWay),
            new DrawingBindingPathSegment(typeof(Counter), static source => ((Counter)source).Count, nameof(Counter.Count), static (source, value) => ((Counter)source).Count = (int)value!));
        Assert.AreEqual("5", text.Text);
        text.Text = "12";
        Assert.AreEqual(12, model.Count);
        Assert.AreEqual(0, text.ValidationErrors.Count);
        text.Text = "abc";
        Assert.AreEqual(12, model.Count, "Unparsable text does not update the source.");
        Assert.AreEqual(1, text.ValidationErrors.Count, "It is reported as a validation error.");
        text.Text = "7";
        Assert.AreEqual(7, model.Count); Assert.AreEqual(0, text.ValidationErrors.Count);
    }

    [TestMethod]
    public void DataContextTwoWayWritesCurrentSourceAndReconcilesNormalization()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        var first = new Model { Caption = "first" };
        panel.DataContext = first;
        button.SetDataContextBinding(DrawingButton.ContentProperty, Options(BindingMode.TwoWay), CaptionPath());
        Assert.AreEqual("FIRST", button.Content);
        first.Caption = "source";
        Assert.AreEqual("SOURCE", button.Content);
        button.Content = "edit";
        Assert.AreEqual("EDIT", first.Caption);
        Assert.AreEqual("EDIT", button.Content);

        var second = new Model { Caption = "second" };
        panel.DataContext = second;
        button.Content = "new";
        Assert.AreEqual("NEW", second.Caption);
        Assert.AreEqual("EDIT", first.Caption);
        button.ClearBinding(DrawingButton.ContentProperty);
        button.Content = "detached";
        Assert.AreEqual("NEW", second.Caption);
    }

    [TestMethod]
    public void DataContextOneTimeFreezesInitialValueAndReleasesSubscriptions()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        button.SetStyleValue(DrawingButton.ContentProperty, "style");
        var first = new Model { Caption = "first" };
        panel.DataContext = first;
        button.SetDataContextBinding(DrawingButton.ContentProperty, Options(BindingMode.OneTime), CaptionPath());
        Assert.AreEqual("FIRST", button.Content);
        Assert.AreEqual(0, first.PropertyChangedSubscriberCount);
        first.Caption = "later";
        panel.DataContext = new Model { Caption = "new" };
        Assert.AreEqual("FIRST", button.Content);
        button.ClearBinding(DrawingButton.ContentProperty);
        Assert.AreEqual("style", button.Content);
    }

    [TestMethod]
    public void TreeSourceTwoWayAndOneTimeRespectMode()
    {
        using var panel = new DrawingPanel();
        using var source = new DrawingButton { Content = "first" };
        using var target = new DrawingButton();
        panel.Children.Add(source);
        panel.Children.Add(target);
        var names = new DrawingNameScope();
        DrawingTree.SetNameScope(panel, names);
        names.Register("source", source);
        target.SetSourceBinding(DrawingButton.ContentProperty,
            DrawingSourceReference.ElementName("source"),
            static element => ((DrawingButton)element).Content, nameof(DrawingButton.Content),
            Options(BindingMode.TwoWay),
            static (element, value) => ((DrawingButton)element).Content = (string?)value);
        Assert.AreEqual("first", target.Content);
        target.Content = "edited";
        Assert.AreEqual("edited", source.Content);
        source.Content = "source";
        Assert.AreEqual("source", target.Content);
        target.ClearBinding(DrawingButton.ContentProperty);
        target.SetSourceBinding(DrawingButton.ContentProperty,
            DrawingSourceReference.ElementName("source"),
            static element => ((DrawingButton)element).Content, nameof(DrawingButton.Content),
            Options(BindingMode.OneTime));
        source.Content = "later";
        Assert.AreEqual("source", target.Content);
    }

    [TestMethod]
    public void TemplateTwoWayWritesModelAndOneTimeFreezesProvider()
    {
        using var owner = new DrawingTemplatedControl();
        var model = new Model { Caption = "first" };
        owner.DataContext = model;
        owner.Template = new DrawingControlTemplate(_ => new DrawingButton(), context =>
            context.BindDataContext((DrawingButton)context.Root, DrawingButton.ContentProperty,
                Options(BindingMode.TwoWay), CaptionPath()));
        var part = (DrawingButton)owner.TemplateRoot!;
        Assert.AreEqual("FIRST", part.Content);
        part.Content = "edit";
        Assert.AreEqual("EDIT", model.Caption);
        part.ClearValue(DrawingButton.ContentProperty);
        Assert.AreEqual("EDIT", part.Content);
        owner.Template = new DrawingControlTemplate(_ => new DrawingButton(), context =>
            context.BindDataContext((DrawingButton)context.Root, DrawingButton.ContentProperty,
                Options(BindingMode.OneTime), CaptionPath()));
        var snapshot = (DrawingButton)owner.TemplateRoot!;
        model.Caption = "changed";
        Assert.AreEqual("EDIT", snapshot.Content);
        owner.Template = null;
        Assert.IsTrue(snapshot.IsDisposed);
    }

    [TestMethod]
    public void TextEditedThroughTemplateTracksLaterSourceChanges()
    {
        using var owner = new DrawingContentControl();
        var model = new Model { Caption = "first" };
        owner.DataContext = model;
        owner.Template = new DrawingControlTemplate(_ => new DrawingTextBox(), context =>
            context.BindDataContext((DrawingTextBox)context.Root, DrawingTextBox.TextProperty,
                Options(BindingMode.TwoWay), CaptionPath()));

        var editor = (DrawingTextBox)owner.TemplateRoot!;
        Assert.IsTrue(editor.SetSemanticText("edit"));
        Assert.AreEqual("EDIT", model.Caption);
        model.Caption = "changed";
        Assert.AreEqual("CHANGED", editor.Text);
        Assert.AreEqual(ValueSource.Template, editor.GetValueSource(DrawingTextBox.TextProperty));

        editor.Text = "local";
        model.Caption = "new source";
        Assert.AreEqual("local", editor.Text);
    }

    [TestMethod]
    public void TwoWayRejectsMissingWriterAndIrreversibleFormatting()
    {
        using var button = new DrawingButton();
        Assert.ThrowsExactly<ArgumentException>(() => button.SetDataContextBinding(
            DrawingButton.ContentProperty, Options(BindingMode.TwoWay),
            new DrawingBindingPathSegment(typeof(Model), static source => ((Model)source).Caption,
                nameof(Model.Caption))));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingBindingValueOptions(
            false, null, false, null, stringFormat: "{0}", mode: BindingMode.TwoWay));
    }

    [TestMethod]
    public void OneTimeWaitsForFirstResolvedContextThenUnsubscribes()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        button.SetDataContextBinding(DrawingButton.ContentProperty,
            new DrawingBindingValueOptions(true, "waiting", false, null, mode: BindingMode.OneTime), CaptionPath());
        Assert.AreEqual("waiting", button.Content);
        var model = new Model { Caption = "first" };
        panel.DataContext = model;
        Assert.AreEqual("FIRST", button.Content);
        Assert.AreEqual(0, model.PropertyChangedSubscriberCount);
        model.Caption = "later";
        Assert.AreEqual("FIRST", button.Content);
    }

    [TestMethod]
    public void OneWayToSourcePushesTargetOnAttachAndPathReplacementButNeverReadsLeaf()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton { Content = "initial" };
        panel.Children.Add(button);
        var first = new Model { Caption = "source" };
        panel.DataContext = first;
        button.SetDataContextBinding(DrawingButton.ContentProperty, Options(BindingMode.OneWayToSource),
            new DrawingBindingPathSegment(typeof(Model), static _ => throw new InvalidOperationException("Leaf read"),
                nameof(Model.Caption), static (source, value) => ((Model)source).Caption = (string?)value));
        Assert.AreEqual("INITIAL", first.Caption);
        Assert.AreEqual("initial", button.Content);
        Assert.AreEqual(0, first.PropertyChangedSubscriberCount);
        first.Caption = "external";
        Assert.AreEqual("initial", button.Content);
        button.Content = "edited";
        Assert.AreEqual("EDITED", first.Caption);
        var second = new Model();
        panel.DataContext = second;
        Assert.AreEqual("EDITED", second.Caption);
        button.ClearBinding(DrawingButton.ContentProperty);
        button.Content = "detached";
        Assert.AreEqual("EDITED", second.Caption);
    }

    [TestMethod]
    public void ReversibleConverterWritesBackWithParameter()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        var model = new Model { Caption = "first" };
        panel.DataContext = model;
        var converter = new DrawingBindingValueConverter(
            static (value, parameter) => $"{parameter}{value}",
            static (value, parameter) => ((string?)value)?.Substring(((string)parameter!).Length));
        var options = new DrawingBindingValueOptions(false, null, false, null, converter,
            true, "prefix:", mode: BindingMode.TwoWay);
        button.SetDataContextBinding(DrawingButton.ContentProperty, options, CaptionPath());
        Assert.AreEqual("prefix:FIRST", button.Content);
        button.Content = "prefix:second";
        Assert.AreEqual("SECOND", model.Caption);
        Assert.AreEqual("prefix:SECOND", button.Content);
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingBindingValueOptions(false, null, false, null,
            new DrawingBindingValueConverter(static value => value), mode: BindingMode.TwoWay));
    }

    [TestMethod]
    public void TreeSourceOnlyBindingWritesWithoutReadingOrFollowingSourceValue()
    {
        using var panel = new DrawingPanel();
        using var source = new DrawingButton { Content = "source" };
        using var target = new DrawingButton { Content = "target" };
        panel.Children.Add(source);
        panel.Children.Add(target);
        var scope = new DrawingNameScope();
        DrawingTree.SetNameScope(panel, scope);
        scope.Register("source", source);
        target.SetSourceBinding(DrawingButton.ContentProperty, DrawingSourceReference.ElementName("source"),
            static _ => throw new InvalidOperationException("Leaf read"), nameof(DrawingButton.Content),
            Options(BindingMode.OneWayToSource),
            static (element, value) => ((DrawingButton)element).Content = (string?)value);
        Assert.AreEqual("target", source.Content);
        source.Content = "external";
        Assert.AreEqual("target", target.Content);
        target.Content = "edited";
        Assert.AreEqual("edited", source.Content);
    }

    [TestMethod]
    public void TemplateSourceOnlyBindingDoesNotInstallATemplateValue()
    {
        using var owner = new DrawingTemplatedControl();
        var model = new Model { Caption = "initial" };
        owner.DataContext = model;
        owner.Template = new DrawingControlTemplate(_ => new DrawingButton(), context =>
            context.BindDataContext((DrawingButton)context.Root, DrawingButton.ContentProperty,
                Options(BindingMode.OneWayToSource), CaptionPath()));
        var part = (DrawingButton)owner.TemplateRoot!;
        part.Content = "edit";
        Assert.AreEqual("EDIT", model.Caption);
        model.Caption = "external";
        Assert.AreEqual("edit", part.Content);
        Assert.AreNotEqual(ValueSource.Template, part.GetValueSource(DrawingButton.ContentProperty));
    }

    [TestMethod]
    public void TreeOneTimeWaitsForNamedSourceThenFreezes()
    {
        using var panel = new DrawingPanel();
        using var target = new DrawingButton();
        panel.Children.Add(target);
        var scope = new DrawingNameScope();
        DrawingTree.SetNameScope(panel, scope);
        target.SetSourceBinding(DrawingButton.ContentProperty, DrawingSourceReference.ElementName("late"),
            static element => ((DrawingButton)element).Content, nameof(DrawingButton.Content),
            new DrawingBindingValueOptions(true, "waiting", false, null, mode: BindingMode.OneTime));
        Assert.AreEqual("waiting", target.Content);
        using var source = new DrawingButton { Content = "resolved" };
        panel.Children.Add(source);
        scope.Register("late", source);
        Assert.AreEqual("resolved", target.Content);
        source.Content = "changed";
        Assert.AreEqual("resolved", target.Content);
    }

    [TestMethod]
    public void SourceOnlyReverseConverterWaitsForDynamicParameter()
    {
        using var panel = new DrawingPanel();
        using var target = new DrawingButton { Content = "Prevalue" };
        panel.Children.Add(target);
        var model = new Model { Caption = "old" };
        panel.DataContext = model;
        var converter = new DrawingBindingValueConverter(
            static (value, parameter) => $"{parameter}{value}",
            static (value, parameter) => ((string?)value)?.Substring(((string)parameter!).Length));
        target.SetDataContextBinding(DrawingButton.ContentProperty,
            new DrawingBindingValueOptions(false, null, false, null, converter, true,
                new DrawingBindingDynamicResource("prefix", typeof(string)), mode: BindingMode.OneWayToSource),
            CaptionPath());
        Assert.AreEqual("OLD", model.Caption);
        panel.Resources["prefix"] = "Pre";
        Assert.AreEqual("VALUE", model.Caption);
        panel.Resources["prefix"] = "P";
        target.Content = "Pnext";
        Assert.AreEqual("NEXT", model.Caption);
    }

    [TestMethod]
    public void OneTimeWaitsForRequiredDynamicConverterParameter()
    {
        using var panel = new DrawingPanel();
        using var target = new DrawingButton();
        panel.Children.Add(target);
        var model = new Model { Caption = "first" };
        panel.DataContext = model;
        target.SetDataContextBinding(DrawingButton.ContentProperty,
            new DrawingBindingValueOptions(false, null, false, null,
                new DrawingBindingValueConverter(static (value, parameter) => $"{parameter}{value}"),
                true, new DrawingBindingDynamicResource("prefix", typeof(string)), mode: BindingMode.OneTime),
            CaptionPath());
        Assert.IsNull(target.Content);
        panel.Resources["prefix"] = "Pre";
        Assert.AreEqual("PreFIRST", target.Content);
        Assert.AreEqual(0, model.PropertyChangedSubscriberCount);
        model.Caption = "later";
        panel.Resources["prefix"] = "Other";
        Assert.AreEqual("PreFIRST", target.Content);
    }

    [TestMethod]
    public void StaticExternalSourceCapturesFirstResourceIdentityWithoutOwningIt()
    {
        using var panel = new DrawingPanel();
        using var target = new DrawingButton();
        panel.Children.Add(target);
        var first = new Model { Caption = "first" };
        panel.Resources["vm"] = first;
        target.SetResourceSourceBinding(DrawingButton.ContentProperty,
            new DrawingBindingResourceSource("vm", typeof(Model)), null, CaptionPath());
        Assert.AreEqual("FIRST", target.Content);
        var second = new Model { Caption = "second" };
        panel.Resources["vm"] = second;
        first.Caption = "retained";
        Assert.AreEqual("RETAINED", target.Content);
        second.Caption = "ignored";
        Assert.AreEqual("RETAINED", target.Content);
        target.ClearBinding(DrawingButton.ContentProperty);
        Assert.AreEqual(0, first.PropertyChangedSubscriberCount);
        first.Caption = "still available";
        Assert.AreEqual("STILL AVAILABLE", first.Caption);
    }

    [TestMethod]
    public void DynamicExternalSourceFollowsScopeAndWritesCurrentObject()
    {
        using var firstPanel = new DrawingPanel();
        using var secondPanel = new DrawingPanel();
        using var target = new DrawingButton();
        var first = new Model { Caption = "first" };
        var second = new Model { Caption = "second" };
        firstPanel.Resources["vm"] = first;
        secondPanel.Resources["vm"] = second;
        firstPanel.Children.Add(target);
        target.SetResourceSourceBinding(DrawingButton.ContentProperty,
            new DrawingBindingResourceSource("vm", typeof(Model), isDynamic: true),
            Options(BindingMode.TwoWay), CaptionPath());
        Assert.AreEqual("FIRST", target.Content);
        DrawingTree.MoveVisual(target, secondPanel.Children, 0);
        Assert.AreEqual("SECOND", target.Content);
        Assert.AreEqual(0, first.PropertyChangedSubscriberCount);
        target.Content = "edit";
        Assert.AreEqual("EDIT", second.Caption);
        secondPanel.Resources.Remove("vm");
        target.Content = "disconnected";
        Assert.AreEqual("EDIT", second.Caption);
        secondPanel.Resources["vm"] = first;
        Assert.AreEqual("FIRST", target.Content);
        target.ClearBinding(DrawingButton.ContentProperty);
        Assert.AreEqual(0, first.PropertyChangedSubscriberCount);
        Assert.AreEqual(0, second.PropertyChangedSubscriberCount);
    }

    [TestMethod]
    public void ExternalSourceOneTimeWaitsAndRejectsWrongRuntimeType()
    {
        using var panel = new DrawingPanel();
        using var target = new DrawingButton();
        panel.Children.Add(target);
        target.SetResourceSourceBinding(DrawingButton.ContentProperty,
            new DrawingBindingResourceSource("vm", typeof(Model), isDynamic: true),
            new DrawingBindingValueOptions(true, "waiting", false, null, mode: BindingMode.OneTime),
            CaptionPath());
        Assert.AreEqual("waiting", target.Content);
        var model = new Model { Caption = "first" };
        panel.Resources["vm"] = model;
        Assert.AreEqual("FIRST", target.Content);
        Assert.AreEqual(0, model.PropertyChangedSubscriberCount);
        panel.Resources["vm"] = new Model { Caption = "second" };
        Assert.AreEqual("FIRST", target.Content);
        target.ClearBinding(DrawingButton.ContentProperty);
        panel.Resources["vm"] = "wrong";
        Assert.ThrowsExactly<InvalidOperationException>(() => target.SetResourceSourceBinding(
            DrawingButton.ContentProperty, new DrawingBindingResourceSource("vm", typeof(Model)),
            null, CaptionPath()));
        Assert.AreEqual(0, model.PropertyChangedSubscriberCount);
    }
}
