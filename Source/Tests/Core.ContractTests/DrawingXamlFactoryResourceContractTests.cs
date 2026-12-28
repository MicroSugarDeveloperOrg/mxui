using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingXamlFactoryResourceContractTests
{
    private static readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> Objects =
        new Dictionary<string, DrawingXamlObjectSymbol>
        {
            ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel",
                DrawingXamlContentKind.Children, []),
            ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton",
                DrawingXamlContentKind.None, []),
            ["DrawingContentControl"] = new("global::MicroSugar.Mxui.DrawControls.DrawingContentControl",
                DrawingXamlContentKind.None, [])
        };

    private static readonly IReadOnlyDictionary<string, DrawingCssPropertySymbol> Properties =
        new Dictionary<string, DrawingCssPropertySymbol>();

    private static readonly IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol> Factories =
        new Dictionary<string, DrawingXamlFactoryResourceSymbol>
        {
            ["ButtonTheme"] = new("global::MicroSugar.Mxui.DrawControls.DrawingControlTheme",
                "global::Example.GeneratedButtonTheme.Create")
        };

    [TestMethod]
    public void ObjectTreeEmitsTypedFactoryAndTypeResourceKey()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources>
                <FactoryResource x:Key="{x:Type DrawingButton}" Factory="ButtonTheme" />
              </DrawingPanel.Resources>
              <DrawingButton />
            </DrawingPanel>
            """;
        var source = DrawingXamlObjectCompiler.Compile(xaml, "Example", "Factory", Objects, Properties,
            resourceFactories: Factories);
        StringAssert.Contains(source, "DrawingTree.AddGeneratedSharedResource(");
        StringAssert.Contains(source, "typeof(global::MicroSugar.Mxui.DrawControls.DrawingButton)");
        StringAssert.Contains(source, "global::System.Func<global::MicroSugar.Mxui.DrawControls.DrawingControlTheme>");
        StringAssert.Contains(source, "global::Example.GeneratedButtonTheme.Create");
    }

    [TestMethod]
    public void TemplateFactoryResourceUsesTemplateLifetime()
    {
        const string xaml = """
            <ControlTemplate xmlns="urn:mxui:drawing-template" xmlns:d="urn:mxui:drawing"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             TargetType="DrawingContentControl">
              <d:DrawingPanel>
                <d:DrawingPanel.Resources>
                  <d:FactoryResource x:Key="{x:Type DrawingButton}" Factory="ButtonTheme" />
                </d:DrawingPanel.Resources>
                <d:DrawingButton />
              </d:DrawingPanel>
            </ControlTemplate>
            """;
        var source = DrawingXamlTemplateCompiler.Compile(xaml, "Example", "Factory", Objects, Properties,
            resourceFactories: Factories);
        StringAssert.Contains(source, "context.AddResource(");
        StringAssert.Contains(source, "typeof(global::MicroSugar.Mxui.DrawControls.DrawingButton)");
    }

    [TestMethod]
    public void RejectsUnknownFactoryAndTypeWithOriginalLine()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources>
                <FactoryResource x:Key="{x:Type DrawingButton}" Factory="Unknown" />
              </DrawingPanel.Resources>
            </DrawingPanel>
            """;
        var error = Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml, "Example", "Factory", Objects, Properties, resourceFactories: Factories));
        StringAssert.Contains(error.Message, "line 3");
        StringAssert.Contains(error.Message, "Unknown or invalid factory resource symbol");
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace("Factory=\"Unknown\"", "Factory=\"ButtonTheme\"", StringComparison.Ordinal)
                .Replace("x:Type DrawingButton", "x:Type Missing", StringComparison.Ordinal),
            "Example", "Factory", Objects, Properties, resourceFactories: Factories));
    }

    [TestMethod]
    public void RejectsDuplicateTypeKeyAndMalformedEntry()
    {
        const string xaml = """
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingPanel.Resources>
                <FactoryResource x:Key="{x:Type DrawingButton}" Factory="ButtonTheme" />
                <FactoryResource x:Key="{x:Type DrawingButton }" Factory="ButtonTheme" />
              </DrawingPanel.Resources>
            </DrawingPanel>
            """;
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml, "Example", "Factory", Objects, Properties, resourceFactories: Factories));
        Assert.ThrowsExactly<FormatException>(() => DrawingXamlObjectCompiler.Compile(
            xaml.Replace(" Factory=\"ButtonTheme\"", "", StringComparison.Ordinal),
            "Example", "Factory", Objects, Properties, resourceFactories: Factories));
    }

    [TestMethod]
    public void SharedResourceLeaseRemovesOnlyItsOwnEntryAndNeverDisposesBorrowedValue()
    {
        var owner = new DrawingPanel();
        var borrowed = new TrackedResource();
        DrawingTree.AddGeneratedSharedResource(owner, "shared", borrowed);
        Assert.AreSame(borrowed, owner.Resources["shared"]);
        owner.Dispose();
        Assert.IsFalse(owner.Resources.ContainsKey("shared"));
        Assert.IsFalse(borrowed.IsDisposed);

        using var replacedOwner = new DrawingPanel();
        DrawingTree.AddGeneratedSharedResource(replacedOwner, "shared", borrowed);
        var replacement = new object();
        replacedOwner.Resources["shared"] = replacement;
        replacedOwner.Dispose();
        Assert.AreSame(replacement, replacedOwner.Resources["shared"]);
        Assert.IsFalse(borrowed.IsDisposed);
        using var element = new DrawingButton();
        using var invalidOwner = new DrawingPanel();
        Assert.ThrowsExactly<ArgumentException>(() =>
            DrawingTree.AddGeneratedSharedResource(invalidOwner, "bad", element));
    }

    [TestMethod]
    public void DuplicateSharedResourceDoesNotRemoveExistingEntryWithSameValueIdentity()
    {
        using var owner = new DrawingPanel();
        var borrowed = new TrackedResource();
        owner.Resources.Add("shared", borrowed);

        Assert.ThrowsExactly<ArgumentException>(() =>
            DrawingTree.AddGeneratedSharedResource(owner, "shared", borrowed));
        Assert.AreSame(borrowed, owner.Resources["shared"]);
        owner.Dispose();
        Assert.AreSame(borrowed, owner.Resources["shared"]);
        Assert.IsFalse(borrowed.IsDisposed);
    }

    [TestMethod]
    public void FailedResourceNotificationRollsBackSharedEntry()
    {
        using var owner = new DrawingPanel();
        using var child = new DrawingButton();
        owner.Children.Add(child);
        var borrowed = new TrackedResource();
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingTree.AddGeneratedSharedResource(owner, typeof(DrawingButton), borrowed));
        Assert.IsFalse(owner.Resources.ContainsKey(typeof(DrawingButton)));
        Assert.IsFalse(borrowed.IsDisposed);
    }

    [TestMethod]
    public void FailedTemplateInitializationWithdrawsSharedResourceWithoutDisposingProviderValue()
    {
        using var owner = new DrawingTemplatedControl();
        var borrowed = new TrackedResource();
        DrawingPanel? generatedRoot = null;
        var template = new DrawingControlTemplate(_ => generatedRoot = new DrawingPanel(), context =>
        {
            context.AddResource(context.Root, "shared", borrowed);
            throw new InvalidOperationException("Initialization failed after installing a shared resource.");
        });

        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Template = template);
        Assert.IsNull(owner.TemplateRoot);
        Assert.IsNotNull(generatedRoot);
        Assert.IsTrue(generatedRoot.IsDisposed);
        Assert.IsFalse(generatedRoot.Resources.ContainsKey("shared"));
        Assert.IsFalse(borrowed.IsDisposed);
    }

    [TestMethod]
    public void TemplateWithdrawalKeepsCallerReplacementOfSharedResource()
    {
        using var owner = new DrawingTemplatedControl();
        var borrowed = new TrackedResource();
        var replacement = new TrackedResource();
        owner.Template = new DrawingControlTemplate(_ => new DrawingPanel(), context =>
            context.AddResource(context.Root, "shared", borrowed));
        var root = (DrawingPanel)owner.TemplateRoot!;
        root.Resources["shared"] = replacement;

        owner.Template = null;
        Assert.AreSame(replacement, root.Resources["shared"]);
        Assert.IsFalse(borrowed.IsDisposed);
        Assert.IsFalse(replacement.IsDisposed);
    }

    private sealed class TrackedResource : IDisposable
    {
        public bool IsDisposed { get; private set; }
        public void Dispose() => IsDisposed = true;
    }
}
