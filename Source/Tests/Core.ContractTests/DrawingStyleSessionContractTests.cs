using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStyleSessionContractTests
{
    private sealed class CountingButton : DrawingButton
    {
        public int StateReads;
        public int ParentReads;
        public override IStyleable? StyleParent { get { ParentReads++; return base.StyleParent; } }
        protected override IEnumerable<string> GetStyleStates()
        { StateReads++; return base.GetStyleStates(); }
    }
    [TestMethod]
    public void UnobservedInvalidationSkipsStateQueriesAndNewSessionsReadCurrentState()
    {
        using var button = new CountingButton(); button.StateReads = 0;
        button.InvalidateVisual(); button.InvalidateVisual();
        Assert.AreEqual(0, button.StateReads);
        button.IsEnabled = false;
        var sheet = new DrawingStyleSheet([Rule(DrawingStyleSelector.ForState("disabled"), "disabled")]);
        using var lease = sheet.Attach(button);
        Assert.AreEqual("disabled", button.Content);
        button.IsEnabled = true; Assert.IsNull(button.Content);
        lease.Dispose(); button.StateReads = 0;
        button.InvalidateVisual(); Assert.AreEqual(0, button.StateReads);
        var changes = 0; EventHandler observer = (_, _) => changes++;
        button.StyleChanged += observer;
        button.IsEnabled = false;
        Assert.IsTrue(changes > 0);
        button.StyleChanged -= observer; button.StateReads = 0;
        button.InvalidateVisual(); Assert.AreEqual(0, button.StateReads);
    }
    [TestMethod]
    public void ScopeOrderingWalksAncestryOncePerSessionPerRefresh()
    {
        using var scope = new DrawingPanel();
        using var button = new CountingButton(); scope.Children.Add(button);
        var sheet = new DrawingStyleSheet(Enumerable.Range(0, 100)
            .Select(index => Rule(DrawingStyleSelector.ForType<DrawingButton>(), "rule " + index)));
        using var lease = sheet.Attach(button, scope);
        button.ParentReads = 0;
        DrawingStyleCascade.For(button).Refresh();
        Assert.AreEqual("rule 99", button.Content);
        Assert.AreEqual(1, button.ParentReads,
            "A single sheet needs only the scope-membership walk, not a cross-sheet ordering walk.");
    }
    [TestMethod]
    public void SelfSelectorDoesNotRefreshForUnrelatedAncestorClassChanges()
    {
        using var parent = new DrawingPanel(); using var child = new CountingButton(); parent.Children.Add(child);
        var sheet = new DrawingStyleSheet([Rule(DrawingStyleSelector.Scope.And(DrawingStyleSelector.ForState("disabled")), "disabled")]);
        using var styles = sheet.AttachScope(child);
        var reads = child.StateReads;
        parent.StyleClasses.Add("unrelated");
        Assert.AreEqual(reads, child.StateReads);
        parent.IsEnabled = false;
        Assert.AreEqual("disabled", child.Content, "Inherited effective input state still refreshes the target itself.");
    }
    private static DrawingStyleRule Rule(DrawingStyleSelector selector, string value,
        BindableValuePriority priority = BindableValuePriority.Style)
        => new(selector, new[] { new DrawingStyleSetter(DrawingButton.ContentProperty, value) }, priority);

    [TestMethod]
    public void SharedSheetAnalysisKeepsTargetResourcesStatesAndLeasesIndependent()
    {
        using var first = new DrawingButton(); using var second = new DrawingButton();
        first.Resources["caption"] = "First"; second.Resources["caption"] = "Second";
        var sheet = new DrawingStyleSheet([
            Rule(DrawingStyleSelector.Any, "base"),
            new DrawingStyleRule(DrawingStyleSelector.PropertyEquals(DrawingControl.IsEnabledProperty, true),
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleVariableReference("--caption", new DrawingStyleResourceReference("caption")))])]);
        var dependencies = sheet.Dependencies;
        Assert.IsTrue(dependencies.HasSelectorProperties);
        Assert.IsTrue(dependencies.ObservesProperty(nameof(DrawingControl.IsEnabled)));
        Assert.IsTrue(dependencies.UsesVariables && dependencies.HasResources);
        Assert.IsTrue(dependencies.ReferencesResource("caption"));
        Assert.IsFalse(dependencies.HasAnimations);
        using var firstLease = sheet.Attach(first); using var secondLease = sheet.Attach(second);
        Assert.AreSame(dependencies, sheet.Dependencies);
        Assert.AreEqual("First", first.Content); Assert.AreEqual("Second", second.Content);
        first.IsEnabled = false;
        Assert.AreEqual("base", first.Content); Assert.AreEqual("Second", second.Content);
        second.Resources["caption"] = "Updated";
        Assert.AreEqual("Updated", second.Content);
        firstLease.Dispose();
        Assert.IsNull(first.Content); Assert.AreEqual("Updated", second.Content);
        first.Resources["caption"] = "Detached";
        Assert.IsNull(first.Content);
    }

    [TestMethod]
    public void MatchingReusesOnlyImmutableRuleDescriptorsAndPreservesOrdering()
    {
        using var first = new DrawingButton(); using var second = new DrawingButton();
        var sheet = new DrawingStyleSheet([
            Rule(DrawingStyleSelector.ForClass("primary"), "class"),
            Rule(DrawingStyleSelector.ForType<DrawingButton>(), "type"),
            Rule(DrawingStyleSelector.ForType<DrawingButton>(), "last")]);
        first.StyleClasses.Add("primary");
        var firstMatches = sheet.Match(first); var secondMatches = sheet.Match(second);
        CollectionAssert.AreEqual(new[] { 1, 2, 0 }, firstMatches.Select(match => match.DeclarationOrder).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, secondMatches.Select(match => match.DeclarationOrder).ToArray());
        Assert.AreSame(firstMatches[0], secondMatches[0], "Only immutable rule/order descriptors are shared.");
        first.StyleClasses.Clear();
        Assert.AreEqual(2, sheet.Match(first).Count);
        Assert.AreEqual(3, firstMatches.Count, "Later matching must not mutate an earlier result.");
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedScalarMatchingDoesNotReallocateDescriptorsAndSortingPipelines()
    {
        using var button = new DrawingButton();
        var sheet = new DrawingStyleSheet(Enumerable.Range(0, 100)
            .Select(index => Rule(DrawingStyleSelector.ForType<DrawingButton>(), "rule " + index)));
        for (var index = 0; index < 100; index++) sheet.Match(button);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 100; index++) sheet.Match(button);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.IsTrue(bytes <= 100 * 2048L,
            $"100 scalar-rule matches need only per-pass selection/results, not 100 new descriptors and sorting pipelines: {bytes} bytes.");
    }

    [TestMethod]
    public void MatchingChangesRestoreNextRuleAndNeverOverwriteLocalValue()
    {
        using var button = new DrawingButton();
        var sheet = new DrawingStyleSheet(new[]
        {
            Rule(DrawingStyleSelector.ForType<DrawingButton>(), "type"),
            Rule(DrawingStyleSelector.ForClass("primary"), "class"),
            Rule(DrawingStyleSelector.ForId("save"), "id")
        });
        using var lease = sheet.Attach(button);
        Assert.AreEqual("type", button.Content);
        button.StyleClasses.Add("primary"); Assert.AreEqual("class", button.Content);
        button.StyleId = "save"; Assert.AreEqual("id", button.Content);
        button.Content = "local"; Assert.AreEqual("local", button.Content);
        button.ClearValue(DrawingButton.ContentProperty); Assert.AreEqual("id", button.Content);
        button.StyleId = null; Assert.AreEqual("class", button.Content);
        button.StyleClasses.Remove("primary"); Assert.AreEqual("type", button.Content);
        lease.Dispose(); Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void StateRuleUsesTriggerPriorityAndRestoresOrdinaryStyle()
    {
        using var button = new DrawingButton(); button.Arrange(new Rect(0, 0, 80, 40));
        var sheet = new DrawingStyleSheet(new[]
        {
            Rule(DrawingStyleSelector.Any, "normal"),
            Rule(DrawingStyleSelector.ForState("pressed"), "pressed", BindableValuePriority.StyleTrigger)
        });
        using var lease = sheet.Attach(button);
        Assert.AreEqual("normal", button.Content);
        button.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = 10, Y = 10, Button = MouseButton.Left });
        Assert.AreEqual("pressed", button.Content);
        button.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
            { X = 10, Y = 10, Button = MouseButton.Left });
        Assert.AreEqual("normal", button.Content);
    }

    [TestMethod]
    public void AncestorClassAndReparentingInvalidateOnlyAttachedTarget()
    {
        using var scene = new DrawingScene();
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        using var button = new DrawingButton();
        scene.Children.Add(first); scene.Children.Add(second); first.Children.Add(button);
        var selector = DrawingStyleSelector.ForType<DrawingButton>()
            .DescendantOf(DrawingStyleSelector.ForClass("active"));
        var sheet = new DrawingStyleSheet(new[] { Rule(selector, "inside") });
        using var lease = sheet.Attach(button, first);
        Assert.IsNull(button.Content);
        first.StyleClasses.Add("active"); Assert.AreEqual("inside", button.Content);
        DrawingTree.MoveVisual(button, second.Children, 0);
        Assert.IsNull(button.Content);
        first.StyleClasses.Remove("active");
        second.StyleClasses.Add("active");
        Assert.IsNull(button.Content, "The original scope must not style a reparented target.");
        DrawingTree.MoveVisual(button, first.Children, 0);
        Assert.IsNull(button.Content);
        first.StyleClasses.Add("active"); Assert.AreEqual("inside", button.Content);
        lease.Dispose(); Assert.IsNull(button.Content);
        first.StyleClasses.Remove("active"); Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void StyleResourceTracksScopeShadowingMissingValueAndReparenting()
    {
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        using var button = new DrawingButton();
        first.Resources["caption"] = "First";
        second.Resources["caption"] = "Second";
        first.Children.Add(button);
        var sheet = new DrawingStyleSheet(new[]
        {
            Rule(DrawingStyleSelector.Any, "base"),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                new[] { new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleResourceReference("caption")) })
        });
        using var lease = sheet.Attach(button);
        Assert.AreEqual("First", button.Content);
        first.Resources["caption"] = "Updated";
        Assert.AreEqual("Updated", button.Content);
        button.Content = "Local";
        first.Resources["caption"] = "AfterLocal";
        Assert.AreEqual("Local", button.Content);
        button.ClearValue(DrawingButton.ContentProperty);
        Assert.AreEqual("AfterLocal", button.Content);
        button.Resources["caption"] = "Local";
        Assert.AreEqual("Local", button.Content);
        button.Resources.Remove("caption");
        Assert.AreEqual("AfterLocal", button.Content);
        DrawingTree.MoveVisual(button, second.Children, 0);
        Assert.AreEqual("Second", button.Content);
        second.Resources.Remove("caption");
        Assert.AreEqual("base", button.Content);
        second.Resources["caption"] = "Restored";
        Assert.AreEqual("Restored", button.Content);
        second.Resources["caption"] = 42;
        Assert.AreEqual(42, button.Content); // Content is object-valued, not a string-only property.
        lease.Dispose();
        second.Resources["caption"] = "After";
        Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void InvalidSetterOwnerRejectsAttachmentBeforeAnyContribution()
    {
        using var button = new DrawingButton();
        var sheet = new DrawingStyleSheet(new[]
        {
            Rule(DrawingStyleSelector.Any, "valid"),
            new DrawingStyleRule(DrawingStyleSelector.Any,
                new[] { new DrawingStyleSetter(DrawingStack.SpacingProperty, 4d) })
        });
        Assert.ThrowsExactly<ArgumentException>(() => sheet.Attach(button));
        Assert.IsNull(button.Content);
        button.StyleClasses.Add("after-failure");
        Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void SeparateLeasesWithdrawOnlyTheirOwnContributions()
    {
        using var button = new DrawingButton();
        var first = new DrawingStyleSheet(new[] { Rule(DrawingStyleSelector.Any, "first") });
        var second = new DrawingStyleSheet(new[] { Rule(DrawingStyleSelector.Any, "second") });
        using var firstLease = first.Attach(button);
        using var secondLease = second.Attach(button);
        Assert.AreEqual("second", button.Content);
        secondLease.Dispose(); Assert.AreEqual("first", button.Content);
        firstLease.Dispose(); Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void CrossSheetCascadeUsesScopeBeforeSpecificityAndAttachmentOrder()
    {
        using var scene = new DrawingScene();
        using var outerPanel = new DrawingPanel();
        using var panel = new DrawingPanel();
        using var button = new DrawingButton { StyleId = "save" };
        scene.Children.Add(outerPanel); outerPanel.Children.Add(panel); panel.Children.Add(button);
        var outer = new DrawingStyleSheet(new[] { Rule(DrawingStyleSelector.ForId("save"), "outer-id") });
        var inner = new DrawingStyleSheet(new[] { Rule(DrawingStyleSelector.ForType<DrawingButton>(), "inner-type") });
        using var innerLease = inner.Attach(button, panel);
        using var outerLease = outer.Attach(button, outerPanel);
        Assert.AreEqual("inner-type", button.Content, "Closer scope wins even if attached first and less specific.");
        innerLease.Dispose(); Assert.AreEqual("outer-id", button.Content);
    }

    [TestMethod]
    public void CrossSheetCascadeUsesSpecificityThenSheetAndDeclarationOrder()
    {
        using var button = new DrawingButton();
        button.StyleClasses.Add("primary");
        var specific = new DrawingStyleSheet(new[] { Rule(DrawingStyleSelector.ForClass("primary"), "class") });
        var general = new DrawingStyleSheet(new[] { Rule(DrawingStyleSelector.ForType<DrawingButton>(), "type") });
        using var specificLease = specific.Attach(button);
        using var generalLease = general.Attach(button);
        Assert.AreEqual("class", button.Content, "Later attachment must not beat higher specificity.");
        button.StyleClasses.Remove("primary"); Assert.AreEqual("type", button.Content);
        button.StyleClasses.Add("primary"); Assert.AreEqual("class", button.Content);

        var first = new DrawingStyleSheet(new[] { Rule(DrawingStyleSelector.Any, "first") });
        var second = new DrawingStyleSheet(new[]
        {
            Rule(DrawingStyleSelector.Any, "second-early"),
            Rule(DrawingStyleSelector.Any, "second-late")
        });
        using var firstLease = first.Attach(button);
        using var secondLease = second.Attach(button);
        specificLease.Dispose(); generalLease.Dispose();
        Assert.AreEqual("second-late", button.Content);
        secondLease.Dispose(); Assert.AreEqual("first", button.Content);
    }

    [TestMethod]
    public void CrossSheetCascadeReordersAfterReparenting()
    {
        using var scene = new DrawingScene();
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        using var button = new DrawingButton();
        scene.Children.Add(first); scene.Children.Add(second); first.Children.Add(button);
        var scoped = new DrawingStyleSheet(new[] { Rule(DrawingStyleSelector.Any, "scoped") });
        var global = new DrawingStyleSheet(new[] { Rule(DrawingStyleSelector.Any, "global") });
        using var scopedLease = scoped.Attach(button, first);
        using var globalLease = global.Attach(button);
        Assert.AreEqual("scoped", button.Content);
        DrawingTree.MoveVisual(button, second.Children, 0);
        Assert.AreEqual("global", button.Content);
        DrawingTree.MoveVisual(button, first.Children, 0);
        Assert.AreEqual("scoped", button.Content);
    }

    [TestMethod]
    public void SheetVariablesCascadeThroughStyleParentAndTrackReparenting()
    {
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        using var button = new DrawingButton();
        first.Children.Add(button);
        second.StyleClasses.Add("alternate");
        var sheet = new DrawingStyleSheet(new[]
        {
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPanel>(), [],
                variables: [new DrawingStyleVariable("--caption", "parent")]),
            new DrawingStyleRule(DrawingStyleSelector.ForClass("local"), [],
                variables: [new DrawingStyleVariable("--caption", "local")]),
            new DrawingStyleRule(DrawingStyleSelector.ForClass("alternate"), [],
                variables: [new DrawingStyleVariable("--caption", "alternate")]),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleVariableReference("--caption"))])
        }, [new DrawingStyleVariable("--caption", "global")]);
        using var lease = sheet.Attach(button);
        Assert.AreEqual("parent", button.Content);
        button.StyleClasses.Add("local"); Assert.AreEqual("local", button.Content);
        button.StyleClasses.Remove("local"); Assert.AreEqual("parent", button.Content);
        DrawingTree.MoveVisual(button, second.Children, 0);
        Assert.AreEqual("alternate", button.Content);
        second.StyleClasses.Remove("alternate"); Assert.AreEqual("parent", button.Content);
        second.StyleClasses.Add("alternate"); Assert.AreEqual("alternate", button.Content);
        button.StyleClasses.Add("local"); Assert.AreEqual("local", button.Content);
        button.StyleClasses.Remove("local"); Assert.AreEqual("alternate", button.Content);
        lease.Dispose(); Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void InheritedVariableIsComputedBeforeChildOverrideAndCyclesUseFallback()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        var sheet = new DrawingStyleSheet(new[]
        {
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPanel>(), [], variables:
            [
                new DrawingStyleVariable("--parent", new DrawingStyleVariableReference("--source")),
                new DrawingStyleVariable("--source", "parent")
            ]),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleVariableReference("--parent"))], variables:
                [new DrawingStyleVariable("--source", "child")])
        });
        using (var lease = sheet.Attach(button))
            Assert.AreEqual("parent", button.Content);

        var cycle = new DrawingStyleSheet(new[]
        {
            Rule(DrawingStyleSelector.Any, "base"),
            new DrawingStyleRule(DrawingStyleSelector.Any,
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleVariableReference("--a", "fallback"))], variables:
                [
                    new DrawingStyleVariable("--a", new DrawingStyleVariableReference("--b")),
                    new DrawingStyleVariable("--b", new DrawingStyleVariableReference("--a"))
                ])
        });
        using var cycleLease = cycle.Attach(button);
        Assert.AreEqual("fallback", button.Content);
        cycleLease.Dispose(); Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void VariablesFromSeparateSheetsMergeAndWithdrawInAttachmentOrder()
    {
        using var button = new DrawingButton();
        var reader = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.Any,
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleVariableReference("--caption", "fallback"))])],
            [new DrawingStyleVariable("--caption", "global")]);
        var first = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.Any, [],
                variables: [new DrawingStyleVariable("--caption", "first")])]);
        var second = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.Any, [],
                variables: [new DrawingStyleVariable("--caption", "second")])]);
        using var readerLease = reader.Attach(button);
        Assert.AreEqual("global", button.Content);
        using var firstLease = first.Attach(button);
        Assert.AreEqual("first", button.Content);
        using var secondLease = second.Attach(button);
        Assert.AreEqual("second", button.Content);
        secondLease.Dispose(); Assert.AreEqual("first", button.Content);
        firstLease.Dispose(); Assert.AreEqual("global", button.Content);
        readerLease.Dispose(); Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void CloserSheetScopeOverridesMoreSpecificVariableAndAncestorChangesRefresh()
    {
        using var scene = new DrawingScene();
        using var outerPanel = new DrawingPanel();
        using var panel = new DrawingPanel();
        using var button = new DrawingButton { StyleId = "save" };
        scene.Children.Add(outerPanel); outerPanel.Children.Add(panel); panel.Children.Add(button);
        var reader = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.Any,
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleVariableReference("--caption", "missing"))])]);
        var outer = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.ForId("save"), [],
                variables: [new DrawingStyleVariable("--caption", "outer")])]);
        var inner = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>()
                .DescendantOf(DrawingStyleSelector.ForClass("theme")), [],
                variables: [new DrawingStyleVariable("--caption", "inner")])]);
        using var readerLease = reader.Attach(button, outerPanel);
        using var innerLease = inner.Attach(button, panel);
        using var outerLease = outer.Attach(button, outerPanel);
        Assert.AreEqual("outer", button.Content);
        panel.StyleClasses.Add("theme"); Assert.AreEqual("inner", button.Content);
        panel.StyleClasses.Remove("theme"); Assert.AreEqual("outer", button.Content);
        outerLease.Dispose(); Assert.AreEqual("missing", button.Content);
    }

    [TestMethod]
    public void ResourceValuedVariableUsesDeclarationScopeAndTracksChanges()
    {
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        using var button = new DrawingButton();
        first.Children.Add(button);
        first.Resources["caption"] = "first";
        second.Resources["caption"] = "second";
        button.Resources["caption"] = "child";
        var sheet = new DrawingStyleSheet(new[]
        {
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPanel>(), [], variables:
                [new DrawingStyleVariable("--caption", new DrawingStyleResourceReference("caption"))]),
            new DrawingStyleRule(DrawingStyleSelector.ForClass("local"), [], variables:
                [new DrawingStyleVariable("--caption", new DrawingStyleResourceReference("caption"))]),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleVariableReference("--caption", "fallback"))])
        });
        using var lease = sheet.Attach(button);
        Assert.AreEqual("first", button.Content);
        button.Resources["caption"] = "child-updated";
        Assert.AreEqual("first", button.Content, "The inherited value was computed in its declaring ancestor.");
        button.StyleClasses.Add("local"); Assert.AreEqual("child-updated", button.Content);
        button.StyleClasses.Remove("local"); Assert.AreEqual("first", button.Content);
        first.Resources["caption"] = "first-updated"; Assert.AreEqual("first-updated", button.Content);
        first.Resources.Remove("caption"); Assert.AreEqual("fallback", button.Content);
        DrawingTree.MoveVisual(button, second.Children, 0);
        Assert.AreEqual("second", button.Content);
        second.Resources["caption"] = 42;
        Assert.AreEqual(42, button.Content);
        second.Resources["caption"] = "restored"; Assert.AreEqual("restored", button.Content);
        lease.Dispose(); Assert.IsNull(button.Content);
        second.Resources["caption"] = 42;
    }

    [TestMethod]
    public void VariableFallbackResourceUpdatesAndWithdrawsWithoutLeakingSubscription()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        panel.Resources["backup"] = "first";
        var sheet = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleVariableReference("--external",
                        new DrawingStyleResourceReference("backup")))])]);
        using var lease = sheet.Attach(button);
        Assert.AreEqual("first", button.Content);
        panel.Resources["backup"] = "second"; Assert.AreEqual("second", button.Content);
        panel.Resources.Remove("backup"); Assert.IsNull(button.Content);
        button.Resources["backup"] = "local"; Assert.AreEqual("local", button.Content);
        lease.Dispose(); Assert.IsNull(button.Content);
        button.Resources["backup"] = "after"; Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void ResourceVariableFromAnotherSheetRefreshesReaderAndStopsOnProviderRemoval()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        panel.Resources["caption"] = "first";
        var reader = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleVariableReference("--caption", "fallback"))])]);
        var provider = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPanel>(), [], variables:
                [new DrawingStyleVariable("--caption", new DrawingStyleResourceReference("caption"))])]);
        using var readerLease = reader.Attach(button);
        Assert.AreEqual("fallback", button.Content);
        using var providerLease = provider.Attach(button);
        Assert.AreEqual("first", button.Content);
        panel.Resources["caption"] = "second"; Assert.AreEqual("second", button.Content);
        providerLease.Dispose(); Assert.AreEqual("fallback", button.Content);
        panel.Resources["caption"] = 42;
        Assert.AreEqual("fallback", button.Content);
    }

    [TestMethod]
    public void TemplatePartSelectorMatchesOnlyInstantiatedTemplateDescendants()
    {
        using var host = new DrawingButton();
        using var templateRoot = new DrawingPanel();
        using var part = new DrawingButton();
        using var ordinary = new DrawingButton();
        templateRoot.Children.Add(part);
        var selector = DrawingStyleSelector.ForType<DrawingButton>()
            .And(DrawingStyleSelector.ForTemplatePart);
        Assert.IsFalse(selector.Matches(part));
        Assert.IsFalse(selector.Matches(ordinary));
        DrawingTree.SetTemplatedParent(templateRoot, host);
        Assert.IsTrue(selector.Matches(part));
        Assert.IsFalse(selector.Matches(host));
        Assert.IsFalse(selector.Matches(ordinary));
        DrawingTree.SetTemplatedParent(templateRoot, null);
        Assert.IsFalse(selector.Matches(part));

        using var contentHost = new DrawingContentControl();
        using var projected = new DrawingButton();
        contentHost.Content = projected;
        contentHost.Template = new DrawingControlTemplate(_ => new DrawingContentPresenter(),
            context => context.PresentContent((DrawingContentPresenter)context.Root));
        Assert.IsNotNull(projected.VisualParent);
        Assert.IsFalse(selector.Matches(projected), "Presented logical content is not a template part.");
    }

    [TestMethod]
    public void ColorVariableConvertsToSolidBrushForBrushProperty()
    {
        using var button = new DrawingButton();
        var accent = Color.FromRgb(17, 34, 51);
        var sheet = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingButton.ForegroundProperty,
                    new DrawingStyleVariableReference("--accent")),
                 new DrawingStyleSetter(DrawingElement.BackgroundProperty,
                    new DrawingStyleVariableReference("--accent"))])],
            [new DrawingStyleVariable("--accent", accent)]);
        using var lease = sheet.Attach(button);
        Assert.AreEqual(accent, button.Foreground);
        Assert.IsInstanceOfType<SolidColorBrush>(button.Background);
        Assert.AreEqual(accent, ((SolidColorBrush)button.Background).Color);
        lease.Dispose();
        Assert.IsNull(button.Foreground);
        Assert.IsNull(button.Background);
    }

    [TestMethod]
    public void GlobalVariableReferenceObservesOtherSheetAndAncestorOverrides()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        var reader = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleVariableReference("--caption"))])],
            [new DrawingStyleVariable("--caption", new DrawingStyleVariableReference("--brand", "default"))]);
        var provider = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPanel>(), [], variables:
                [new DrawingStyleVariable("--brand", "provided")])]);
        using var readerLease = reader.AttachScope(panel);
        Assert.AreEqual("default", button.Content);
        using var providerLease = provider.AttachScope(panel);
        Assert.AreEqual("provided", button.Content);
        providerLease.Dispose();
        Assert.AreEqual("default", button.Content);
    }
}
