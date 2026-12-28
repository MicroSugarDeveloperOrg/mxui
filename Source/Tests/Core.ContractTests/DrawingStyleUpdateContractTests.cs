using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStyleUpdateContractTests
{
    [TestMethod]
    public void PhysicalHoverChangeSettlesAncestorSelectorsOnceAndPublishesInputEvents()
    {
        using var scene = new DrawingScene();
        var root = new DrawingPanel { Theme = null };
        scene.Children.Add(root);
        var parent = root;
        var ancestors = new List<DrawingPanel>();
        for (var i = 0; i < 12; i++)
        {
            var child = new DrawingPanel { Theme = null, StyleId = "ancestor-" + i };
            parent.Children.Add(child); ancestors.Add(child); parent = child;
        }
        var leaf = new DrawingButton { Theme = null };
        parent.Children.Add(leaf);
        using var styles = new DrawingStyleSheet(ancestors.Select(ancestor =>
            new DrawingStyleRule(DrawingStyleSelector.Any.DescendantOf(
                DrawingStyleSelector.ForId(ancestor.StyleId!).And(DrawingStyleSelector.ForState("hover"))),
                [new DrawingStyleSetter(DrawingElement.OpacityProperty, .5)]))).Attach(leaf);
        scene.Measure(120, 80); scene.Arrange(new Rect(0, 0, 120, 80));
        root.Arrange(new Rect(0, 0, 120, 80));
        foreach (var ancestor in ancestors) ancestor.Arrange(new Rect(0, 0, 120, 80));
        leaf.Arrange(new Rect(0, 0, 120, 80));
        scene.OnLoaded();
        var entered = 0; var exited = 0; var changes = 0;
        leaf.PointerEntered += (_, _) => { entered++; Assert.IsTrue(ancestors.All(node => node.StyleStates.Contains("hover"))); };
        leaf.PointerExited += (_, _) => exited++;
        foreach (var ancestor in ancestors) ancestor.StyleChanged += (_, _) => changes++;
        var cascades = 0; var thread = Environment.CurrentManagedThreadId;
        using var timing = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Styles.Cascade.Refresh") cascades++; });

        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 10, Y = 10 });
        Assert.AreEqual(1, entered); Assert.AreEqual(.5, leaf.Opacity);
        Assert.AreEqual(12, changes, "Public state notifications are still delivered for every ancestor.");
        Assert.IsTrue(cascades <= 2, $"One hover path change must not cascade once per ancestor; got {cascades}.");
        var settled = cascades;
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 11, Y = 10 });
        Assert.AreEqual(settled, cascades, "Moving within the same hit target leaves the style path unchanged.");
        cascades = 0;
        scene.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));
        Assert.AreEqual(1, exited); Assert.AreEqual(1d, leaf.Opacity);
        Assert.AreEqual(24, changes); Assert.IsTrue(cascades <= 2);
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }

    [TestMethod]
    public void NewThemeMembershipAndFinalStateConvergeWithoutRepeatedPerSetterCascades()
    {
        using var root = new DrawingPanel { Theme = null };
        root.Resources[typeof(DrawingButton)] = new DrawingControlTheme(typeof(DrawingButton),
            new DrawingStyleSheet([new(DrawingStyleSelector.Scope, [new(DrawingElement.WidthProperty, 17d)])]));
        using var styles = new DrawingStyleSheet([
            new(DrawingStyleSelector.ForType<DrawingButton>().And(DrawingStyleSelector.ForState("disabled")),
                [new(DrawingElement.WidthProperty, 37d)])]).AttachScope(root);
        using var button = new DrawingButton();
        var cascades = 0; var thread = Environment.CurrentManagedThreadId;
        using var timing = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Styles.Cascade.Refresh") cascades++; });
        using (DrawingStyles.BeginUpdate())
        {
            root.Children.Add(button);
            button.IsEnabled = false;
            button.InvalidateVisual();
        }
        Assert.AreEqual(37d, button.Width);
        Assert.IsTrue(cascades <= 2, "Theme publication and the final state may settle once more; every setter must not start another cascade.");
        button.IsEnabled = true; Assert.AreEqual(17d, button.Width);
    }

    private sealed class InitialCopyProbe : DrawingElement
    {
        public int Copies;
        public int Writes;
        public Action? Copying;
        protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
        { if (property == WidthProperty) { Copies++; Copying?.Invoke(); } base.OnBindablePropertyValueChanged(property, oldValue, newValue); }
        protected override void OnBindablePropertySetCompleted(BindableProperty property)
        { if (property == WidthProperty) Writes++; base.OnBindablePropertySetCompleted(property); }
    }

    [TestMethod]
    public void TemplateBindingPropertyGroupsKeepReentrantAndAllPropertyNotificationsCorrect()
    {
        using var owner = new DrawingTemplatedControl { Theme = null, Width = 4, Height = 7 };
        var first = new InitialCopyProbe(); var second = new InitialCopyProbe(); var third = new InitialCopyProbe();
        DrawingTemplateContext? context = null;
        owner.Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingStack { Theme = null }; root.Children.Add(first); root.Children.Add(second); root.Children.Add(third); return root;
        }, current =>
        {
            context = current;
            current.Bind(first, DrawingElement.WidthProperty, DrawingElement.WidthProperty);
            current.Bind(second, DrawingElement.WidthProperty, DrawingElement.HeightProperty);
        });
        first.Copying = () => { first.Copying = null; context!.Bind(third, DrawingElement.WidthProperty, DrawingElement.WidthProperty); };
        owner.Width = 17;
        Assert.AreEqual(17d, first.Width); Assert.AreEqual(17d, third.Width); Assert.AreEqual(7d, second.Width);
        Assert.AreEqual(1, second.Writes, "An unrelated property group must not be copied.");
        Assert.AreEqual(1, third.Writes, "A reentrant registration publishes its initial value once, outside the event snapshot.");
        var firstWrites = first.Writes; var secondWrites = second.Writes; var thirdWrites = third.Writes;
        owner.RaisePropertyChanged("");
        Assert.AreEqual(firstWrites + 1, first.Writes); Assert.AreEqual(secondWrites + 1, second.Writes); Assert.AreEqual(thirdWrites + 1, third.Writes);
        owner.Template = null;
        owner.Width = 23; owner.Height = 29; owner.RaisePropertyChanged("");
        Assert.IsTrue(first.IsDisposed); Assert.IsTrue(second.IsDisposed); Assert.IsTrue(third.IsDisposed);
    }

    [TestMethod]
    public void ColdStyledTemplateReadsSettledValuesOnceButLocalAndExplicitApplicationStayImmediate()
    {
        using var control = new DrawingTemplatedControl { Theme = null };
        var builds = 0; InitialCopyProbe? part = null;
        var template = new DrawingControlTemplate(owner =>
        { builds++; Assert.AreEqual(27d, owner.Width); return part = new InitialCopyProbe(); },
            context => context.Bind((DrawingElement)context.Root, DrawingElement.WidthProperty, DrawingElement.WidthProperty));
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Scope, [
                new DrawingStyleSetter(DrawingTemplatedControl.TemplateProperty, template),
                new DrawingStyleSetter(DrawingElement.WidthProperty, 13d)]),
            new DrawingStyleRule(DrawingStyleSelector.Scope, [new DrawingStyleSetter(DrawingElement.WidthProperty, 27d)])]);
        IDisposable? lease = null;
        try
        {
            using (DrawingStyles.BeginUpdate()) { lease = sheet.Attach(control, control); Assert.AreEqual(0, builds); }
            Assert.AreEqual(1, builds); Assert.AreEqual(27d, part!.Width); Assert.AreEqual(1, part.Copies);
            control.Width = 32; Assert.AreEqual(32d, part.Width); Assert.AreEqual(2, part.Copies);
            using (DrawingStyles.BeginUpdate())
            {
                control.Template = new DrawingControlTemplate(_ => new DrawingPanel { Theme = null });
                Assert.IsInstanceOfType<DrawingPanel>(control.TemplateRoot, "Local assignment is not deferred.");
                Assert.IsTrue(part.IsDisposed);
            }
        }
        finally { lease?.Dispose(); }
        using var explicitOwner = new DrawingTemplatedControl { Theme = null };
        using (DrawingStyles.BeginUpdate())
        {
            explicitOwner.SetStyleValue(DrawingTemplatedControl.TemplateProperty,
                new DrawingControlTemplate(_ => new DrawingPanel { Theme = null }));
            Assert.IsNull(explicitOwner.TemplateRoot);
            Assert.IsTrue(explicitOwner.ApplyTemplate()); Assert.IsNotNull(explicitOwner.TemplateRoot);
        }
        Assert.IsFalse(explicitOwner.ApplyTemplate());
    }

    [TestMethod]
    public void CanceledColdTemplateDoesNotBuildAndLiveReplacementStillRemovesPartsImmediately()
    {
        using var control = new DrawingTemplatedControl { Theme = null };
        var builds = 0;
        var template = new DrawingControlTemplate(_ => { builds++; return new DrawingPanel { Theme = null }; });
        using (DrawingStyles.BeginUpdate())
        {
            control.SetStyleValue(DrawingTemplatedControl.TemplateProperty, template);
            control.ClearStyleValue(DrawingTemplatedControl.TemplateProperty);
        }
        Assert.AreEqual(0, builds);
        control.Template = template; var first = control.TemplateRoot!;
        using (DrawingStyles.BeginUpdate())
        {
            control.Template = new DrawingControlTemplate(_ => new DrawingPanel { Theme = null });
            Assert.IsTrue(first.IsDisposed); Assert.IsNotNull(control.TemplateRoot);
        }
        var retired = new DrawingTemplatedControl { Theme = null };
        using (DrawingStyles.BeginUpdate())
        { retired.SetStyleValue(DrawingTemplatedControl.TemplateProperty, template); retired.Dispose(); }
        Assert.AreEqual(1, builds); Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }

    private sealed class MembershipProbe : DrawingPanel
    {
        public int LogicalReads;
        public override IReadOnlyList<IDrawingElement> LogicalChildren
        { get { LogicalReads++; return base.LogicalChildren; } }
    }

    [TestMethod]
    public void MixedAppendOnlyUpdatesVisitNewBranchesWithoutRescanningTheScopeRoot()
    {
        using var root = new MembershipProbe { Theme = null };
        var branches = Enumerable.Range(0, 40).Select(_ => new DrawingPanel { Theme = null }).ToArray();
        foreach (var branch in branches) root.Children.Add(branch);
        using var styles = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingElement.WidthProperty, 37d)])]).AttachScope(root);
        var buttons = Enumerable.Range(0, branches.Length).Select(_ => new DrawingButton { Theme = null }).ToArray();
        root.LogicalReads = 0;
        using (DrawingStyles.BeginUpdate())
            for (var index = 0; index < branches.Length; index++) branches[index].Children.Add(buttons[index]);
        Assert.AreEqual(0, root.LogicalReads, "Independent append-only changes must not rediscover the unchanged scope.");
        Assert.IsTrue(buttons.All(button => button.Width == 37));
        using (DrawingStyles.BeginUpdate())
        {
            DrawingTree.MoveVisual(buttons[0], branches[1].Children, 0);
            branches[2].Children.Remove(buttons[2]);
        }
        Assert.AreEqual(37d, buttons[0].Width); Assert.IsTrue(double.IsNaN(buttons[2].Width));
        Assert.IsFalse(buttons[2].IsDisposed);
    }

    [TestMethod]
    public void BulkMembershipReconcilesTheFinalScopeOnceAndKeepsTreeEventsImmediate()
    {
        using var root = new MembershipProbe { Theme = null };
        using var outside = new DrawingPanel { Theme = null };
        using var styles = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingElement.WidthProperty, 37d)])]).AttachScope(root);
        var buttons = Enumerable.Range(0, 100).Select(_ => new DrawingButton { Theme = null }).ToArray();
        var changes = 0; root.Children.ContentsChanged += (_, _) => changes++;
        root.LogicalReads = 0;
        using (DrawingStyles.BeginUpdate())
        {
            foreach (var button in buttons) root.Children.Add(button);
            Assert.AreEqual(100, changes);
            Assert.AreEqual(0, root.LogicalReads, "Appending a bulk viewport must not rescan scope membership per child.");
            Assert.IsTrue(buttons.All(button => ReferenceEquals(button.LogicalParent, root)));
        }
        Assert.IsTrue(root.LogicalReads < 10, "Membership is reconciled as one final scope, not 100 intermediate scopes.");
        Assert.IsTrue(buttons.All(button => button.Width == 37d));
        root.LogicalReads = 0;
        using (DrawingStyles.BeginUpdate())
        {
            foreach (var button in buttons.Take(50)) button.Dispose();
            foreach (var button in buttons.Skip(50)) DrawingTree.MoveVisual(button, outside.Children, outside.Children.Count);
            Assert.AreEqual(200, changes);
            Assert.AreEqual(0, root.Children.Count);
            Assert.AreEqual(0, root.LogicalReads, "Retiring parts must not scan the shrinking scope once per removal.");
        }
        Assert.IsTrue(root.LogicalReads < 10);
        Assert.IsTrue(buttons.Skip(50).All(button => !button.IsDisposed && double.IsNaN(button.Width)));
        foreach (var button in buttons) button.Dispose();
        using var fresh = new DrawingButton { Theme = null };
        root.Children.Add(fresh); Assert.AreEqual(37d, fresh.Width, "Outside a transaction style membership remains synchronous.");
        root.Children.Remove(fresh); Assert.IsTrue(double.IsNaN(fresh.Width));
    }

    [TestMethod]
    public void DisposedPendingHostAndReentrantTemplateCreationDoNotLeaveDeferredMembership()
    {
        using var root = new DrawingPanel { Theme = null };
        var builds = 0;
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingTemplatedControl.TemplateProperty,
                    new DrawingControlTemplate(_ => { builds++; return new DrawingTextBlock { Theme = null }; }))]),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>(),
                [new DrawingStyleSetter(DrawingElement.WidthProperty, 23d)])]);
        var lease = sheet.AttachScope(root);
        using var canceled = new DrawingButton { Theme = null };
        using (DrawingStyles.BeginUpdate()) { root.Children.Add(canceled); lease.Dispose(); }
        Assert.AreEqual(0, builds); Assert.IsNull(canceled.Template);
        using var healthyLease = sheet.AttachScope(root);
        using var live = new DrawingButton { Theme = null };
        using (DrawingStyles.BeginUpdate()) root.Children.Add(live);
        Assert.AreEqual(2, builds); Assert.AreEqual(23d, ((DrawingTextBlock)live.TemplateRoot!).Width);
        healthyLease.Dispose(); Assert.IsNull(live.TemplateRoot);
    }

    private sealed class StatePanel : DrawingPanel
    {
        public int StateReads;
        public bool Active;
        protected override IEnumerable<string> GetStyleStates()
        { StateReads++; return Active ? new[] { "active" } : Array.Empty<string>(); }
    }

    [TestMethod]
    public void UnrelatedPseudoStatesSkipMatchingButClassesAndRelevantAncestorStatesStayLive()
    {
        using var ancestor = new StatePanel { Theme = null };
        using var target = new DrawingButton { Theme = null };
        ancestor.Children.Add(target);
        using var styles = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForClass("accent"),
                [new DrawingStyleSetter(DrawingElement.WidthProperty, 37d)])]).Attach(target);
        var cascades = 0; var notifications = 0; var thread = Environment.CurrentManagedThreadId;
        ancestor.StyleChanged += (_, _) => notifications++;
        target.StyleChanged += (_, _) => notifications++;
        using var timing = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Subscribe(sample =>
        { if (sample.ThreadId == thread && sample.Stage == "Styles.Cascade.Refresh") cascades++; });
        target.OnPointerEntered();
        Assert.AreEqual(0, cascades); Assert.IsTrue(notifications > 0);
        target.StyleClasses.Add("accent"); Assert.AreEqual(37d, target.Width);
        target.StyleClasses.Remove("accent"); Assert.IsTrue(double.IsNaN(target.Width));

        using var conditional = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any.DescendantOf(
                DrawingStyleSelector.Not(DrawingStyleSelector.ForState("active"))),
                [new DrawingStyleSetter(DrawingElement.HeightProperty, 19d)])]).Attach(target);
        Assert.AreEqual(19d, target.Height);
        ancestor.Active = true; ancestor.InvalidateVisual(); Assert.IsTrue(double.IsNaN(target.Height));
        ancestor.Active = false; ancestor.InvalidateVisual(); Assert.AreEqual(19d, target.Height);
    }

    [TestMethod]
    public void KnownStateChangesKeepAncestorVariablesAndTemplateOwnerSelectorsLive()
    {
        using var ancestor = new StatePanel { Theme = null };
        using var target = new DrawingButton { Theme = null };
        ancestor.Children.Add(target);
        using var variables = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForState("active"), [], variables: [new("--label", "active")]),
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingContentControl.ContentProperty, new DrawingStyleVariableReference("--label", "idle"))])
        ]).AttachScope(ancestor);
        Assert.AreEqual("idle", target.Content);
        ancestor.Active = true; ancestor.InvalidateVisual(); Assert.AreEqual("active", target.Content);
        ancestor.Active = false; ancestor.InvalidateVisual(); Assert.AreEqual("idle", target.Content);

        using var owner = new DrawingButton { Theme = null, Template = new DrawingControlTemplate(_ => new DrawingButton { Theme = null }) };
        var part = (DrawingButton)owner.TemplateRoot!;
        using var templateStyle = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.Any.TemplateOf(DrawingStyleSelector.ForState("hover")),
                [new DrawingStyleSetter(DrawingElement.OpacityProperty, .5)])]).AttachScope(owner);
        owner.OnPointerEntered(); Assert.AreEqual(.5, part.Opacity);
        owner.OnPointerExited(); Assert.AreEqual(1d, part.Opacity);
    }

    [TestMethod]
    public void FailedHoverCallbackStillSettlesStylesAndReleasesItsTransaction()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton { Theme = null };
        scene.Children.Add(button);
        scene.Arrange(new Rect(0, 0, 120, 80)); button.Arrange(new Rect(0, 0, 120, 80));
        scene.OnLoaded();
        using var styles = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForState("hover"),
                [new DrawingStyleSetter(DrawingElement.OpacityProperty, .5)])]).Attach(button);
        button.PointerEntered += (_, _) => throw new InvalidOperationException("input callback");
        Assert.Throws<Exception>(() => scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 10, Y = 10 }));
        Assert.AreEqual(.5, button.Opacity);
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
        scene.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));
        Assert.AreEqual(1d, button.Opacity);
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }

    [TestMethod]
    public void PaintInvalidationsPublishOnlyFinalStateButDamageAndStateReadsRemainLive()
    {
        using var panel = new StatePanel();
        var changes = 0; var damage = 0;
        panel.StyleChanged += (_, _) => changes++;
        panel.Invalidated += (_, _) => damage++;
        using (DrawingStyles.BeginUpdate())
        {
            for (var index = 0; index < 100; index++)
            { panel.Active = index % 2 != 0; panel.InvalidateVisual(); }
            Assert.AreEqual(0, panel.StateReads);
            Assert.AreEqual(0, changes);
            Assert.AreEqual(100, damage, "Damage notification must not wait for a style transaction.");
            CollectionAssert.AreEqual(new[] { "active" }, panel.StyleStates.ToArray());
            panel.StateReads = 0;
            using (DrawingStyles.BeginUpdate()) panel.InvalidateVisual();
            Assert.AreEqual(0, panel.StateReads, "Nested scopes merge without publishing intermediate state.");
        }
        Assert.AreEqual(1, panel.StateReads);
        Assert.AreEqual(1, changes);
        panel.Active = false; panel.InvalidateVisual();
        Assert.AreEqual(2, panel.StateReads);
        Assert.AreEqual(2, changes, "Outside a transaction state changes are synchronous.");
    }

    [TestMethod]
    public void FinalPseudoStatesResolveStylesWithoutDelayingInputPolicy()
    {
        using var parent = new DrawingPanel(); using var button = new DrawingButton();
        parent.Children.Add(button);
        using var lease = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForState("disabled"),
                [new DrawingStyleSetter(DrawingButton.ContentProperty, "disabled")])]).Attach(button);
        using (DrawingStyles.BeginUpdate())
        {
            parent.IsEnabled = false;
            Assert.IsFalse(button.IsInputEnabled);
            Assert.IsTrue(button.StyleStates.Contains("disabled"));
            parent.IsEnabled = true; parent.IsEnabled = false;
        }
        Assert.AreEqual("disabled", button.Content);
        parent.IsEnabled = true; Assert.IsNull(button.Content);
    }

    [TestMethod]
    public void DisposedPendingStatesAreSkippedAndReentrantStatePublicationSettles()
    {
        var retired = new StatePanel(); retired.StyleChanged += (_, _) => { };
        using (DrawingStyles.BeginUpdate()) { retired.InvalidateVisual(); retired.Dispose(); }
        Assert.AreEqual(0, retired.StateReads);
        using var panel = new StatePanel(); var changes = 0;
        panel.StyleChanged += (_, _) =>
        {
            changes++;
            if (panel.Active) { panel.Active = false; panel.InvalidateVisual(); }
        };
        using (DrawingStyles.BeginUpdate()) { panel.Active = true; panel.InvalidateVisual(); }
        Assert.AreEqual(2, changes);
        Assert.AreEqual(0, panel.StyleStates.Count);
        panel.InvalidateVisual(); Assert.AreEqual(2, changes);
    }

    [TestMethod]
    public void NestedUpdatesResolveOnlyCommittedAncestryAndRestoreSynchronousUpdates()
    {
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null };
        var builds = 0;
        var theme = new DrawingControlTheme(typeof(DrawingButton), template: new DrawingControlTemplate(_ =>
        { builds++; return new DrawingTextBlock { Text = "final" }; }));
        second.Resources[typeof(DrawingButton)] = theme;
        using var button = new DrawingButton();
        using (DrawingStyles.BeginUpdate())
        {
            first.Children.Add(button);
            using (DrawingStyles.BeginUpdate()) DrawingTree.MoveVisual(button, second.Children, 0);
            Assert.AreEqual(0, builds);
            Assert.AreSame(second, button.LogicalParent);
        }
        Assert.AreEqual(1, builds); Assert.IsNotNull(button.TemplateRoot);
        second.Resources.Remove(typeof(DrawingButton));
        Assert.IsNull(button.TemplateRoot, "Outside a transaction updates must remain synchronous.");
    }

    [TestMethod]
    public void RetiredTargetsDoNotBuildTemplatesAndFailingFlushReleasesTheScope()
    {
        using var parent = new DrawingPanel { Theme = null };
        var builds = 0;
        parent.Resources[typeof(DrawingButton)] = new DrawingControlTheme(typeof(DrawingButton),
            template: new DrawingControlTemplate(_ => { builds++; return new DrawingTextBlock(); }));
        var retired = new DrawingButton();
        using (DrawingStyles.BeginUpdate()) { parent.Children.Add(retired); retired.Dispose(); }
        Assert.AreEqual(0, builds);

        var invalid = new DrawingButton();
        parent.Resources[typeof(DrawingButton)] = new object();
        Assert.Throws<Exception>(() => { using var update = DrawingStyles.BeginUpdate(); parent.Children.Add(invalid); });
        invalid.Dispose();
        Assert.IsNull(BindableInheritedReadScope.Current, "A failed style flush must release its inherited-read scope.");
        parent.Resources[typeof(DrawingButton)] = new DrawingControlTheme(typeof(DrawingButton),
            template: new DrawingControlTemplate(_ => { builds++; return new DrawingTextBlock(); }));
        using var healthy = new DrawingButton(); parent.Children.Add(healthy);
        Assert.AreEqual(1, builds, "A failed flush must not retain a thread-local deferred scope.");
    }
}
