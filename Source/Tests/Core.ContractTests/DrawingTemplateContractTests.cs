using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTemplateContractTests
{
#if DEBUG
    [TestMethod]
    [DoNotParallelize]
    public void TemplateTracesMissingNamesWithoutRegisteringOrEnteringNestedTemplates()
    {
        using var output = new StringWriter();
        using var listener = new System.Diagnostics.TextWriterTraceListener(output);
        System.Diagnostics.Trace.Listeners.Add(listener);
        try
        {
            using var owner = new DrawingTemplatedControl { Theme = null };
            owner.Template = new DrawingControlTemplate(_ =>
            {
                var panel = new DrawingPanel { Name = "RegisteredRoot" };
                panel.Children.Add(new DrawingTemplatedControl
                {
                    Theme = null, Name = "UnregisteredPart",
                    Template = new DrawingControlTemplate(_ => new DrawingPanel { Name = "InnerOnly" },
                        context => context.RegisterName("InnerOnly", context.Root))
                });
                return panel;
            }, context => context.RegisterName("RegisteredRoot", context.Root));
            listener.Flush();
            StringAssert.Contains(output.ToString(), "UnregisteredPart");
            Assert.IsFalse(output.ToString().Contains("RegisteredRoot"));
            Assert.IsFalse(output.ToString().Contains("InnerOnly"));
            Assert.IsNull(owner.TemplateNameScope!.Find("UnregisteredPart"));
        }
        finally { System.Diagnostics.Trace.Listeners.Remove(listener); }
    }
#endif

    private sealed class TemplateBindingProbe : DrawingElement
    {
        public int Completions;
        protected override void OnBindablePropertySetCompleted(BindableProperty property)
        { if (property == WidthProperty) Completions++; base.OnBindablePropertySetCompleted(property); }
    }

    [TestMethod]
    public void PlainTemplateBindingAvoidsSameOwnerAncestryRepublishingButInheritedPropertiesStayLive()
    {
        using var parent = new DrawingPanel { FontSize = 24 };
        using var owner = new DrawingTemplatedControl { Theme = null };
        TemplateBindingProbe? probe = null;
        owner.Template = new DrawingControlTemplate(_ => probe = new TemplateBindingProbe(), context =>
            context.Bind(probe!, DrawingElement.WidthProperty, DrawingElement.FontSizeProperty));
        Assert.AreEqual(14d, probe!.Width);
        var completions = probe.Completions;
        owner.OnAncestryChanged();
        Assert.AreEqual(completions, probe.Completions);
        parent.Children.Add(owner);
        Assert.AreEqual(24d, probe.Width);
        completions = probe.Completions;
        owner.OnAncestryChanged();
        Assert.AreEqual(completions, probe.Completions);
        parent.FontSize = 28; Assert.AreEqual(28d, probe.Width);
        using var other = new DrawingTemplatedControl { Theme = null, FontSize = 35 };
        DrawingTree.SetTemplatedParent(probe, other);
        Assert.AreEqual(28d, probe.Width, "The recorded template owner still takes precedence over an external ancestry edit.");
        owner.FontSize = 37; Assert.AreEqual(37d, probe.Width);
        owner.Template = null;
        Assert.IsTrue(probe.IsDisposed); Assert.IsTrue(double.IsNaN(probe.Width));
        owner.FontSize = 39; Assert.IsTrue(double.IsNaN(probe.Width));
    }

    [TestMethod]
    public void PlainTemplateSourceObserverStillRebindsWhenResolvedSourceChanges()
    {
        using var first = new DrawingTemplatedControl { Theme = null, FontSize = 20 };
        using var second = new DrawingTemplatedControl { Theme = null, FontSize = 30 };
        using var target = new TemplateBindingProbe();
        DrawingTree.SetTemplatedParent(target, first);
        using var observer = new DrawingSourceObserver(target, DrawingElement.WidthProperty, DrawingSourceReference.TemplatedParent,
            source => ((DrawingElement)source).FontSize, nameof(DrawingElement.FontSize), null,
            (hasValue, value) => target.Width = hasValue ? (double)value! : double.NaN, plainTemplateBinding: true);
        Assert.AreEqual(20d, target.Width);
        DrawingTree.SetTemplatedParent(target, second); Assert.AreEqual(30d, target.Width);
        first.FontSize = 25; Assert.AreEqual(30d, target.Width);
        second.FontSize = 32; Assert.AreEqual(32d, target.Width);
        DrawingTree.SetTemplatedParent(target, null); Assert.IsTrue(double.IsNaN(target.Width));
    }

    [TestMethod]
    public void TemplateNamesMayReferenceOnlyOwnedDetachedObjectsNotArbitraryBorrowedNodes()
    {
        using var control = new DrawingTemplatedControl(); using var borrowed = new DrawingPanel(); DrawingPanel? generated = null;
        control.Template = new DrawingControlTemplate(_ => new DrawingPanel(), context =>
        {
            generated = new DrawingPanel(); context.OwnGeneratedElement(generated);
            context.RegisterName("popup", generated);
            Assert.ThrowsExactly<ArgumentException>(() => context.RegisterName("foreign", borrowed));
        });
        var scope = control.TemplateNameScope!; Assert.AreSame(generated, scope.Find("popup"));
        control.Template = null; Assert.IsNull(scope.Find("popup")); Assert.IsTrue(generated!.IsDisposed); Assert.IsFalse(borrowed.IsDisposed);
    }

    [TestMethod]
    public void ScopedStylesNeverObserveHalfInitializedTemplateParts()
    {
        using var owner = new DrawingTemplatedControl { Theme = null };
        var transientHeights = new List<double>();
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>()
                .And(DrawingStyleSelector.PropertyEquals(DrawingElement.WidthProperty, double.NaN))
                .TemplateOf(DrawingStyleSelector.Scope),
                [new DrawingStyleSetter(DrawingElement.HeightProperty, 99d)])]);
        using var styles = sheet.AttachScope(owner);
        owner.Template = new DrawingControlTemplate(_ =>
        {
            var part = new DrawingTextBlock { Theme = null };
            part.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(DrawingElement.Height)) transientHeights.Add(part.Height);
            };
            return part;
        }, context => context.Set((DrawingElement)context.Root, DrawingElement.WidthProperty, 31d));
        Assert.AreEqual(31d, ((DrawingTextBlock)owner.TemplateRoot!).Width);
        Assert.AreEqual(0, transientHeights.Count,
            "Scope rules must not install then withdraw values for unfinished template parts.");
        ((DrawingTextBlock)owner.TemplateRoot).Width = double.NaN;
        Assert.AreEqual(99d, ((DrawingTextBlock)owner.TemplateRoot).Height,
            "Selectors still react immediately after the initialized tree is published.");
    }

    [TestMethod]
    public void DetachedInitializerHasOwnerResourcesBindingsAndPrivateNamesBeforePublication()
    {
        using var owner = new DrawingTemplatedControl { Theme = null, Width = 37d };
        owner.Resources["caption"] = "before";
        owner.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        var previous = owner.TemplateRoot!;
        DrawingTextBlock? part = null;
        owner.Template = new DrawingControlTemplate(_ => part = new DrawingTextBlock { Theme = null }, context =>
        {
            Assert.IsNull(context.Root.VisualParent);
            Assert.AreSame(owner, context.Root.TemplatedParent);
            Assert.IsFalse(owner.Children.Contains(context.Root));
            Assert.IsTrue(owner.Children.Contains(previous));
            Assert.IsFalse(previous.IsDisposed);
            context.RegisterName("part", context.Root);
            Assert.AreSame(context.Root, context.NameScope.Find("part"));
            context.Bind(part!, DrawingElement.WidthProperty, DrawingElement.WidthProperty);
            context.BindResource(part!, DrawingTextBlock.TextProperty, "caption");
            Assert.AreEqual(37d, part!.Width);
            Assert.AreEqual("before", part.Text);
        });
        Assert.IsTrue(previous.IsDisposed);
        Assert.AreSame(owner, part!.VisualParent);
        Assert.AreSame(part, owner.TemplateNameScope!.Find("part"));
        owner.Width = 41d;
        owner.Resources["caption"] = "after";
        Assert.AreEqual(41d, part.Width);
        Assert.AreEqual("after", part.Text);
    }

    [TestMethod]
    public void FailedDetachedInitializerNeverPublishesItsBranchToStyleScope()
    {
        using var owner = new DrawingTemplatedControl { Theme = null };
        owner.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        var previous = owner.TemplateRoot!;
        var appliedHeights = new List<double>();
        var sheet = new DrawingStyleSheet([
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBlock>().TemplateOf(DrawingStyleSelector.Scope),
                [new DrawingStyleSetter(DrawingElement.HeightProperty, 99d)])]);
        using var styles = sheet.AttachScope(owner);
        DrawingTextBlock? failed = null;
        var broken = new DrawingControlTemplate(_ =>
        {
            failed = new DrawingTextBlock { Theme = null };
            failed.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(DrawingElement.Height)) appliedHeights.Add(failed.Height);
            };
            return failed;
        }, context =>
        {
            context.Set((DrawingElement)context.Root, DrawingElement.WidthProperty, 31d);
            throw new InvalidOperationException("initializer failed");
        });
        Assert.ThrowsExactly<InvalidOperationException>(() => owner.Template = broken);
        Assert.AreEqual(0, appliedHeights.Count);
        Assert.IsTrue(failed!.IsDisposed);
        Assert.IsNull(failed.VisualParent);
        Assert.AreSame(previous, owner.TemplateRoot);
        Assert.IsFalse(previous.IsDisposed);
        Assert.AreEqual(1, owner.Children.Count);
    }

    [TestMethod]
    public void VisualAncestorBindingResolvesWhenInitializedTemplateIsPublished()
    {
        using var owner = new DrawingTemplatedControl { Theme = null, Width = 37d };
        DrawingTextBlock? part = null;
        owner.Template = new DrawingControlTemplate(_ => part = new DrawingTextBlock { Theme = null }, context =>
        {
            context.BindSource(part!, DrawingElement.WidthProperty,
                DrawingSourceReference.Ancestor<DrawingTemplatedControl>(1, DrawingAncestorTree.Visual),
                source => ((DrawingTemplatedControl)source).Width, nameof(DrawingElement.Width),
                new DrawingBindingValueOptions(true, 5d, false, null));
            Assert.AreEqual(5d, part!.Width, "A detached root has no visual ancestor yet.");
        });
        Assert.AreEqual(37d, part!.Width);
        owner.Width = 41d;
        Assert.AreEqual(41d, part.Width);
        owner.Template = null;
        owner.Width = 50d;
        Assert.IsTrue(part.IsDisposed);
        Assert.IsTrue(double.IsNaN(part.Width), "Withdrawal still removes the source subscription and its contribution.");
    }

    private sealed class BindingModel : INotifyPropertyChanged
    {
        private string? _caption;
        public string? Caption
        {
            get => _caption;
            set { _caption = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Caption))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private sealed class ThrowingBindingModel : INotifyPropertyChanged
    {
        private PropertyChangedEventHandler? _changed;
        public int Subscribers { get; private set; }
        public string Caption => throw new InvalidOperationException("getter failed");
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { _changed += value; Subscribers++; }
            remove { _changed -= value; Subscribers--; }
        }
    }

    [TestMethod]
    public void ApplyTemplateCreatesVisualOnlyRootAndReplacementDisposesOldTree()
    {
        using var control = new DrawingTemplatedControl();
        var applied = 0;
        control.TemplateApplied += (_, _) => applied++;
        DrawingButton? nested = null;
        var first = new DrawingControlTemplate(_ =>
        {
            var panel = new DrawingPanel();
            nested = new DrawingButton();
            panel.Children.Add(nested);
            return panel;
        });
        var second = new DrawingControlTemplate(_ => new DrawingButton());
        control.Template = first;
        var oldRoot = control.TemplateRoot!;
        Assert.AreSame(control, oldRoot.VisualParent);
        Assert.IsNull(oldRoot.LogicalParent);
        Assert.AreSame(control, oldRoot.TemplatedParent);
        Assert.AreSame(control, ((IStyleable)oldRoot).StyleParent);
        Assert.IsFalse(control.ApplyTemplate());
        control.Template = second;
        Assert.AreEqual(2, applied);
        Assert.IsTrue(oldRoot.IsDisposed);
        Assert.IsTrue(nested!.IsDisposed);
        Assert.IsNull(oldRoot.VisualParent);
        Assert.IsNull(oldRoot.TemplatedParent);
        Assert.AreEqual(1, control.Children.Count);
        Assert.AreSame(control.TemplateRoot, control.Children[0]);
        control.Template = null;
        Assert.IsNull(control.TemplateRoot);
        Assert.AreEqual(0, control.Children.Count);
        Assert.AreEqual(3, applied);
    }

    [TestMethod]
    public void RemovedGeneratedVisualNodesRemainOwnedButLaterBorrowedNodesSurvive()
    {
        using var control = new DrawingTemplatedControl();
        using var borrowed = new DrawingButton();
        DrawingPanel? generated = null;
        DrawingButton? descendant = null;
        control.Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingPanel();
            generated = new DrawingPanel();
            descendant = new DrawingButton();
            generated.Children.Add(descendant);
            root.Children.Add(generated);
            return root;
        });
        var root = (DrawingPanel)control.TemplateRoot!;
        root.Children.Remove(generated!);
        root.Children.Add(borrowed);
        control.Template = null;
        Assert.IsTrue(root.IsDisposed);
        Assert.IsTrue(generated!.IsDisposed);
        Assert.IsTrue(descendant!.IsDisposed);
        Assert.IsFalse(borrowed.IsDisposed);
        Assert.IsNull(borrowed.VisualParent);
    }

    [TestMethod]
    public void InitializerAddedVisualNodeRemainsOwnedAfterMovingToAnotherContainer()
    {
        using var control = new DrawingTemplatedControl();
        using var destination = new DrawingPanel();
        DrawingButton? generated = null;
        control.Template = new DrawingControlTemplate(_ => new DrawingPanel(), context =>
        {
            generated = new DrawingButton();
            context.OwnGeneratedElement(generated);
            ((DrawingPanel)context.Root).Children.Add(generated);
        });
        var root = (DrawingPanel)control.TemplateRoot!;
        root.Children.Remove(generated!);
        destination.Children.Add(generated!);
        control.Template = null;
        Assert.IsTrue(generated!.IsDisposed);
        Assert.AreEqual(0, destination.Children.Count);
    }

    [TestMethod]
    public void UnregisteredInitializerNodeIsBorrowedOnSuccessfulWithdrawal()
    {
        using var control = new DrawingTemplatedControl();
        using var borrowed = new DrawingButton();
        control.Template = new DrawingControlTemplate(_ => new DrawingPanel(), context =>
            ((DrawingPanel)context.Root).Children.Add(borrowed));
        control.Template = null;
        Assert.IsFalse(borrowed.IsDisposed);
        Assert.IsNull(borrowed.VisualParent);
        Assert.IsNull(borrowed.LogicalParent);
    }

    [TestMethod]
    public void AppliedTemplateCanExplicitlyOwnLaterCollectionItemWithoutOwningBorrowedNeighbors()
    {
        using var control = new DrawingTemplatedControl();
        using var destination = new DrawingPanel();
        using var borrowed = new DrawingButton();
        control.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        var root = (DrawingPanel)control.TemplateRoot!;
        var owned = new DrawingButton();
        IDrawingTemplatedControl templateOwner = control;
        templateOwner.OwnTemplateElement(owned);
        root.Children.Add(owned);
        root.Children.Add(borrowed);
        root.Children.Remove(owned);
        destination.Children.Add(owned);

        control.Template = null;

        Assert.IsTrue(owned.IsDisposed);
        Assert.AreEqual(0, destination.Children.Count);
        Assert.IsFalse(borrowed.IsDisposed);
        Assert.IsNull(borrowed.VisualParent);
    }

    [TestMethod]
    public void AppliedTemplateOwnershipRequiresActiveTemplateAndDetachedElement()
    {
        using var control = new DrawingTemplatedControl();
        using var borrowed = new DrawingButton();
        Assert.ThrowsExactly<InvalidOperationException>(() => control.OwnTemplateElement(borrowed));

        control.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        var root = (DrawingPanel)control.TemplateRoot!;
        root.Children.Add(borrowed);
        Assert.ThrowsExactly<InvalidOperationException>(() => control.OwnTemplateElement(borrowed));
        root.Children.Remove(borrowed);
        control.OwnTemplateElement(borrowed);
        Assert.ThrowsExactly<InvalidOperationException>(() => control.OwnTemplateElement(borrowed));

        control.Template = null;
        Assert.IsTrue(borrowed.IsDisposed);
        using var later = new DrawingButton();
        Assert.ThrowsExactly<InvalidOperationException>(() => control.OwnTemplateElement(later));
    }

    [TestMethod]
    public void FailedInitializerDetachesBorrowedNodeAndDisposesFactoryGeneratedNode()
    {
        using var control = new DrawingTemplatedControl();
        using var borrowed = new DrawingButton();
        DrawingPanel? attemptedRoot = null;
        DrawingButton? generated = null;
        DrawingButton? initialized = null;
        var broken = new DrawingControlTemplate(_ =>
        {
            attemptedRoot = new DrawingPanel();
            generated = new DrawingButton();
            attemptedRoot.Children.Add(generated);
            return attemptedRoot;
        }, context =>
        {
            initialized = new DrawingButton();
            context.OwnGeneratedElement(initialized);
            ((DrawingPanel)context.Root).Children.Add(initialized);
            ((DrawingPanel)context.Root).Children.Add(borrowed);
            throw new InvalidOperationException("initializer failed");
        });
        Assert.ThrowsExactly<InvalidOperationException>(() => control.Template = broken);
        Assert.IsTrue(attemptedRoot!.IsDisposed);
        Assert.IsTrue(generated!.IsDisposed);
        Assert.IsTrue(initialized!.IsDisposed);
        Assert.IsFalse(borrowed.IsDisposed);
        Assert.IsNull(borrowed.VisualParent);
    }

    [TestMethod]
    public void FactoryFailureKeepsPreviousTemplateAndStyleWithdrawalRestoresIt()
    {
        using var control = new DrawingTemplatedControl();
        var local = new DrawingControlTemplate(_ => new DrawingPanel());
        control.Template = local;
        var original = control.TemplateRoot;
        var broken = new DrawingControlTemplate(_ => throw new InvalidOperationException("factory failed"));
        Assert.ThrowsExactly<InvalidOperationException>(() => control.Template = broken);
        Assert.AreSame(original, control.TemplateRoot);
        Assert.IsFalse(original!.IsDisposed);

        var styled = new DrawingControlTemplate(_ => new DrawingButton());
        var sheet = new DrawingStyleSheet(new[]
        {
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTemplatedControl>(),
                new[] { new DrawingStyleSetter(DrawingTemplatedControl.TemplateProperty, styled) })
        });
        using var lease = sheet.Attach(control);
        Assert.AreSame(original, control.TemplateRoot, "A local template must win over a style template.");
        control.ClearValue(DrawingTemplatedControl.TemplateProperty);
        Assert.IsTrue(original.IsDisposed);
        Assert.AreSame(styled, control.Template);
        var styledRoot = control.TemplateRoot;
        lease.Dispose();
        Assert.IsTrue(styledRoot!.IsDisposed);
        Assert.IsNull(control.TemplateRoot);
    }

    [TestMethod]
    public void DisposingControlDisposesGeneratedRoot()
    {
        var control = new DrawingTemplatedControl();
        control.Template = new DrawingControlTemplate(_ => new DrawingButton());
        var root = control.TemplateRoot!;
        control.Dispose();
        Assert.IsTrue(root.IsDisposed);
        Assert.IsNull(root.VisualParent);
        Assert.IsNull(root.TemplatedParent);
    }

    [TestMethod]
    public void TemplateSetterAndBindingUseTemplatePriorityAndWithdrawOnReplacement()
    {
        using var control = new DrawingTemplatedControl { Width = 48 };
        var template = new DrawingControlTemplate(_ => new DrawingButton(), context =>
        {
            var button = (DrawingButton)context.Root;
            context.Set(button, DrawingButton.ContentProperty, "template");
            context.Bind(button, DrawingElement.WidthProperty, DrawingElement.WidthProperty);
        });
        control.Template = template;
        var first = (DrawingButton)control.TemplateRoot!;
        Assert.AreEqual("template", first.Content);
        Assert.AreEqual(48d, first.Width);
        control.Width = 64;
        Assert.AreEqual(64d, first.Width);
        first.Content = "local";
        Assert.AreEqual("local", first.Content);
        first.ClearValue(DrawingButton.ContentProperty);
        Assert.AreEqual("template", first.Content);
        first.Width = 90;
        Assert.AreEqual(90d, first.Width);
        first.ClearValue(DrawingElement.WidthProperty);
        Assert.AreEqual(64d, first.Width);

        control.Template = new DrawingControlTemplate(_ => new DrawingButton());
        Assert.IsTrue(first.IsDisposed);
        Assert.IsNull(first.Content);
        Assert.IsTrue(double.IsNaN(first.Width));
        control.Width = 100;
        Assert.IsTrue(double.IsNaN(first.Width), "Old TemplateBinding must no longer observe its source.");
    }

    [TestMethod]
    public void TemplateDynamicResourceTracksScopesAndWithdrawsItsOwnContribution()
    {
        using var firstScope = new DrawingPanel();
        using var secondScope = new DrawingPanel();
        using var control = new DrawingTemplatedControl();
        firstScope.Resources["size"] = 20d;
        secondScope.Resources["size"] = 40d;
        firstScope.Children.Add(control);
        control.Template = new DrawingControlTemplate(_ =>
        {
            var panel = new DrawingPanel();
            panel.Children.Add(new DrawingButton());
            return panel;
        }, context => context.BindResource((DrawingButton)((DrawingPanel)context.Root).Children[0],
            DrawingElement.WidthProperty, "size"));
        var root = (DrawingPanel)control.TemplateRoot!;
        var part = (DrawingButton)root.Children[0];
        part.SetStyleValue(DrawingElement.WidthProperty, 6d);
        Assert.AreEqual(20d, part.Width);
        Assert.AreEqual(ValueSource.Template, part.GetValueSource(DrawingElement.WidthProperty));
        firstScope.Resources["size"] = 25d;
        Assert.AreEqual(25d, part.Width);
        DrawingTree.MoveVisual(control, secondScope.Children, 0);
        Assert.AreEqual(40d, part.Width);
        firstScope.Resources["size"] = 30d;
        Assert.AreEqual(40d, part.Width);
        secondScope.Resources.Remove("size");
        Assert.AreEqual(6d, part.Width);
        root.Resources["size"] = 50d;
        Assert.AreEqual(50d, part.Width);
        part.Width = 70d;
        Assert.AreEqual(70d, part.Width);
        part.ClearValue(DrawingElement.WidthProperty);
        Assert.AreEqual(50d, part.Width);
        control.Template = null;
        Assert.IsTrue(part.IsDisposed);
        Assert.AreEqual(6d, part.Width);
        root.Resources["size"] = 60d;
        Assert.AreEqual(6d, part.Width);
    }

    [TestMethod]
    public void TemplateDataContextBindingTracksSourceAndWithdrawsAtTemplatePriority()
    {
        using var control = new DrawingTemplatedControl();
        control.Template = new DrawingControlTemplate(_ => new DrawingButton(), context =>
        {
            var button = (DrawingButton)context.Root;
            context.BindDataContext(button, DrawingButton.ContentProperty,
                new DrawingBindingValueOptions(true, "Missing", true, "Empty"),
                new DrawingBindingPathSegment(typeof(BindingModel),
                    static source => ((BindingModel)source).Caption, nameof(BindingModel.Caption)));
        });
        var part = (DrawingButton)control.TemplateRoot!;
        part.SetStyleValue(DrawingButton.ContentProperty, "Style");
        Assert.AreEqual("Missing", part.Content);
        Assert.AreEqual(ValueSource.Template, part.GetValueSource(DrawingButton.ContentProperty));
        var first = new BindingModel();
        control.DataContext = first;
        Assert.AreEqual("Empty", part.Content);
        first.Caption = "First";
        Assert.AreEqual("First", part.Content);
        part.Content = "Local";
        first.Caption = "Updated";
        Assert.AreEqual("Local", part.Content);
        part.ClearValue(DrawingButton.ContentProperty);
        Assert.AreEqual("Updated", part.Content);
        var second = new BindingModel { Caption = "Second" };
        control.DataContext = second;
        first.Caption = "Stale";
        Assert.AreEqual("Second", part.Content);
        control.DataContext = null;
        Assert.AreEqual("Missing", part.Content);
        control.Template = null;
        Assert.IsTrue(part.IsDisposed);
        Assert.AreEqual("Style", part.Content);
        second.Caption = "After replacement";
        Assert.AreEqual("Style", part.Content);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    public void TemplateStringFormatAcceptsObjectContentButRejectsNumericTargets(int scenario)
    {
        using var control = new DrawingButton { Content = new string("Ready".ToCharArray()) };
        var model = new BindingModel { Caption = new string("Ready".ToCharArray()) };
        control.DataContext = model;
        control.Resources["model"] = model;
        var options = new DrawingBindingValueOptions(false, null, false, null, stringFormat: "[{0}]");
        BindableProperty property = scenario < 4 ? DrawingButton.ContentProperty : DrawingElement.WidthProperty;
        var modelPath = new DrawingBindingPathSegment(typeof(BindingModel),
            static source => ((BindingModel)source).Caption, nameof(BindingModel.Caption));
        var template = new DrawingControlTemplate(_ => new DrawingButton(), context =>
        {
            var part = (DrawingButton)context.Root;
            switch (scenario % 4)
            {
                case 0:
                    context.BindDataContext(part, property, options, modelPath);
                    break;
                case 1:
                    context.BindResourceSource(part, property,
                        new DrawingBindingResourceSource("model", typeof(BindingModel)), options, modelPath);
                    break;
                case 2:
                    context.BindSource(part, property, DrawingSourceReference.TemplatedParent,
                        static source => ((DrawingButton)source).Content, nameof(DrawingButton.Content), options);
                    break;
                case 3:
                    context.BindSource(part, property, DrawingSourceReference.TemplatedParent, options,
                        new DrawingBindingPathSegment(typeof(DrawingButton),
                            static source => ((DrawingButton)source).Content, nameof(DrawingButton.Content)));
                    break;
            }
        });
        if (scenario >= 4)
        {
            Assert.ThrowsExactly<ArgumentException>(() => control.Template = template);
            Assert.IsNull(control.TemplateRoot);
            return;
        }
        control.Template = template;
        var target = (DrawingButton)control.TemplateRoot!;
        Assert.AreEqual("[Ready]", target.Content as string);
        Assert.AreEqual(ValueSource.Template, target.GetValueSource(DrawingButton.ContentProperty));
        model.Caption = "Updated";
        control.Content = "Updated";
        Assert.AreEqual("[Updated]", target.Content as string);
        control.Template = null;
        Assert.IsTrue(target.IsDisposed);
        Assert.IsNull(target.Content);
        model.Caption = "Stale";
        control.Content = "Stale";
        Assert.IsNull(target.Content);
    }

    [TestMethod]
    public void TemplateBindingDynamicOptionResourcesTrackAndWithdraw()
    {
        using var control = new DrawingTemplatedControl();
        control.Resources["missing"] = "Missing";
        control.Resources["empty"] = "Empty";
        control.Template = new DrawingControlTemplate(_ => new DrawingButton(), context =>
            context.BindDataContext((DrawingButton)context.Root, DrawingButton.ContentProperty,
                new DrawingBindingValueOptions(true, new DrawingBindingDynamicResource("missing", typeof(string)),
                    true, new DrawingBindingDynamicResource("empty", typeof(string))),
                new DrawingBindingPathSegment(typeof(BindingModel),
                    static source => ((BindingModel)source).Caption, nameof(BindingModel.Caption))));
        var part = (DrawingButton)control.TemplateRoot!;
        part.SetStyleValue(DrawingButton.ContentProperty, "Style");
        Assert.AreEqual("Missing", part.Content);
        control.Resources["missing"] = "Changed";
        Assert.AreEqual("Changed", part.Content);
        control.DataContext = new BindingModel();
        Assert.AreEqual("Empty", part.Content);
        control.Resources.Remove("empty");
        Assert.AreEqual("Style", part.Content);
        control.Template = null;
        control.Resources["missing"] = "After removal";
        Assert.AreEqual("Style", part.Content);
    }

    [TestMethod]
    public void TemplateBindingGetterFailureCleansSubscriptionsAndGeneratedRoot()
    {
        using var control = new DrawingTemplatedControl();
        var source = new ThrowingBindingModel();
        control.DataContext = source;
        DrawingButton? attempted = null;
        var template = new DrawingControlTemplate(_ => attempted = new DrawingButton(), context =>
            context.BindDataContext((DrawingButton)context.Root, DrawingButton.ContentProperty, null,
                new DrawingBindingPathSegment(typeof(ThrowingBindingModel),
                    static value => ((ThrowingBindingModel)value).Caption, nameof(ThrowingBindingModel.Caption))));
        Assert.ThrowsExactly<InvalidOperationException>(() => control.Template = template);
        Assert.AreEqual(0, source.Subscribers);
        Assert.IsTrue(attempted!.IsDisposed);
        Assert.IsNull(control.TemplateRoot);
    }

    [TestMethod]
    public void TemplateBindingConverterPreservesTemplatePriority()
    {
        using var control = new DrawingTemplatedControl();
        control.Template = new DrawingControlTemplate(_ => new DrawingButton(), context =>
            context.BindDataContext((DrawingButton)context.Root, DrawingElement.WidthProperty,
                new DrawingBindingValueOptions(true, 5d, true, 0d,
                    new DrawingBindingValueConverter(value => value is string text ? (double)text.Length : null)),
                new DrawingBindingPathSegment(typeof(BindingModel),
                    static source => ((BindingModel)source).Caption, nameof(BindingModel.Caption))));
        var part = (DrawingButton)control.TemplateRoot!;
        Assert.AreEqual(5d, part.Width);
        var model = new BindingModel();
        control.DataContext = model;
        Assert.AreEqual(0d, part.Width);
        model.Caption = "Three";
        Assert.AreEqual(5d, part.Width);
        Assert.AreEqual(ValueSource.Template, part.GetValueSource(DrawingElement.WidthProperty));
        part.Width = 8d;
        model.Caption = "Hi";
        Assert.AreEqual(8d, part.Width);
        part.ClearValue(DrawingElement.WidthProperty);
        Assert.AreEqual(2d, part.Width);
        control.Template = null;
        Assert.IsTrue(double.IsNaN(part.Width));
        model.Caption = "After";
        Assert.IsTrue(double.IsNaN(part.Width));
    }

    [TestMethod]
    public void TemplateDynamicConverterParameterTracksResourceAndWithdraws()
    {
        using var control = new DrawingTemplatedControl();
        control.DataContext = new BindingModel { Caption = "abc" };
        control.Template = new DrawingControlTemplate(_ => new DrawingButton(), context =>
            context.BindDataContext((DrawingButton)context.Root, DrawingElement.WidthProperty,
                new DrawingBindingValueOptions(false, null, false, null,
                    new DrawingBindingValueConverter((value, parameter) =>
                        (double)((string)value!).Length + (double)parameter!),
                    true, new DrawingBindingDynamicResource("offset", typeof(double))),
                new DrawingBindingPathSegment(typeof(BindingModel),
                    static source => ((BindingModel)source).Caption, nameof(BindingModel.Caption))));
        var part = (DrawingButton)control.TemplateRoot!;
        part.SetStyleValue(DrawingElement.WidthProperty, 9d);
        Assert.AreEqual(9d, part.Width);
        control.Resources["offset"] = 2d;
        Assert.AreEqual(5d, part.Width);
        control.Resources.Remove("offset");
        Assert.AreEqual(9d, part.Width);
        control.Template = null;
        control.Resources["offset"] = 8d;
        Assert.AreEqual(9d, part.Width);
    }

    [TestMethod]
    public void InitializerFailureKeepsOldTreeAndCleansPartialContributions()
    {
        using var control = new DrawingTemplatedControl();
        control.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        var old = control.TemplateRoot;
        DrawingButton? attempted = null;
        DrawingNameScope? attemptedScope = null;
        var broken = new DrawingControlTemplate(_ => attempted = new DrawingButton(), context =>
        {
            attemptedScope = context.NameScope;
            context.RegisterName("attempted", attempted!);
            context.Set(attempted!, DrawingButton.ContentProperty, "partial");
            throw new InvalidOperationException("initializer failed");
        });
        Assert.ThrowsExactly<InvalidOperationException>(() => control.Template = broken);
        Assert.AreSame(old, control.TemplateRoot);
        Assert.IsFalse(old!.IsDisposed);
        Assert.IsTrue(attempted!.IsDisposed);
        Assert.IsNull(attempted.Content);
        Assert.IsNull(attemptedScope!.Find("attempted"));
        Assert.IsNull(attempted.VisualParent);
        Assert.IsNull(attempted.TemplatedParent);
    }

    [TestMethod]
    public void InitializerFailureReleasesGeneratedObjectResourcesWithoutBorrowedContent()
    {
        using var control = new DrawingContentControl();
        using var borrowed = new DrawingButton();
        control.Content = borrowed;
        control.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        var original = control.TemplateRoot;
        DrawingPanel? attemptedRoot = null;
        DrawingButton? resource = null;
        var broken = new DrawingControlTemplate(_ => attemptedRoot = new DrawingPanel(), context =>
        {
            resource = new DrawingButton();
            context.AddOwnedResource(attemptedRoot!, "action", resource);
            throw new InvalidOperationException("initialization failed");
        });
        Assert.ThrowsExactly<InvalidOperationException>(() => control.Template = broken);
        Assert.AreSame(original, control.TemplateRoot);
        Assert.IsTrue(attemptedRoot!.IsDisposed);
        Assert.IsFalse(attemptedRoot.Resources.ContainsKey("action"));
        Assert.IsTrue(resource!.IsDisposed);
        Assert.IsFalse(borrowed.IsDisposed);
        Assert.AreSame(control, borrowed.LogicalParent);
    }

    [TestMethod]
    public void NonLeafOwnedContentIsReleasedOnReplacementAndInitializerFailure()
    {
        using var control = new DrawingContentControl();
        using var borrowed = new DrawingButton();
        control.Content = borrowed;
        DrawingPanel? firstPanel = null;
        DrawingContentControl? firstChild = null;
        DrawingButton? firstGrandchild = null;
        DrawingContentControl? firstHost = null;
        control.Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingPanel();
            firstHost = new DrawingContentControl();
            root.Children.Add(firstHost);
            return root;
        }, context =>
        {
            firstPanel = new DrawingPanel();
            context.OwnGeneratedElement(firstPanel);
            firstChild = new DrawingContentControl();
            context.OwnGeneratedElement(firstChild);
            firstGrandchild = new DrawingButton();
            context.OwnGeneratedElement(firstGrandchild);
            firstChild.Content = firstGrandchild;
            firstPanel.Children.Add(firstChild);
            context.Set(firstHost!, DrawingContentControl.ContentProperty, firstPanel);
        });
        Assert.AreSame(firstPanel, firstHost!.Content);
        Assert.AreSame(firstPanel, firstChild!.VisualParent);
        Assert.AreSame(firstChild, firstGrandchild!.LogicalParent);
        control.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        var replacement = control.TemplateRoot;
        Assert.IsTrue(firstPanel!.IsDisposed);
        Assert.IsTrue(firstChild.IsDisposed);
        Assert.IsTrue(firstGrandchild.IsDisposed);
        Assert.IsNull(firstChild.VisualParent);
        Assert.IsFalse(borrowed.IsDisposed);
        Assert.AreSame(control, borrowed.LogicalParent);

        DrawingPanel? failedPanel = null;
        DrawingContentControl? failedChild = null;
        DrawingButton? failedGrandchild = null;
        DrawingPanel? attemptedRoot = null;
        var broken = new DrawingControlTemplate(_ => attemptedRoot = new DrawingPanel(), context =>
        {
            failedPanel = new DrawingPanel();
            context.AddOwnedResource(attemptedRoot!, "failed", failedPanel);
            failedChild = new DrawingContentControl();
            context.OwnGeneratedElement(failedChild);
            failedGrandchild = new DrawingButton();
            context.OwnGeneratedElement(failedGrandchild);
            failedChild.Content = failedGrandchild;
            failedPanel.Children.Add(failedChild);
            throw new InvalidOperationException("initialization failed");
        });
        Assert.ThrowsExactly<InvalidOperationException>(() => control.Template = broken);
        Assert.AreSame(replacement, control.TemplateRoot);
        Assert.IsFalse(replacement!.IsDisposed);
        Assert.IsTrue(failedPanel!.IsDisposed);
        Assert.IsTrue(failedChild!.IsDisposed);
        Assert.IsTrue(failedGrandchild!.IsDisposed);
        Assert.IsFalse(attemptedRoot!.Resources.ContainsKey("failed"));
        Assert.IsNull(failedChild.VisualParent);
        Assert.IsFalse(borrowed.IsDisposed);
    }

    [TestMethod]
    public void EachTemplateInstanceHasAnIsolatedNameScopeThatWithdrawsOnReplacement()
    {
        using var scene = new DrawingScene();
        using var control = new DrawingTemplatedControl();
        using var outerPart = new DrawingButton { Width = 99 };
        scene.Children.Add(control);
        var outerScope = new DrawingNameScope();
        DrawingTree.SetNameScope(scene, outerScope);
        outerScope.Register("part", outerPart);

        DrawingButton? firstPart = null;
        DrawingButton? firstTarget = null;
        DrawingControlTemplate MakeTemplate() => new(_ =>
        {
            var root = new DrawingPanel();
            var part = new DrawingButton { Width = 12 };
            var target = new DrawingButton();
            target.SetSourceBinding(DrawingElement.HeightProperty,
                DrawingSourceReference.ElementName("part"), element => element.Width, nameof(IView.Width));
            root.Children.Add(part); root.Children.Add(target);
            firstPart = part; firstTarget = target;
            return root;
        }, context => context.RegisterName("part", firstPart!));

        control.Template = MakeTemplate();
        var oldScope = control.TemplateNameScope!;
        Assert.AreSame(firstPart, oldScope.Find("part"));
        Assert.AreEqual("part", firstPart!.Name);
        Assert.AreSame(firstPart, firstTarget!.FindName("part"));
        Assert.AreSame(outerPart, control.FindName("part"));
        Assert.AreSame(firstPart, DrawingTree.FindName(firstTarget!, "part"));
        Assert.AreSame(outerPart, DrawingTree.FindName(control, "part"));
        Assert.AreEqual(12d, firstTarget!.Height);
        firstPart!.Width = 25;
        Assert.AreEqual(25d, firstTarget.Height);

        var oldTarget = firstTarget;
        control.Template = MakeTemplate();
        Assert.IsNull(oldScope.Find("part"));
        Assert.IsTrue(oldTarget.IsDisposed);
        Assert.AreNotSame(oldScope, control.TemplateNameScope);
        Assert.AreSame(firstPart, control.TemplateNameScope!.Find("part"));
        Assert.AreEqual(12d, firstTarget!.Height);
        control.Template = null;
        Assert.IsNull(control.TemplateNameScope);
    }

    [TestMethod]
    public void ElementNameTemplateContributionRespectsPriorityAndWithdraws()
    {
        using var control = new DrawingTemplatedControl();
        DrawingButton? source = null;
        DrawingButton? target = null;
        control.Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingPanel();
            source = new DrawingButton { Width = 12 };
            target = new DrawingButton();
            target.SetStyleValue(DrawingElement.HeightProperty, 3d);
            root.Children.Add(target);
            root.Children.Add(source);
            return root;
        }, context =>
        {
            context.BindSource(target!, DrawingElement.HeightProperty,
                DrawingSourceReference.ElementName("source"), element => element.Width,
                nameof(IView.Width), new DrawingBindingValueOptions(true, 5d, false, null));
            context.RegisterName("source", source!);
        });
        Assert.AreEqual(12d, target!.Height);
        Assert.AreEqual(ValueSource.Template, target.GetValueSource(DrawingElement.HeightProperty));
        source!.Width = 18;
        Assert.AreEqual(18d, target.Height);
        target.Height = 30;
        source.Width = 20;
        Assert.AreEqual(30d, target.Height);
        target.ClearValue(DrawingElement.HeightProperty);
        Assert.AreEqual(20d, target.Height);
        var oldTarget = target;
        control.Template = null;
        Assert.IsTrue(oldTarget.IsDisposed);
        Assert.IsNull(control.TemplateNameScope);
    }
}
