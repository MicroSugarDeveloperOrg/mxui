using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard XAML DataValidationErrors: a template wrapper mirroring its owner's validation state.</summary>
[TestClass]
public class DrawingDataValidationErrorsContractTests
{
    [TestMethod]
    public void MirrorsTheExplicitOwnerAndFollowsChanges()
    {
        using var owner = new DrawingTextBox();
        using var errors = new DrawingDataValidationErrors { Owner = owner, Content = "field" };
        var token = new object();
        Assert.IsFalse(errors.HasErrors);
        owner.SetValidationErrors(DrawingTextBox.TextProperty, token, [new("Required")]);
        Assert.IsTrue(errors.HasErrors);
        Assert.AreEqual("Required", errors.ErrorMessage);
        Assert.AreEqual(1, errors.Errors.Count);
        CollectionAssert.Contains(errors.StyleStates.ToList(), "error", "The wrapper exposes :error for its own template.");
        Assert.IsFalse(errors.HasValidationErrors, "The wrapper mirrors; it never contributes errors itself.");
        owner.ClearValidationErrors(DrawingTextBox.TextProperty, token);
        Assert.IsFalse(errors.HasErrors);
        Assert.IsNull(errors.ErrorMessage);
        CollectionAssert.DoesNotContain(errors.StyleStates.ToList(), "error");
    }

    [TestMethod]
    public void LeavingTheTreeSuspendsAndReturningResumes()
    {
        using var scene = new DrawingScene(); using var owner = new DrawingTextBox();
        var errors = new DrawingDataValidationErrors { Owner = owner };
        scene.Children.Add(errors); scene.OnLoaded();
        var token = new object();
        owner.SetValidationErrors(DrawingTextBox.TextProperty, token, [new("A")]);
        Assert.IsTrue(errors.HasErrors, "loaded wrapper follows");
        Assert.IsTrue(errors.IsPresentationLoaded, "loaded");
        scene.Children.Remove(errors);
        Assert.IsFalse(errors.IsPresentationLoaded, "unloaded");
        owner.ClearValidationErrors(DrawingTextBox.TextProperty, token);
        Assert.IsTrue(errors.HasErrors, "A detached wrapper does not follow the owner.");
        scene.Children.Add(errors);
        Assert.IsFalse(errors.HasErrors, "Re-attaching refreshes from the owner.");
        errors.Dispose();
    }

    [TestMethod]
    public void TemplatedParentIsTheDefaultOwner()
    {
        Assert.IsTrue(MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.CreateResources().TryFindResource(typeof(DrawingDataValidationErrors), out _),
            "The Ant theme styles the wrapper.");

        using var field = new DrawingTextBox();
        using var errors = new DrawingDataValidationErrors();
        DrawingTree.SetTemplatedParent(errors, field);
        Assert.AreSame(field, errors.EffectiveOwner);
        field.SetValidationErrors(DrawingTextBox.TextProperty, this, [new("Bad")]);
        Assert.AreEqual("Bad", errors.ErrorMessage);
    }

    [TestMethod]
    public void ErrorConverterOnTheOwnerShapesTheDisplayedErrors()
    {
        using var owner = new DrawingTextBox();
        using var errors = new DrawingDataValidationErrors { Owner = owner };
        Assert.AreEqual(0, errors.DisplayErrors.Count, "Nothing to present without errors.");
        var list = errors.DisplayErrors;
        var notifications = 0;
        ((System.Collections.Specialized.INotifyCollectionChanged)list).CollectionChanged += (_, _) => notifications++;
        owner.SetValidationErrors(DrawingTextBox.TextProperty, this, [new("Required"), new("Too short")]);
        CollectionAssert.AreEqual(new[] { "Required", "Too short" }, list.Select(e => e?.ToString()).ToArray());

        DrawingDataValidationErrors.SetErrorConverter(owner, error => "! " + error);
        CollectionAssert.AreEqual(new[] { "! Required", "! Too short" }, list.ToArray());
        Assert.AreEqual(owner.ValidationMessage, errors.ErrorMessage, "ErrorMessage stays the owner's own message.");

        var before = notifications;
        DrawingDataValidationErrors.SetErrorConverter(owner, error => "! " + error); // equal results change nothing
        Assert.AreEqual(before, notifications);
        owner.ClearValidationErrors(DrawingTextBox.TextProperty, this);
        Assert.AreEqual(0, list.Count);
        Assert.AreSame(list, errors.DisplayErrors, "One list per wrapper, updated in place.");
    }

    [TestMethod]
    public void AntThemePresentsEveryErrorThroughErrorTemplate()
    {
        using var scene = new DrawingScene();
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        var owner = new DrawingTextBox();
        var errors = new DrawingDataValidationErrors { Owner = owner, Content = owner };
        scene.Content = errors; scene.Measure(300, 200); scene.Arrange(new Rect(0, 0, 300, 200)); scene.OnLoaded();
        var part = errors.TemplateNameScope!.Get<DrawingContentPresenter>("PART_Errors");
        Assert.IsNotNull(errors.ErrorTemplate, "The theme provides the default ErrorTemplate.");
        var presentation = (DrawingStack)part.PresentedContent!;
        Assert.AreEqual(0, presentation.Children.Count, "No errors: the template receives an empty list.");
        Assert.IsFalse(part.IsVisible);

        owner.SetValidationErrors(DrawingTextBox.TextProperty, this, [new("Required"), new("Too short")]);
        Assert.AreSame(presentation, part.PresentedContent, "The presentation follows the list; it is not rebuilt.");
        var lines = presentation.Children.OfType<DrawingTextBlock>().ToArray();
        CollectionAssert.AreEqual(new[] { "Required", "Too short" }, lines.Select(line => line.Text).ToArray());
        Assert.IsTrue(lines.All(line => ReferenceEquals(line.Foreground, part.Foreground) && line.Foreground is not null));

        owner.SetValidationErrors(DrawingTextBox.TextProperty, this, [new("Only one")]);
        Assert.AreSame(lines[0], presentation.Children[0], "Lines are reused.");
        Assert.AreEqual("Only one", lines[0].Text); Assert.IsFalse(lines[1].IsVisible, "A spare line is hidden, not discarded.");
        owner.SetValidationErrors(DrawingTextBox.TextProperty, this, [new("Required"), new("Too short")]);
        Assert.IsTrue(lines[1].IsVisible); Assert.AreEqual(2, presentation.Children.Count);

        errors.ErrorTemplate = new DrawingDataTemplate(data => new DrawingTextBlock { Text = "count " + ((IReadOnlyList<object?>)data!).Count });
        Assert.AreEqual("count 2", ((DrawingTextBlock)part.PresentedContent!).Text, "An application ErrorTemplate replaces the default.");
        owner.ClearValidationErrors(DrawingTextBox.TextProperty, this);
        Assert.IsFalse(part.IsVisible);
    }
}
