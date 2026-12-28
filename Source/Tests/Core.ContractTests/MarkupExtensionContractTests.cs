using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.Markups;
using MicroSugar.Mxui.Localization;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class MarkupExtensionContractTests
{
    private sealed class Stream : IBindableValueSource
    {
        private event Action<bool, object?>? Changed;
        public object? Value { get; set; } = "First";
        public int Subscribers { get; private set; }
        public IDisposable Subscribe(Action<bool, object?> publish)
        {
            publish(true, Value); Changed += publish; Subscribers++;
            return new Cleanup(() => { Changed -= publish; Subscribers--; });
        }
        public void Publish(bool hasValue, object? value) => Changed?.Invoke(hasValue, value);
    }
    private sealed class Cleanup(Action cleanup) : IDisposable
    {
        private Action? _cleanup = cleanup;
        public void Dispose() { var action = _cleanup; _cleanup = null; action?.Invoke(); }
    }
    private sealed class Extension(object? value) : MarkupExtension
    { public override object? ProvideValue(IServiceProvider serviceProvider) => value; }
    private sealed class BindableExtension : BindableObject, IMarkupExtension
    {
        public static readonly BindableProperty<BindableExtension, object?> ValueProperty =
            BindableProperty<BindableExtension, object?>.Create(nameof(Value), null);
        public object? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
        object? IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => Value;
    }
    private static MarkupValueFactory Factory(object? value) => new(_ => new Extension(value));

    [TestMethod]
    public void InterfaceOnlyBindableExtensionsSupportFactoriesNestedAndClrValues()
    {
        using var button = new DrawingButton();
        IMarkupExtension extension = new BindableExtension { Value = "Interface" };
        var context = new MarkupContext(button, DrawingButton.ContentProperty);
        var factory = new MarkupValueFactory(_ => extension);
        Assert.AreSame(extension, factory.Create(context));
        Assert.AreEqual("Interface", MarkupRuntime.Value<string>(extension, context));
        Assert.AreEqual("Interface", MarkupRuntime.ClrValue<string>(extension, button, "Content"));
        Assert.AreEqual("Interface", MarkupRuntime.ClrFactoryValue<string>(factory, button, "Content"));
        BindableValueSubscription.ApplyLocal(button, DrawingButton.ContentProperty, factory);
        Assert.AreEqual("Interface", button.Content);
        var stream = new Stream();
        var liveFactory = new MarkupValueFactory(_ => new BindableExtension { Value = stream });
        using (BindableValueSubscription.Attach(button, DrawingButton.ContentProperty, liveFactory, BindableValuePriority.Style))
        {
            button.ClearValue(DrawingButton.ContentProperty);
            Assert.AreEqual("First", button.Content);
            stream.Publish(true, "Updated"); Assert.AreEqual("Updated", button.Content);
        }
        Assert.AreEqual(0, stream.Subscribers);
        Assert.IsInstanceOfType<IMarkupExtension>(new Extension(null));
    }

    private sealed class PlainTarget : BindableObject
    {
        public static readonly BindableProperty<PlainTarget, string?> TextProperty =
            BindableProperty<PlainTarget, string?>.Create("Text", null);
    }

    [TestMethod]
    public void NativeBindableFoundationDoesNotRequireDrawingOrReverseLibraryReferences()
    {
        var target = new PlainTarget(); var stream = new Stream();
        BindableValueSubscription.ApplyLocal(target, PlainTarget.TextProperty, Factory(stream));
        Assert.AreEqual("First", target.GetValue(PlainTarget.TextProperty));
        stream.Publish(true, "Native"); Assert.AreEqual("Native", target.GetValue(PlainTarget.TextProperty));
        target.ClearBinding(PlainTarget.TextProperty); Assert.AreEqual(0, stream.Subscribers);
        Assert.IsFalse(typeof(BindableObject).Assembly.GetReferencedAssemblies().Any(assembly => assembly.Name == "Mxui.Markups"));
        Assert.IsFalse(typeof(DrawingElement).Assembly.GetReferencedAssemblies().Any(assembly => assembly.Name == "Mxui.Markups"));
    }

    [TestMethod]
    public void LocalExpressionsReleaseWhenClearedOrDisposed()
    {
        using var button = new DrawingButton();
        var stream = new Stream();
        BindableValueSubscription.ApplyLocal(button, DrawingButton.ContentProperty, Factory(stream));
        Assert.AreEqual("First", button.Content);
        stream.Publish(true, "Second"); Assert.AreEqual("Second", button.Content);
        button.ClearBinding(DrawingButton.ContentProperty);
        Assert.AreEqual(0, stream.Subscribers);
        button.Content = "Local";
        stream.Publish(true, "Stale"); Assert.AreEqual("Local", button.Content);
        BindableValueSubscription.ApplyLocal(button, DrawingButton.ContentProperty, Factory(stream));
        button.Dispose(); Assert.AreEqual(0, stream.Subscribers);
        Assert.ThrowsExactly<ObjectDisposedException>(() => BindableValueSubscription.ApplyLocal(button,
            DrawingButton.ContentProperty, new MarkupValueFactory(_ => new ResourceExtension("caption") { IsDynamic = true })));
    }

    [TestMethod]
    public void InvalidReplacementPreservesExistingLocalBinding()
    {
        using var button = new DrawingButton();
        var old = new Stream { Value = 12d };
        BindableValueSubscription.ApplyLocal(button, DrawingElement.WidthProperty, Factory(old));
        Assert.ThrowsExactly<ArgumentException>(() => BindableValueSubscription.ApplyLocal(button,
            DrawingElement.WidthProperty, Factory(new Stream { Value = "Wrong" })));
        old.Publish(true, 18d); Assert.AreEqual(18d, button.Width);
        Assert.AreEqual(1, old.Subscribers);
    }

    [TestMethod]
    public void SharedStylesCreatePerTargetFactoriesAndUnsubscribeWhenUnmatched()
    {
        using var first = new DrawingButton(); using var second = new DrawingButton();
        first.StyleClasses.Add("marked"); second.StyleClasses.Add("marked");
        var streams = new List<Stream>();
        var factory = new MarkupValueFactory(services =>
        {
            Assert.IsNotNull(services.GetService(typeof(IProvideValueTarget)));
            var stream = new Stream(); streams.Add(stream); return new Extension(stream);
        });
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForClass("marked"),
            [new DrawingStyleSetter(DrawingButton.ContentProperty, factory)])]);
        using var a = sheet.Attach(first); using var b = sheet.Attach(second);
        Assert.AreEqual(2, streams.Count);
        first.StyleClasses.Add("other"); Assert.AreEqual(2, streams.Count);
        first.Content = "Local"; streams[0].Publish(true, "Hidden"); Assert.AreEqual("Local", first.Content);
        first.ClearValue(DrawingButton.ContentProperty); Assert.AreEqual("Hidden", first.Content);
        first.StyleClasses.Remove("marked"); Assert.AreEqual(0, streams[0].Subscribers);
        Assert.IsNull(first.Content); Assert.AreEqual(1, streams[1].Subscribers);
        second.Dispose(); Assert.AreEqual(0, streams[1].Subscribers);
    }

    [TestMethod]
    public void TemplateFactoriesRespectPriorityAndWithdrawEvenWhenInitializationFails()
    {
        using var owner = new DrawingTemplatedControl();
        var stream = new Stream();
        var template = new DrawingControlTemplate(_ => new DrawingButton(), context =>
            context.SetFactory((DrawingButton)context.Root, DrawingButton.ContentProperty, Factory(stream)));
        owner.Template = template; var part = (DrawingButton)owner.TemplateRoot!;
        part.SetStyleValue(DrawingButton.ContentProperty, "Style");
        Assert.AreEqual("First", part.Content);
        stream.Publish(false, null); Assert.AreEqual("Style", part.Content);
        stream.Publish(true, "Updated"); Assert.AreEqual("Updated", part.Content);
        owner.Template = null; Assert.AreEqual(0, stream.Subscribers); Assert.AreEqual("Style", part.Content);
        var failed = new DrawingControlTemplate(_ => new DrawingButton(), context =>
        {
            context.SetFactory((DrawingButton)context.Root, DrawingButton.ContentProperty, Factory(stream));
            throw new InvalidOperationException("fail");
        });
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Template = failed);
        Assert.AreEqual(0, stream.Subscribers);
    }

    [TestMethod]
    public void DynamicResourcesTrackAncestryNullMissingAndThemeChanges()
    {
        using var first = new DrawingPanel(); using var second = new DrawingPanel(); using var button = new DrawingButton();
        first.Resources["caption"] = "First"; second.Resources["caption"] = "Second";
        first.Children.Add(button); button.SetStyleValue(DrawingButton.ContentProperty, "Fallback");
        var factory = new MarkupValueFactory(_ => new ResourceExtension("caption") { IsDynamic = true });
        using var lease = BindableValueSubscription.Attach(button, DrawingButton.ContentProperty, factory, BindableValuePriority.Template);
        Assert.AreEqual("First", button.Content);
        first.Resources["caption"] = null; Assert.IsNull(button.Content);
        first.Resources.Remove("caption"); Assert.AreEqual("Fallback", button.Content);
        first.Children.Remove(button); second.Children.Add(button); Assert.AreEqual("Second", button.Content);
        second.Resources.ThemeDictionaries["dark"] = new DrawingResourceDictionary { ["caption"] = "Dark" };
        second.RequestedThemeVariant = ThemeVariant.Dark; Assert.AreEqual("Dark", button.Content);
        lease.Dispose(); second.Resources["caption"] = "Stale"; Assert.AreEqual("Fallback", button.Content);
    }

    [TestMethod]
    public void ContextServicesAndNestedValuesAreTypedWithoutReflection()
    {
        using var root = new DrawingPanel(); using var button = new DrawingButton(); root.Children.Add(button);
        root.Resources["caption"] = "Resource";
        var context = new MarkupContext(button, DrawingButton.ContentProperty);
        Assert.AreSame(root, ((IRootObjectProvider)context.GetService(typeof(IRootObjectProvider))!).RootObject);
        Assert.AreSame(button, ((IProvideValueTarget)context.GetService(typeof(IProvideValueTarget))!).TargetObject);
        Assert.AreEqual("Resource", MarkupRuntime.Value<string>(new ResourceExtension("caption"), context));
        Assert.ThrowsExactly<InvalidOperationException>(() => MarkupRuntime.Value<object>(new Extension(new Stream()), context));
        Assert.ThrowsExactly<ArgumentException>(() => MarkupRuntime.Value<double>(new Extension("Wrong"), context));
    }

    [TestMethod]
    public void ColumnPropertyResourcesBorrowTheGridAndRespectRemovalDuringPublication()
    {
        using var panel = new DrawingPanel();
        var grid = new DrawingDataGrid();
        panel.Children.Add(grid);
        var column = new DrawingDataGridTextColumn();
        grid.Columns.Add(column);
        panel.Resources["header"] = "Owner";
        BindableValueSubscription.ApplyLocal(column, DrawingDataGridColumn.HeaderProperty,
            DrawingStyleValueFactory.DynamicResource("header"));
        Assert.AreEqual("Owner", column.Header);

        column.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DrawingDataGridColumn.Header) && column.Header == "Remove") grid.Columns.Remove(column);
        };
        panel.Resources["header"] = "Remove";
        Assert.AreEqual(0, grid.Columns.Count);
        panel.Resources["header"] = "Later";
        Assert.IsNull(column.Header);
    }

    [TestMethod]
    public void ColumnPropertyBindingUsesGridDataContextAcrossReload()
    {
        using var grid = new DrawingDataGrid { DataContext = "First" };
        var column = new DrawingDataGridTextColumn();
        grid.Columns.Add(column);
        grid.OnLoaded();
        BindableValueSubscription.ApplyLocal(column, DrawingDataGridColumn.HeaderProperty,
            DrawingStyleBinding.DataContext(null, new DrawingBindingPathSegment(typeof(string), static value => value, ".")));
        Assert.AreEqual("First", column.Header);
        grid.DataContext = "Second";
        Assert.AreEqual("Second", column.Header);
        grid.OnUnloaded();
        grid.DataContext = "Third";
        Assert.IsNull(column.Header);
        grid.OnLoaded();
        Assert.AreEqual("Third", column.Header);
    }

    [TestMethod]
    public void InlineMarkupCanResolveTheTextBlocksResources()
    {
        using var target = new DrawingTextBlock();
        var run = new DrawingRun();
        target.Inlines.Add(run);
        target.Resources["caption"] = "Scoped";
        var context = new MarkupContext(run, DrawingRun.TextProperty, target);
        Assert.IsTrue(context.TryFindResource("caption", out var value));
        Assert.AreEqual("Scoped", value);
    }

    [TestMethod]
    public void SharedRenderSampleExercisesOptionalLibraryAndResourceUpdates()
    {
        using var page = new RenderSampleControlLibrary();
        var heading = (DrawingTextBlock)page.LibraryPanel.Children[0];
        StringAssert.StartsWith(heading.Text!, "Markup / ");
        var before = heading.Foreground;
        page.LocalDark.IsChecked = true;
        Assert.AreNotSame(before, heading.Foreground);
    }
}
