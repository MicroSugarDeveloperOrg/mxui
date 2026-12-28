using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTemplateLifecycleContractTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DisposingOwnerDuringFactoryOrInitializerReleasesUnpublishedPartsOnce(bool duringInitialization)
    {
        using var control = new DrawingTemplatedControl { Theme = null };
        DrawingPanel? root = null;
        DrawingTextBlock? part = null;
        var released = 0;
        control.Template = new DrawingControlTemplate(owner =>
        {
            root = new DrawingPanel { Theme = null };
            part = new DrawingTextBlock { Theme = null };
            root.Children.Add(part);
            root.Disposed += (_, _) => released++;
            part.Disposed += (_, _) => released++;
            if (!duringInitialization) owner.Dispose();
            return root;
        }, context =>
        {
            context.RegisterName("part", part!);
            context.Set(part!, DrawingElement.WidthProperty, 25d);
            context.Owner.Dispose();
        });
        Assert.IsTrue(control.IsDisposed); Assert.IsTrue(root!.IsDisposed); Assert.IsTrue(part!.IsDisposed);
        Assert.AreEqual(2, released); Assert.AreEqual(0, control.Children.Count);
        Assert.IsNull(control.TemplateRoot); Assert.IsNull(control.TemplateNameScope);
        Assert.IsNull(root.VisualParent); Assert.IsNull(root.TemplatedParent);
        Assert.IsFalse(control.ApplyTemplate());
        control.Dispose(); Assert.AreEqual(2, released);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void RetirementStopsBindingReadsBeforeWithdrawalAndStillRestoresBorrowedTargets(bool disposeOwner, bool failCleanup)
    {
        using var control = new DrawingTemplatedControl { Theme = null };
        using var borrowed = new DrawingButton { Theme = null };
        borrowed.SetStyleValue(DrawingElement.HeightProperty, 5d);
        var reads = 0; var cleaned = 0;
        DrawingButton? source = null;
        DrawingPanel? root = null;
        control.Template = new DrawingControlTemplate(_ =>
        {
            root = new DrawingPanel();
            source = new DrawingButton { Theme = null };
            root.Children.Add(source);
            return root;
        }, context =>
        {
            // Initializer-added objects are borrowed, not generated-tree owned.
            root!.Children.Add(borrowed);
            context.RegisterName("source", source!);
            context.BindSource(borrowed, DrawingElement.HeightProperty,
                DrawingSourceReference.ElementName("source"), node => { reads++; return node.Width; }, nameof(DrawingElement.Width));
            // Reverse-order cleanup withdraws this source value first. It must
            // not wake another retiring contribution's reader or converter.
            context.Set(source!, DrawingElement.WidthProperty, 12d);
        });
        control.RegisterTemplateCleanup(new Cleanup(() =>
        {
            cleaned++;
            Assert.IsFalse(root!.IsDisposed);
            Assert.AreEqual(12d, borrowed.Height, "User cleanup still precedes value withdrawal.");
            if (failCleanup) throw new InvalidOperationException("cleanup failed");
        }));
        Assert.AreEqual(12d, borrowed.Height);
        reads = 0;
        void Retire() { if (disposeOwner) control.Dispose(); else control.Template = null; }
        if (failCleanup) Assert.ThrowsExactly<InvalidOperationException>(Retire); else Retire();
        Assert.AreEqual(0, reads, "Retirement must not evaluate bindings against partially withdrawn sources.");
        Assert.AreEqual(1, cleaned);
        Assert.IsTrue(source!.IsDisposed); Assert.IsTrue(root!.IsDisposed);
        Assert.IsFalse(borrowed.IsDisposed); Assert.IsNull(borrowed.VisualParent);
        Assert.AreEqual(5d, borrowed.Height); Assert.AreEqual(ValueSource.Style, borrowed.GetValueSource(DrawingElement.HeightProperty));
        source.Width = 30d; Assert.AreEqual(5d, borrowed.Height);
    }

    [TestMethod]
    public void WithdrawalDoesNotBuildFallbackContentForRetiringPresenters()
    {
        var fallbackBuilds = 0; var explicitBuilds = 0;
        DrawingTextBlock? generated = null;
        DrawingContentPresenter? presenter = null;
        using var control = new DrawingTemplatedControl();
        control.Template = new DrawingControlTemplate(_ =>
        {
            presenter = new DrawingContentPresenter();
            presenter.DataTemplates.Add(new DrawingDataTemplate(_ =>
            { fallbackBuilds++; return new DrawingTextBlock(); }, typeof(string)));
            return presenter;
        }, context =>
        {
            context.Set((DrawingElement)context.Root, DrawingContentPresenter.ContentProperty, "content");
            context.Set((DrawingElement)context.Root, DrawingContentPresenter.ContentTemplateProperty,
                new DrawingDataTemplate(_ => { explicitBuilds++; return generated = new DrawingTextBlock(); }));
        });
        Assert.AreEqual(1, explicitBuilds);
        Assert.AreEqual(0, fallbackBuilds);
        Assert.AreSame(generated, presenter!.PresentedContent);
        control.Template = null;
        Assert.AreEqual(0, fallbackBuilds, "Removing ContentTemplate must not build implicit content that will immediately be disposed.");
        Assert.IsTrue(generated!.IsDisposed);
        Assert.IsTrue(presenter.IsDisposed);
    }
    private sealed class Cleanup(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
    private sealed class PartControl : DrawingTemplatedControl
    {
        public int Applied, Removed, Released, Clicks;
        public bool ThrowOnRemoval;
        protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
        {
            var part = e.NameScope.Get<DrawingButton>("PART_Button");
            Assert.AreSame(TemplateRoot, e.Root);
            EventHandler<ClickEventArgs> handler = (_, _) => Clicks++;
            part.Click += handler;
            RegisterTemplateCleanup(new Cleanup(() => { part.Click -= handler; Released++; }));
            Applied++;
        }
        protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
        {
            Assert.IsFalse(e.Root.IsDisposed);
            Assert.IsNotNull(e.NameScope.Find<DrawingButton>("PART_Button"));
            Removed++;
            if (ThrowOnRemoval) throw new InvalidOperationException("removal failed");
        }
    }
    private static DrawingControlTemplate Template() => new(_ => new DrawingButton(),
        context => context.RegisterName("PART_Button", context.Root));

    [TestMethod]
    public void HooksAndPartLeasesFollowReplacementClearAndOwnerDisposal()
    {
        using var control = new PartControl();
        control.Template = Template();
        var firstRoot = control.TemplateRoot!;
        var firstNames = control.TemplateNameScope!;
        Assert.AreSame(firstRoot, firstNames.Get<DrawingButton>("PART_Button"));
        Assert.IsNull(firstNames.Find<DrawingPanel>("PART_Button"));
        Assert.ThrowsExactly<InvalidOperationException>(() => firstNames.Get<DrawingPanel>("PART_Button"));
        control.Template = Template();
        Assert.IsTrue(firstRoot.IsDisposed);
        Assert.IsNull(firstNames.Find("PART_Button"));
        Assert.AreEqual(2, control.Applied); Assert.AreEqual(1, control.Removed); Assert.AreEqual(1, control.Released);
        Assert.IsFalse(control.ApplyTemplate());
        control.Template = null;
        Assert.AreEqual(2, control.Removed); Assert.AreEqual(2, control.Released);
        control.Template = Template(); control.Dispose();
        Assert.AreEqual(3, control.Removed); Assert.AreEqual(3, control.Released);
    }

    [TestMethod]
    public void RemovalFailureStillReleasesOldPartsAndActivatesReplacement()
    {
        using var control = new PartControl(); control.Template = Template();
        var previous = control.TemplateRoot!;
        control.ThrowOnRemoval = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => control.Template = Template());
        control.ThrowOnRemoval = false;
        Assert.IsTrue(previous.IsDisposed);
        Assert.AreEqual(2, control.Applied); Assert.AreEqual(1, control.Released);
        Assert.IsFalse(control.ApplyTemplate());
    }
}
