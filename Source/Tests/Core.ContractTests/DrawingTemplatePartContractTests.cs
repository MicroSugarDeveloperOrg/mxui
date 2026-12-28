using System.Reflection;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTemplatePartContractTests
{
    sealed class Probe : DrawingTemplatedControl
    {
        static readonly IReadOnlyList<DrawingTemplatePart> Parts = Array.AsReadOnly(new[]
        { DrawingTemplatePart.Create<DrawingButton>("PART_Command", DrawingTemplatePartRequirement.Required) });
        public override IReadOnlyList<DrawingTemplatePart> TemplateParts => Parts;
        public int Removed, Applied;
        protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e) => Applied++;
        protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e) => Removed++;
    }
    static DrawingControlTemplate Named(Func<IDrawingElement> create, string name) =>
        new(_ => create(), context => context.RegisterName(name, context.Root));

    [TestMethod]
    public void InvalidCandidateRetiresOnlyItsOwnTreeAndPreservesTheLiveOldTemplate()
    {
        using var owner = new Probe();
        owner.Template = Named(() => new DrawingButton(), "PART_Command");
        var previous = owner.TemplateRoot; var scope = owner.TemplateNameScope;
        var applied = owner.Applied; DrawingPanel? rejected = null;
        var error = Assert.ThrowsExactly<DrawingTemplatePartException>(() => owner.Template = Named(() => rejected = new DrawingPanel(), "PART_Command"));
        Assert.AreEqual("PART_Command", error.PartName); Assert.AreEqual(typeof(DrawingButton), error.ExpectedType);
        Assert.AreSame(previous, owner.TemplateRoot); Assert.AreSame(scope, owner.TemplateNameScope);
        Assert.AreEqual(0, owner.Removed); Assert.AreEqual(applied, owner.Applied); Assert.IsFalse(previous!.IsDisposed);
        Assert.IsTrue(rejected!.IsDisposed); Assert.AreEqual(1, owner.Children.Count);
        owner.Measure(100, 40); owner.Arrange(new(0, 0, 100, 40)); // Must not retry a rejected candidate on every layout.
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => owner.ApplyTemplate());
        owner.Template = Named(() => new DrawingButton(), "PART_Command");
        Assert.IsTrue(previous.IsDisposed); Assert.AreEqual(1, owner.Removed);
    }
    [TestMethod]
    public void EditableModeRequiresEditorButComboDoesNotInheritListBoxPresenter()
    {
        using var combo = new DrawingComboBox { Template = new DrawingControlTemplate(_ => new DrawingPanel()) };
        Assert.IsFalse(combo.TemplateParts.Any(part => part.Name == "PART_ItemsPresenter"));
        var previous = combo.TemplateRoot;
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => combo.IsEditable = true);
        Assert.IsFalse(combo.IsEditable); Assert.AreSame(previous, combo.TemplateRoot);
        combo.Template = Named(() => new DrawingTextBox(), "PART_EditableTextBox");
        combo.IsEditable = true; Assert.IsTrue(combo.IsEditable);
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => combo.Template = new DrawingControlTemplate(_ => new DrawingPanel()));
        Assert.IsFalse(combo.TemplateRoot!.IsDisposed);
    }
    [TestMethod]
    public void RejectedEditableTemplateKeepsFocusOpenPopupAndOldEditorSubscriptions()
    {
        using var scene = new DrawingScene(); using var theme = new AntDesignTheme().Attach(scene);
        using var combo = new DrawingComboBox { IsEditable = true, ItemsSource = new[] { "Alpha", "Alpine" } };
        scene.Children.Add(combo); scene.Arrange(new(0, 0, 400, 300)); combo.Arrange(new(0, 0, 220, 32));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var editor = combo.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox"); editor.Focus(); editor.Text = "a"; // typing opens the list (code-set Text does not)
        Assert.IsTrue(combo.IsDropDownOpen); var oldRoot = combo.TemplateRoot;
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => combo.Template = new DrawingControlTemplate(_ => new DrawingPanel()));
        Assert.AreSame(oldRoot, combo.TemplateRoot); Assert.AreSame(editor, scene.FocusedElement); Assert.IsTrue(combo.IsDropDownOpen);
        editor.Text = "al"; Assert.AreEqual("al", combo.Text); Assert.IsFalse(editor.IsDisposed);
    }
    [TestMethod]
    public void OptionalPartsAllowOmissionButNotWrongTypesAndAcceptSubclasses()
    {
        using var button = new DrawingButton { Template = new DrawingControlTemplate(_ => new DrawingPanel()) };
        Assert.ThrowsExactly<DrawingTemplatePartException>(() => button.Template = Named(() => new DrawingButton(), "PART_ContentPresenter"));
        button.Template = Named(() => new DrawingButtonPresenter(), "PART_ContentPresenter");
        Assert.IsInstanceOfType<DrawingButtonPresenter>(button.TemplateRoot);
    }
    [TestMethod]
    public void PublicDeclarationsAgreeWithStaticDescriptorsAndAllDefaultContractsApply()
    {
        // Reflection is restricted to this build/test audit, never the framework's template application path.
        using var scene = new DrawingScene(); using var theme = new AntDesignTheme().Attach(scene);
        var failures = new List<string>();
        foreach (var type in typeof(DrawingTemplatedControl).Assembly.GetTypes().Where(type =>
            type.GetCustomAttribute<DrawingTemplateContractAttribute>(false) is not null && !type.IsAbstract))
        {
            using var control = (DrawingTemplatedControl)Activator.CreateInstance(type)!;
            try
            {
                var attributes = type.GetCustomAttributes<DrawingTemplatePartAttribute>(false).ToArray();
                Assert.AreEqual(attributes.Length, control.TemplateParts.Count, type.Name);
                foreach (var declaration in attributes)
                {
                    var descriptor = control.TemplateParts.SingleOrDefault(part => part.Name == declaration.Name);
                    Assert.IsNotNull(descriptor, $"{type.FullName}: missing descriptor {declaration.Name}.");
                    Assert.AreEqual(declaration.Type, descriptor.Type, type.Name);
                    Assert.AreEqual(declaration.Requirement, descriptor.Requirement, type.Name);
                    Assert.AreEqual(declaration.RequiredWhen, descriptor.RequiredWhen, type.Name);
                    Assert.AreEqual(declaration.CompatibleType, descriptor.CompatibleType, type.Name);
                }
                scene.Children.Add(control); control.ApplyTemplate(); scene.Children.Remove(control);
            }
            catch (Exception error) { failures.Add(type.Name + ": " + error.Message); }
            finally { scene.Children.Remove(control); }
        }
        Assert.AreEqual(0, failures.Count, string.Join(Environment.NewLine, failures));
    }
    static Dictionary<string, DrawingXamlObjectSymbol> Symbols() => new()
    {
        ["Owner"] = new("global::Example.Owner", DrawingXamlContentKind.None, [], TemplateParts:
            [new("PART_Command", "global::Example.Button", "Required"), new("PART_Editor", "global::Example.Editor", "Conditional", "IsEditable")]),
        ["Panel"] = new("global::Example.Panel", DrawingXamlContentKind.Children, [], AssignableTypes: ["global::Example.Panel"]),
        ["Button"] = new("global::Example.Button", DrawingXamlContentKind.None, [], AssignableTypes: ["global::Example.Button"]),
        ["SpecialButton"] = new("global::Example.SpecialButton", DrawingXamlContentKind.None, [], AssignableTypes: ["global::Example.Button"])
    };
    static string Compile(string child, IReadOnlyDictionary<string, bool>? modes = null) => DrawingXamlTemplateCompiler.Compile(
        $"<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"Owner\">{child}</ControlTemplate>",
        "Generated", "Template", Symbols(), new Dictionary<string, DrawingCssPropertySymbol>(), knownModes: modes);
    [TestMethod]
    public void BuildTimePartsValidateKnownNamesTypesInheritanceAndBooleanModes()
    {
        StringAssert.Contains(Assert.ThrowsExactly<FormatException>(() => Compile("<d:Panel/>" )).Message, "PART_Command");
        StringAssert.Contains(Assert.ThrowsExactly<FormatException>(() => Compile("<d:Panel x:Name=\"PART_Command\"/>" )).Message, "expected");
        var source = Compile("<d:SpecialButton x:Name=\"PART_Command\"/>"); StringAssert.Contains(source, "context.RegisterName");
        Compile("<d:Button x:Name=\"PART_Command\"/>", new Dictionary<string, bool> { ["IsEditable"] = false });
        StringAssert.Contains(Assert.ThrowsExactly<FormatException>(() => Compile("<d:Button x:Name=\"PART_Command\"/>", new Dictionary<string, bool> { ["IsEditable"] = true })).Message, "PART_Editor");
    }

    [TestMethod]
    public void BuildTimeCompatibilityAcceptsOnlyDeclaredProtocolOrLegacyType()
    {
        var symbols = Symbols();
        symbols["Owner"] = symbols["Owner"] with { TemplateParts =
            [new("PART_Command", "global::Example.Protocol", "Required", CompatibleTypeName: "global::Example.Button")] };
        symbols["Foreign"] = new("global::Example.Foreign", DrawingXamlContentKind.None, [],
            AssignableTypes: ["global::Example.Protocol"]);
        string CompileAlternative(string child) => DrawingXamlTemplateCompiler.Compile(
            $"<ControlTemplate xmlns=\"urn:mxui:drawing-template\" xmlns:d=\"urn:mxui:drawing\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"Owner\">{child}</ControlTemplate>",
            "Generated", "Template", symbols, new Dictionary<string, DrawingCssPropertySymbol>());
        CompileAlternative("<d:Foreign x:Name=\"PART_Command\"/>");
        CompileAlternative("<d:SpecialButton x:Name=\"PART_Command\"/>");
        var wrong = Assert.ThrowsExactly<FormatException>(() => CompileAlternative("<d:Panel x:Name=\"PART_Command\"/>"));
        StringAssert.Contains(wrong.Message, "global::Example.Protocol");
        StringAssert.Contains(wrong.Message, "global::Example.Button");
        Assert.ThrowsExactly<FormatException>(() => CompileAlternative("<d:Panel/>"));
    }
}
