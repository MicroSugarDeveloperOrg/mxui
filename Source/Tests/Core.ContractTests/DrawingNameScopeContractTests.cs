using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingNameScopeContractTests
{
    [TestMethod]
    public void GeneratedScopeWithdrawsBorrowedChildrenWhenRootIsDisposed()
    {
        using var root = new DrawingPanel();
        using var child = new DrawingButton();
        root.Children.Add(child);
        var scope = DrawingTree.AttachGeneratedNameScope(root, ("root", root), ("child", child));
        Assert.AreSame(child, DrawingTree.FindName(child, "child"));
        Assert.AreEqual("child", child.Name);
        Assert.AreEqual("root", root.Name);

        root.Dispose();
        Assert.IsNull(DrawingTree.GetNameScope(root));
        Assert.IsNull(scope.Find("root"));
        Assert.IsNull(scope.Find("child"));
        Assert.IsFalse(child.IsDisposed);
    }

    [TestMethod]
    [DataRow("Name")]
    [DataRow("x:Name")]
    public void XamlNamesUseTheGeneratedScopeAttachment(string attribute)
    {
        var generated = DrawingXamlObjectCompiler.Compile(
            $$"""
            <DrawingPanel xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                <DrawingButton {{attribute}}="child" />
            </DrawingPanel>
            """, "Generated", "NamedPage",
            new Dictionary<string, DrawingXamlObjectSymbol>
            {
                ["DrawingPanel"] = new("global::MicroSugar.Mxui.DrawControls.DrawingPanel", DrawingXamlContentKind.Children, []),
                ["DrawingButton"] = new("global::MicroSugar.Mxui.DrawControls.DrawingButton", DrawingXamlContentKind.None, [])
            }, new Dictionary<string, DrawingCssPropertySymbol>());

        StringAssert.Contains(generated, "DrawingTree.AttachGeneratedObjectNameScope");
        StringAssert.Contains(generated, "(\"child\",");
    }

    [TestMethod]
    public void RuntimeNamesAreExplicitAndBindingsFollowRegistrationChanges()
    {
        using var root = new DrawingPanel();
        using var child = new DrawingButton { Name = "source", Width = 12 };
        using var target = new DrawingButton { Height = 7 };
        root.Children.Add(child);
        root.Children.Add(target);
        Assert.IsNull(target.FindName("source"));
        Assert.ThrowsExactly<InvalidOperationException>(() => root.RegisterName(child.Name, child));

        DrawingTree.SetNameScope(root, new DrawingNameScope());
        using var binding = target.SetSourceBinding(DrawingElement.WidthProperty,
            DrawingSourceReference.ElementName("source"), element => element.Width, nameof(IView.Width));
        Assert.IsNull(target.FindName(child.Name));
        root.RegisterName(child.Name, child);
        Assert.AreSame(child, target.FindName("source"));
        Assert.AreEqual(12d, target.Width);

        child.Name = "renamed";
        Assert.AreSame(child, target.FindName("source"));
        Assert.IsNull(target.FindName("renamed"));
        root.UnregisterName("source");
        Assert.IsNull(target.FindName("source"));
        root.RegisterName(child.Name, child);
        Assert.AreSame(child, target.FindName("renamed"));
        Assert.ThrowsExactly<InvalidOperationException>(() => root.RegisterName("renamed", target));
        child.Dispose();
        Assert.IsNull(target.FindName("renamed"));
    }

    [TestMethod]
    public void InstanceLookupsKeepPrivateScopesAndSupportNonvisualObjects()
    {
        using var root = new DrawingPanel();
        using var inner = new DrawingPanel();
        root.Children.Add(inner);
        DrawingTree.SetNameScope(root, new DrawingNameScope());
        DrawingTree.SetNameScope(inner, new DrawingNameScope());
        var metadata = new object();

        root.RegisterName("marker", metadata);
        Assert.AreSame(metadata, root.FindName("marker"));
        Assert.IsNull(inner.FindName("marker"));
        Assert.ThrowsExactly<ArgumentException>(() => inner.UnregisterName("marker"));
        inner.RegisterName("marker", inner);
        Assert.AreSame(inner, inner.FindName("marker"));
        inner.UnregisterName("marker");
        Assert.IsNull(inner.FindName("marker"));
        Assert.AreSame(metadata, root.FindName("marker"));
    }

    [TestMethod]
    public void NearestScopeShadowsOuterScopeWithoutSearchingPastMissingName()
    {
        using var root = new DrawingPanel();
        using var inner = new DrawingPanel();
        using var target = new DrawingButton();
        using var outerNamed = new DrawingButton();
        using var innerNamed = new DrawingButton();
        root.Children.Add(inner);
        inner.Children.Add(target);
        var outerScope = new DrawingNameScope();
        var innerScope = new DrawingNameScope();
        DrawingTree.SetNameScope(root, outerScope);
        DrawingTree.SetNameScope(inner, innerScope);
        outerScope.Register("item", outerNamed);

        Assert.IsNull(DrawingTree.FindName(target, "item"));
        innerScope.Register("item", innerNamed);
        Assert.AreSame(innerNamed, DrawingTree.FindName(target, "item"));
        Assert.ThrowsExactly<InvalidOperationException>(() => innerScope.Register("item", outerNamed));
        Assert.IsFalse(innerScope.Unregister("item", outerNamed));
        Assert.IsTrue(innerScope.Unregister("item", innerNamed));
        Assert.IsNull(DrawingTree.FindName(target, "item"));
    }

    [TestMethod]
    public void ElementNameBindingTracksRegistrationAndScopeSwitch()
    {
        using var first = new DrawingPanel();
        using var second = new DrawingPanel();
        using var target = new DrawingButton();
        using var firstSource = new DrawingButton { Width = 12 };
        using var secondSource = new DrawingButton { Width = 27 };
        var firstScope = new DrawingNameScope();
        var secondScope = new DrawingNameScope();
        DrawingTree.SetNameScope(first, firstScope);
        DrawingTree.SetNameScope(second, secondScope);
        first.Children.Add(target);
        target.SetStyleValue(DrawingElement.HeightProperty, 3d);
        using var binding = target.SetSourceBinding(DrawingElement.HeightProperty,
            DrawingSourceReference.ElementName("source"), element => element.Width, nameof(IView.Width));
        Assert.AreEqual(3d, target.Height);
        Assert.AreEqual(ValueSource.Binding, target.GetValueSource(DrawingElement.HeightProperty));

        firstScope.Register("source", firstSource);
        Assert.AreEqual(12d, target.Height);
        firstSource.Width = 15;
        Assert.AreEqual(15d, target.Height);

        DrawingTree.MoveVisual(target, second.Children, 0);
        Assert.AreEqual(3d, target.Height);
        secondScope.Register("source", secondSource);
        Assert.AreEqual(27d, target.Height);
        firstSource.Width = 16;
        Assert.AreEqual(27d, target.Height);

        binding.Dispose();
        Assert.AreEqual(3d, target.Height);
        Assert.AreEqual(ValueSource.Style, target.GetValueSource(DrawingElement.HeightProperty));
    }

    [TestMethod]
    public void ElementNameBindingSharesFallbackNullConverterAndDynamicOptionSemantics()
    {
        using var panel = new DrawingPanel();
        using var target = new DrawingButton();
        using var source = new DrawingButton();
        panel.Children.Add(target);
        target.SetStyleValue(DrawingElement.WidthProperty, 9d);
        panel.Resources["fallback"] = 4d;
        panel.Resources["null"] = 1d;
        panel.Resources["offset"] = 2d;
        var scope = new DrawingNameScope();
        DrawingTree.SetNameScope(panel, scope);
        using var binding = target.SetSourceBinding(DrawingElement.WidthProperty,
            DrawingSourceReference.ElementName("source"), element => ((DrawingButton)element).Content,
            nameof(DrawingButton.Content),
            new DrawingBindingValueOptions(true, new DrawingBindingDynamicResource("fallback", typeof(double)),
                true, new DrawingBindingDynamicResource("null", typeof(double)),
                new DrawingBindingValueConverter((value, parameter) =>
                    value is string text ? text.Length + (double)parameter! : null),
                true, new DrawingBindingDynamicResource("offset", typeof(double))));
        Assert.AreEqual(4d, target.Width);
        scope.Register("source", source);
        Assert.AreEqual(1d, target.Width);
        source.Content = "AB";
        Assert.AreEqual(4d, target.Width);
        panel.Resources["offset"] = 3d;
        Assert.AreEqual(5d, target.Width);
        panel.Resources.Remove("offset");
        Assert.AreEqual(9d, target.Width);
        panel.Resources["offset"] = 2d;
        Assert.AreEqual(4d, target.Width);
        source.Content = null;
        panel.Resources["null"] = 6d;
        Assert.AreEqual(6d, target.Width);
        scope.Unregister("source", source);
        panel.Resources["fallback"] = 7d;
        Assert.AreEqual(7d, target.Width);
        binding.Dispose();
        panel.Resources["fallback"] = 8d;
        Assert.AreEqual(9d, target.Width);
    }

    [TestMethod]
    public void ElementNameTypedPathRebuildsIntermediateSubscriptionsAndFallsBack()
    {
        using var panel = new DrawingPanel();
        using var target = new DrawingButton();
        using var source = new DrawingContentControl();
        using var first = new DrawingButton { Width = 12 };
        using var second = new DrawingButton { Width = 20 };
        panel.Children.Add(target);
        var scope = new DrawingNameScope();
        DrawingTree.SetNameScope(panel, scope);
        target.SetStyleValue(DrawingElement.HeightProperty, 3d);
        using var binding = target.SetSourceBinding(DrawingElement.HeightProperty,
            DrawingSourceReference.ElementName("source"),
            new DrawingBindingValueOptions(true, 5d, false, null),
            new DrawingBindingPathSegment(typeof(DrawingContentControl),
                static value => ((DrawingContentControl)value).Content, nameof(DrawingContentControl.Content)),
            new DrawingBindingPathSegment(typeof(DrawingButton),
                static value => ((DrawingButton)value).Width, nameof(DrawingButton.Width)));
        Assert.AreEqual(5d, target.Height);
        scope.Register("source", source);
        Assert.AreEqual(5d, target.Height);
        source.Content = first;
        Assert.AreEqual(12d, target.Height);
        first.Width = 13;
        Assert.AreEqual(13d, target.Height);
        source.Content = second;
        Assert.AreEqual(20d, target.Height);
        first.Width = 14;
        Assert.AreEqual(20d, target.Height);
        second.Width = 21;
        Assert.AreEqual(21d, target.Height);
        source.Content = null;
        Assert.AreEqual(5d, target.Height);
        binding.Dispose();
        Assert.AreEqual(3d, target.Height);
    }

    [TestMethod]
    public void SourceTypedPathTracksDynamicOptionsAndWithdrawsSubscriptions()
    {
        using var panel = new DrawingPanel();
        using var target = new DrawingButton();
        using var source = new DrawingContentControl();
        using var leaf = new DrawingButton();
        panel.Children.Add(target);
        panel.Resources["fallback"] = 4d;
        panel.Resources["null"] = 1d;
        panel.Resources["offset"] = 2d;
        var scope = new DrawingNameScope();
        DrawingTree.SetNameScope(panel, scope);
        target.SetStyleValue(DrawingElement.WidthProperty, 9d);
        using var binding = target.SetSourceBinding(DrawingElement.WidthProperty,
            DrawingSourceReference.ElementName("source"),
            new DrawingBindingValueOptions(true, new DrawingBindingDynamicResource("fallback", typeof(double)),
                true, new DrawingBindingDynamicResource("null", typeof(double)),
                new DrawingBindingValueConverter((value, parameter) =>
                    value is string text ? text.Length + (double)parameter! : null),
                true, new DrawingBindingDynamicResource("offset", typeof(double))),
            new DrawingBindingPathSegment(typeof(DrawingContentControl),
                static value => ((DrawingContentControl)value).Content, nameof(DrawingContentControl.Content)),
            new DrawingBindingPathSegment(typeof(DrawingButton),
                static value => ((DrawingButton)value).Content, nameof(DrawingButton.Content)));
        Assert.AreEqual(4d, target.Width);
        scope.Register("source", source);
        source.Content = leaf;
        Assert.AreEqual(1d, target.Width);
        leaf.Content = "AB";
        Assert.AreEqual(4d, target.Width);
        panel.Resources["offset"] = 3d;
        Assert.AreEqual(5d, target.Width);
        leaf.Content = null;
        panel.Resources["null"] = 6d;
        Assert.AreEqual(6d, target.Width);
        scope.Unregister("source", source);
        panel.Resources["fallback"] = 7d;
        Assert.AreEqual(7d, target.Width);
        binding.Dispose();
        panel.Resources["fallback"] = 8d;
        leaf.Content = "Longer";
        Assert.AreEqual(9d, target.Width);
    }

    [TestMethod]
    public void AncestorTypedPathFollowsReparentingAndDropsOldSource()
    {
        using var firstHost = new DrawingContentControl();
        using var secondHost = new DrawingContentControl();
        using var firstPanel = new DrawingPanel { Width = 12 };
        using var secondPanel = new DrawingPanel { Width = 20 };
        using var target = new DrawingButton();
        firstHost.Content = firstPanel;
        secondHost.Content = secondPanel;
        firstPanel.Children.Add(target);
        target.SetSourceBinding(DrawingElement.HeightProperty,
            DrawingSourceReference.Ancestor<DrawingContentControl>(),
            new DrawingBindingValueOptions(true, 5d, false, null),
            new DrawingBindingPathSegment(typeof(DrawingContentControl),
                static value => ((DrawingContentControl)value).Content, nameof(DrawingContentControl.Content)),
            new DrawingBindingPathSegment(typeof(DrawingPanel),
                static value => ((DrawingPanel)value).Width, nameof(DrawingPanel.Width)));
        Assert.AreEqual(12d, target.Height);
        DrawingTree.MoveVisual(target, secondPanel.Children, 0);
        Assert.AreEqual(20d, target.Height);
        firstPanel.Width = 13;
        Assert.AreEqual(20d, target.Height);
        secondPanel.Width = 21;
        Assert.AreEqual(21d, target.Height);
    }

    [TestMethod]
    public void RelativeSourcesResolveSelfLogicalAncestorLevelAndTemplatedParent()
    {
        using var outer = new DrawingPanel();
        using var inner = new DrawingPanel();
        using var child = new DrawingButton();
        using var template = new DrawingPanel();
        outer.Children.Add(inner);
        inner.Children.Add(child);
        DrawingTree.SetTemplatedParent(child, template);

        Assert.AreSame(child, DrawingTree.ResolveSource(child, DrawingSourceReference.Self));
        Assert.AreSame(inner, DrawingTree.ResolveSource(child, DrawingSourceReference.Ancestor<DrawingPanel>()));
        Assert.AreSame(outer, DrawingTree.ResolveSource(child, DrawingSourceReference.Ancestor<DrawingPanel>(2)));
        Assert.AreSame(template, DrawingTree.ResolveSource(child, DrawingSourceReference.TemplatedParent));
        Assert.IsNull(DrawingTree.ResolveSource(child, DrawingSourceReference.Ancestor<DrawingPanel>(3)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingSourceReference.Ancestor<DrawingPanel>(0));
    }

    [TestMethod]
    public void AncestorBindingTracksReparentAndSourcePropertyChanges()
    {
        using var first = new DrawingPanel { Width = 20 };
        using var second = new DrawingPanel { Width = 40 };
        using var child = new DrawingButton();
        first.Children.Add(child);
        child.SetSourceBinding(DrawingElement.WidthProperty,
            DrawingSourceReference.Ancestor<DrawingPanel>(), element => element.Width, nameof(IView.Width));
        Assert.AreEqual(20d, child.Width);

        DrawingTree.MoveVisual(child, second.Children, 0);
        Assert.AreEqual(40d, child.Width);
        first.Width = 21;
        Assert.AreEqual(40d, child.Width);
        second.Width = 41;
        Assert.AreEqual(41d, child.Width);
    }

    [TestMethod]
    public void SelfBindingAndTemplatedParentBindingUseExplicitAccessors()
    {
        using var child = new DrawingButton { Width = 8 };
        child.SetSourceBinding(DrawingElement.HeightProperty,
            DrawingSourceReference.Self, element => element.Width, nameof(IView.Width));
        Assert.AreEqual(8d, child.Height);
        child.Width = 9;
        Assert.AreEqual(9d, child.Height);

        using var template = new DrawingPanel { Width = 30 };
        child.SetSourceBinding(DrawingElement.HeightProperty,
            DrawingSourceReference.TemplatedParent, element => element.Width, nameof(IView.Width));
        DrawingTree.SetTemplatedParent(child, template);
        Assert.AreEqual(30d, child.Height);
        template.Width = 31;
        Assert.AreEqual(31d, child.Height);
        DrawingTree.SetTemplatedParent(child, null);
        Assert.IsTrue(double.IsNaN(child.Height));
    }

    [TestMethod]
    public void DisposedNamedSourceRestoresFallbackAndAnotherObserverStillRunsAfterFailure()
    {
        using var root = new DrawingPanel();
        using var target = new DrawingButton();
        var source = new DrawingButton { Width = 14 };
        root.Children.Add(target);
        var scope = new DrawingNameScope();
        DrawingTree.SetNameScope(root, scope);
        target.SetStyleValue(DrawingElement.HeightProperty, 5d);
        EventHandler<DrawingNameChangedEventArgs> failingObserver = (_, _) => throw new InvalidOperationException("observer");
        scope.Changed += failingObserver;
        target.SetSourceBinding(DrawingElement.HeightProperty,
            DrawingSourceReference.ElementName("source"), element => element.Width);

        Assert.ThrowsExactly<InvalidOperationException>(() => scope.Register("source", source));
        Assert.AreEqual(14d, target.Height);

        scope.Changed -= failingObserver;
        source.Dispose();
        Assert.AreEqual(5d, target.Height);
        Assert.IsNull(scope.Find("source"));
        using var replacement = new DrawingButton();
        scope.Register("source", replacement);
        Assert.AreSame(replacement, scope.Find("source"));
    }
}
