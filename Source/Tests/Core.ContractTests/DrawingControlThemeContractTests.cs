using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingControlThemeContractTests
{
    private sealed class SubscriptionCountingButton : DrawingButton, IDrawingElement
    {
        public int ResourceParentReads;
        public bool FailNextResourceParentRead;
        IDrawingElement? IDrawingElement.LogicalParent
        { get { ResourceParentReads++; if (FailNextResourceParentRead) { FailNextResourceParentRead = false; throw new InvalidOperationException("resource parent"); } return base.LogicalParent; } }
    }

    [TestMethod]
    public void FailedThemeSubscriptionRewireIsRetriedOnRefresh()
    {
        using var parent = new DrawingPanel { Theme = null };
        parent.Resources[typeof(SubscriptionCountingButton)] = ButtonTheme("theme");
        using var button = new SubscriptionCountingButton(); parent.Children.Add(button);
        button.FailNextResourceParentRead = true;
        Assert.ThrowsExactly<InvalidOperationException>(button.OnAncestryChanged);
        button.ResourceParentReads = 0;
        button.RefreshControlTheme();
        Assert.IsTrue(button.ResourceParentReads > 0);
        parent.Resources[typeof(SubscriptionCountingButton)] = ButtonTheme("updated");
        Assert.AreEqual("updated", button.Content);
    }

    // A cached page detached from the scene (another tab shows) cannot see the scene's theme resources; that is not a theme
    // change. Withdrawing the theme there rebuilt every template of the page on each return (Workbench warm re-entry).
    [TestMethod]
    public void UnmountedControlKeepsItsSceneThemeUntilRemounted()
    {
        using var scene = new DrawingScene(null);
        scene.Resources[typeof(SubscriptionCountingButton)] = ButtonTheme("scene");
        using var host = new DrawingPanel { Theme = null };
        using var page = new DrawingPanel { Theme = null };
        using var button = new SubscriptionCountingButton();
        page.Children.Add(button); host.Children.Add(page); scene.Children.Add(host);
        Assert.AreEqual("scene", button.Content);
        host.Children.Remove(page);
        Assert.AreEqual("scene", button.Content, "An unmounted page keeps the theme it had in the scene.");
        host.Children.Add(page);
        Assert.AreEqual("scene", button.Content);
        scene.Resources[typeof(SubscriptionCountingButton)] = ButtonTheme("updated");
        Assert.AreEqual("updated", button.Content, "Once mounted, theme changes apply as before.");
    }

    [TestMethod]
    public void ThemesFromSceneLessParentsStillFollowTheirAncestry()
    {
        using var themed = new DrawingPanel { Theme = null };
        using var plain = new DrawingPanel { Theme = null };
        themed.Resources[typeof(SubscriptionCountingButton)] = ButtonTheme("themed");
        using var button = new SubscriptionCountingButton(); themed.Children.Add(button);
        Assert.AreEqual("themed", button.Content);
        DrawingTree.MoveVisual(button, plain.Children, 0);
        Assert.IsNull(button.Content, "Outside any scene, moving to an unthemed parent withdraws the theme.");
    }

    [TestMethod]
    public void UnmountedThemedControlsAreCollectable()
    {
        using var scene = new DrawingScene(null);
        scene.Resources[typeof(SubscriptionCountingButton)] = ButtonTheme("scene");
        using var host = new DrawingPanel { Theme = null };
        scene.Children.Add(host);
        var detached = MountAndUnmount(host);
        for (var i = 0; i < 3 && detached.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        Assert.IsFalse(detached.IsAlive, "A kept theme must not keep a dropped page alive.");
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference MountAndUnmount(DrawingPanel host)
    {
        var page = new DrawingPanel { Theme = null };
        var button = new SubscriptionCountingButton();
        page.Children.Add(button); host.Children.Add(page);
        Assert.AreEqual("scene", button.Content);
        host.Children.Remove(page);
        return new WeakReference(button);
    }

    [TestMethod]
    public void ResourceChangesReuseThemeSubscriptionsUntilAncestryOrSourceChanges()
    {
        using var first = new DrawingPanel { Theme = null };
        using var second = new DrawingPanel { Theme = null };
        first.Resources[typeof(SubscriptionCountingButton)] = ButtonTheme("first");
        second.Resources[typeof(SubscriptionCountingButton)] = ButtonTheme("second");
        using var button = new SubscriptionCountingButton(); first.Children.Add(button);
        Assert.AreEqual("first", button.Content);
        button.ResourceParentReads = 0;
        var unused = new DrawingResourceDictionary();
        button.Resources.MergedDictionaries.Add(unused);
        button.Resources.MergedDictionaries.Remove(unused);
        Assert.AreEqual(0, button.ResourceParentReads,
            "Resource graph changes require lookup, not rebuilding an unchanged ancestry subscription chain.");
        DrawingTree.MoveVisual(button, second.Children, 0);
        Assert.IsTrue(button.ResourceParentReads > 0);
        Assert.AreEqual("second", button.Content);
        first.Resources[typeof(SubscriptionCountingButton)] = ButtonTheme("retired");
        Assert.AreEqual("second", button.Content);
        button.Theme = null;
        Assert.IsNull(button.Content);
        button.ClearValue(DrawingControl.ThemeProperty);
        Assert.AreEqual("second", button.Content);
        second.Resources[typeof(SubscriptionCountingButton)] = ButtonTheme("updated");
        Assert.AreEqual("updated", button.Content);
    }

    [TestMethod]
    public void ThemePreservesAnimationDeclarationsAndRevokesThemOnReplacement()
    {
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton(); scene.Children.Add(button);
        var timeline = new DrawingDoubleKeyframeTimeline([
            new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, 0.2)], TimeSpan.FromMilliseconds(100));
        var animated = new DrawingControlTheme(typeof(DrawingButton), new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForClass("active"), [], animations: [
                DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty, timeline)])]));
        button.Theme = new DrawingControlTheme(typeof(DrawingButton), basedOn: animated);
        button.StyleClasses.Add("active");
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.6d, button.Opacity, 1e-12);
        button.Theme = null;
        Assert.AreEqual(1d, button.Opacity);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(1d, button.Opacity);
    }

    private static DrawingControlTheme ButtonTheme(string normal, string? disabled = null)
    {
        var rules = new List<DrawingStyleRule>
        {
            new(DrawingStyleSelector.Any,
                [new DrawingStyleSetter(DrawingButton.ContentProperty, normal)])
        };
        if (disabled is not null)
            rules.Add(new DrawingStyleRule(DrawingStyleSelector.ForState("disabled"),
                [new DrawingStyleSetter(DrawingButton.ContentProperty, disabled)],
                BindableValuePriority.StyleTrigger));
        return new DrawingControlTheme(typeof(DrawingButton), new DrawingStyleSheet(rules));
    }

    [TestMethod]
    public void ImplicitThemeStateAndOrdinaryStyleUseDistinctPriorities()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        panel.Resources[typeof(DrawingButton)] = ButtonTheme("theme", "theme-disabled");
        Assert.AreEqual("theme", button.Content);
        Assert.AreEqual(ValueSource.Theme, button.GetValueSource(DrawingButton.ContentProperty));
        button.IsEnabled = false;
        Assert.AreEqual("theme-disabled", button.Content);
        Assert.AreEqual(ValueSource.ThemeTrigger, button.GetValueSource(DrawingButton.ContentProperty));

        var normalStyle = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.Any,
                [new DrawingStyleSetter(DrawingButton.ContentProperty, "style")])]);
        using var styleLease = normalStyle.Attach(button);
        Assert.AreEqual("style", button.Content);
        Assert.AreEqual(ValueSource.Style, button.GetValueSource(DrawingButton.ContentProperty));
        button.Content = "local";
        Assert.AreEqual("local", button.Content);
        button.ClearValue(DrawingButton.ContentProperty);
        Assert.AreEqual("style", button.Content);
        styleLease.Dispose();
        Assert.AreEqual("theme-disabled", button.Content);
        button.IsEnabled = true;
        Assert.AreEqual("theme", button.Content);
        panel.Resources.Remove(typeof(DrawingButton));
        Assert.IsNull(button.Content);
        Assert.AreEqual(ValueSource.Default, button.GetValueSource(DrawingButton.ContentProperty));
    }

    [TestMethod]
    public void ThemeVariantInheritsAndReparentingChangesImplicitTheme()
    {
        using var scene = new DrawingScene(null);
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        scene.Children.Add(first); scene.Children.Add(second); scene.OnLoaded();
        using var button = new DrawingButton();
        first.Resources[typeof(DrawingButton)] = ButtonTheme("first-default");
        first.Resources.ThemeDictionaries["dark"] = new DrawingResourceDictionary
        { [typeof(DrawingButton)] = ButtonTheme("first-dark") };
        second.Resources[typeof(DrawingButton)] = ButtonTheme("second-default");
        first.Children.Add(button);
        Assert.AreEqual("first-default", button.Content);
        first.ThemeVariant = "dark";
        Assert.AreEqual("dark", button.ThemeVariant);
        Assert.AreEqual("first-dark", button.Content);
        first.Resources.ThemeDictionaries["dark"][typeof(DrawingButton)] = ButtonTheme("updated-dark");
        Assert.AreEqual("updated-dark", button.Content);
        DrawingTree.MoveVisual(button, second.Children, 0);
        Assert.AreEqual("second-default", button.Content);
        second.ThemeVariant = "dark";
        Assert.AreEqual("second-default", button.Content, "A missing themed entry falls back to the local dictionary.");
        second.Resources.ThemeDictionaries["dark"] = new DrawingResourceDictionary
        { [typeof(DrawingButton)] = ButtonTheme("second-dark") };
        Assert.AreEqual("second-dark", button.Content);
        second.ThemeVariant = null;
        Assert.AreEqual("second-default", button.Content);
    }

    [TestMethod]
    public void ExplicitThemeAndLocalNullOverrideResourceLookup()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        panel.Resources[typeof(DrawingButton)] = ButtonTheme("implicit");
        button.Theme = ButtonTheme("explicit");
        Assert.AreEqual("explicit", button.Content);
        panel.Resources[typeof(DrawingButton)] = ButtonTheme("changed");
        Assert.AreEqual("explicit", button.Content);
        button.Theme = null;
        Assert.IsNull(button.Content);
        button.ClearValue(DrawingControl.ThemeProperty);
        Assert.AreEqual("changed", button.Content);
    }

    [TestMethod]
    public void BasedOnThemeInheritsTemplateAndAllowsStyleAndLocalOverrides()
    {
        using var panel = new DrawingPanel();
        using var control = new DrawingContentControl();
        panel.Children.Add(control);
        var baseTemplate = new DrawingControlTemplate(_ => new DrawingButton());
        var baseTheme = new DrawingControlTheme(typeof(DrawingTemplatedControl),
            new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
                [new DrawingStyleSetter(DrawingElement.WidthProperty, 20d)])]), baseTemplate);
        var theme = new DrawingControlTheme(typeof(DrawingContentControl),
            new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
                [new DrawingStyleSetter(DrawingElement.WidthProperty, 30d)])]), basedOn: baseTheme);
        panel.Resources[typeof(DrawingContentControl)] = theme;
        Assert.AreEqual(30d, control.Width);
        Assert.AreEqual(ValueSource.Theme, control.GetValueSource(DrawingElement.WidthProperty));
        Assert.AreSame(baseTemplate, control.Template);
        Assert.AreEqual(ValueSource.Theme, control.GetValueSource(DrawingTemplatedControl.TemplateProperty));
        var firstRoot = control.TemplateRoot;
        Assert.IsNotNull(firstRoot);

        var styleTemplate = new DrawingControlTemplate(_ => new DrawingPanel());
        var style = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
            [new DrawingStyleSetter(DrawingElement.WidthProperty, 40d),
             new DrawingStyleSetter(DrawingTemplatedControl.TemplateProperty, styleTemplate)])]);
        using var styleLease = style.Attach(control);
        Assert.AreEqual(40d, control.Width);
        Assert.AreSame(styleTemplate, control.Template);
        Assert.IsTrue(firstRoot.IsDisposed);
        control.Width = 50;
        Assert.AreEqual(50d, control.Width);
        control.ClearValue(DrawingElement.WidthProperty);
        Assert.AreEqual(40d, control.Width);
        styleLease.Dispose();
        Assert.AreEqual(30d, control.Width);
        Assert.AreSame(baseTemplate, control.Template);
        panel.Resources.Remove(typeof(DrawingContentControl));
        Assert.IsNull(control.Template);
        Assert.IsNull(control.TemplateRoot);
        Assert.IsTrue(double.IsNaN(control.Width));
    }

    [TestMethod]
    public void InvalidThemeResourceDoesNotDetachPreviousThemeAndDisposalStopsListening()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        panel.Resources[typeof(DrawingButton)] = ButtonTheme("valid");
        Assert.AreEqual("valid", button.Content);
        Assert.ThrowsExactly<InvalidOperationException>(() => panel.Resources[typeof(DrawingButton)] = 42);
        Assert.AreEqual("valid", button.Content);
        panel.Resources[typeof(DrawingButton)] = ButtonTheme("restored");
        Assert.AreEqual("restored", button.Content);
        button.Dispose();
        panel.Resources[typeof(DrawingButton)] = 42;
    }

    [TestMethod]
    public void ThemeVariantAlsoSelectsStyleResourcesAndResourceVariables()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        panel.Resources["caption"] = "normal";
        panel.Resources["size"] = 10d;
        panel.Resources.ThemeDictionaries["dark"] = new DrawingResourceDictionary
        { ["caption"] = "dark", ["size"] = 20d };
        var sheet = new DrawingStyleSheet(
            [new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                [new DrawingStyleSetter(DrawingButton.ContentProperty,
                    new DrawingStyleResourceReference("caption")),
                 new DrawingStyleSetter(DrawingElement.WidthProperty,
                    new DrawingStyleVariableReference("--size"))])],
            [new DrawingStyleVariable("--size", new DrawingStyleResourceReference("size"))]);
        using var lease = sheet.Attach(button);
        Assert.AreEqual("normal", button.Content);
        Assert.AreEqual(10d, button.Width);
        panel.ThemeVariant = "dark";
        Assert.AreEqual("dark", button.Content);
        Assert.AreEqual(20d, button.Width);
        panel.Resources.ThemeDictionaries["dark"]["size"] = 25d;
        Assert.AreEqual(25d, button.Width);
        panel.ThemeVariant = null;
        Assert.AreEqual("normal", button.Content);
        Assert.AreEqual(10d, button.Width);
    }

    [TestMethod]
    public void ThemeConstructionRejectsIncompatibleTargetsAndRecursiveSetters()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingControlTheme(typeof(DrawingElement)));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingControlTheme(typeof(DrawingControl),
            template: new DrawingControlTemplate(_ => new DrawingPanel())));
        Assert.IsNotNull(new DrawingControlTheme(typeof(DrawingButton),
            template: new DrawingControlTemplate(_ => new DrawingPanel())).Template);
        var panelTheme = new DrawingControlTheme(typeof(DrawingTextBox));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingControlTheme(typeof(DrawingButton),
            basedOn: panelTheme));
        var recursive = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any,
            [new DrawingStyleSetter(DrawingControl.ThemeProperty, null)])]);
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingControlTheme(typeof(DrawingButton), recursive));
    }

    [TestMethod]
    public void CompositeThemeValidationChecksLaterSettersAndPreservesTemplatePartRules()
    {
        var selector = DrawingStyleSelector.Any;
        for (var index = 0; index < 12; index++)
            selector = selector.And(DrawingStyleSelector.Not(DrawingStyleSelector.ForClass("excluded-" + index)));
        var invalid = new DrawingStyleSheet([new DrawingStyleRule(selector, [
            new(DrawingElement.WidthProperty, 20d), new(DrawingElement.HeightProperty, 30d),
            new(DrawingStack.SpacingProperty, 7d)])]);
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingControlTheme(typeof(DrawingButton), invalid));

        var part = DrawingStyleSelector.ForType<DrawingStack>().TemplateOf(DrawingStyleSelector.Scope);
        var theme = new DrawingControlTheme(typeof(DrawingButton), new DrawingStyleSheet([
            new DrawingStyleRule(part, [new DrawingStyleSetter(DrawingStack.SpacingProperty, 7d)])]),
            new DrawingControlTemplate(_ => new DrawingStack { Theme = null }));
        using var button = new DrawingButton { Theme = theme };
        Assert.AreEqual(7d, ((DrawingStack)button.TemplateRoot!).Spacing);
        var recursivePart = new DrawingStyleSheet([new DrawingStyleRule(part, [
            new(DrawingStack.SpacingProperty, 7d), new(DrawingElement.ThemeVariantProperty, "dark")])]);
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingControlTheme(typeof(DrawingButton), recursivePart));
    }

    [TestMethod]
    public void ThemeNormalizationPreservesCssOnlyMotionAndWithdrawsItOnReplacement()
    {
        var sheet = DrawingCssMotionContractTests.Compile(
            "@keyframes fade { from { opacity: 0; } to { opacity: 1; } } DrawingButton { animation: fade 1s linear forwards; }");
        var theme = new DrawingControlTheme(typeof(DrawingButton), sheet);
        using var scene = new DrawingScene(null);
        scene.OnLoaded();
        using var button = new DrawingButton { Theme = theme };
        scene.Children.Add(button);
        scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(500));
        Assert.AreEqual(.5, button.Opacity, 1e-8);
        scene.AnimationsEnabled = false;
        Assert.AreEqual(1d, button.Opacity);
        scene.AnimationsEnabled = true;
        scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(250));
        Assert.AreEqual(.75, button.Opacity, 1e-8);
        button.Theme = null;
        Assert.AreEqual(1d, button.Opacity);
        Assert.AreNotEqual(ValueSource.Animation, button.GetValueSource(DrawingElement.OpacityProperty));
        scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(500));
        Assert.AreEqual(1d, button.Opacity);
    }

    [TestMethod]
    public void CssThemeMotionKeepsTheExistingRecursivePropertyBoundary()
    {
        var motion = new DrawingCssMotion(names: [new("variant", DrawingCssKeyframeTrack.Create(
            DrawingElement.ThemeVariantProperty, [new(0, "light"), new(1, "dark")],
            static (first, second, progress) => progress < .5 ? first : second))]);
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any, [], cssMotion: motion)]);
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingControlTheme(typeof(DrawingButton), sheet));
        var descriptor = DrawingCssProperty.Create(DrawingElement.ThemeVariantProperty,
            static (first, second, progress) => progress < .5 ? first : second);
        var transition = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Any, [],
            cssMotion: new DrawingCssMotion(transitionProperties: [descriptor]))]);
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingControlTheme(typeof(DrawingButton), transition));
    }

    [TestMethod]
    public void WrongTargetResourceFailsWithoutReplacingCurrentTheme()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        panel.Resources[typeof(DrawingButton)] = ButtonTheme("initial");
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            panel.Resources[typeof(DrawingButton)] = new DrawingControlTheme(typeof(DrawingTextBox)));
        Assert.AreEqual("initial", button.Content);
        panel.Resources[typeof(DrawingButton)] = ButtonTheme("replaced");
        Assert.AreEqual("replaced", button.Content);
    }
}
