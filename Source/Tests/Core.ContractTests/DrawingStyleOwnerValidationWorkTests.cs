using System.Runtime.CompilerServices;
using System.Diagnostics;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleOwnerValidationWorkTests
{
    private sealed class PropertyOwner : BindableObject
    {
        internal static readonly BindableProperty<PropertyOwner, string> CaptionProperty =
            BindableProperty<PropertyOwner, string>.Create("ValidationCaption", "");
    }
    private sealed class AddedOwnerPanel : DrawingPanel { }
    private sealed class ButtonStylePanel : DrawingPanel
    {
        public override Type StyleKey => typeof(DrawingButton);
    }

    [TestMethod]
    public void SharedSuccessfulChecksUseTheActualClrTypeInsteadOfStyleKey()
    {
        var sheet = new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingButton>(),
            [new(DrawingButton.ContentProperty, "caption")])]);
        using var button = new DrawingButton { Theme = null };
        using var lease = sheet.Attach(button);
        Assert.AreEqual("caption", button.Content);
        using var panel = new ButtonStylePanel { Theme = null };
        var failure = Assert.ThrowsExactly<ArgumentException>(() => sheet.Attach(panel));
        StringAssert.Contains(failure.Message, nameof(ButtonStylePanel));
        Assert.AreEqual("caption", button.Content, "A failed unrelated type must not retire an existing lease.");
    }

    [TestMethod]
    public void FailedOwnerValidationCanRecoverAfterAddOwnerRegistration()
    {
        var property = PropertyOwner.CaptionProperty;
        var sheet = new DrawingStyleSheet([new(DrawingStyleSelector.Any, [new(property, "added")])]);
        using var panel = new AddedOwnerPanel { Theme = null };
        Assert.ThrowsExactly<ArgumentException>(() => sheet.Attach(panel));
        property.AddOwner<AddedOwnerPanel, string>("");
        using var lease = sheet.Attach(panel);
        Assert.AreEqual("added", panel.GetValue(property));
        lease.Dispose();
        Assert.AreEqual("", panel.GetValue(property));
    }

    [TestMethod]
    public void PreviouslyUnmatchedRulesStillValidateBeforePublishingAnyNewContributions()
    {
        var sheet = new DrawingStyleSheet([
            new(DrawingStyleSelector.Any, [new(DrawingElement.WidthProperty, 20d)]),
            new(DrawingStyleSelector.ForClass("invalid"), [new(DrawingStack.SpacingProperty, 2d)])]);
        using var valid = new DrawingPanel { Theme = null };
        using var validLease = sheet.Attach(valid);
        using var invalid = new DrawingPanel { Theme = null };
        invalid.StyleClasses.Add("invalid");
        Assert.ThrowsExactly<ArgumentException>(() => sheet.Attach(invalid));
        Assert.IsTrue(double.IsNaN(invalid.Width), "No setter may commit when a later matched rule has an invalid owner.");
        Assert.AreEqual(20d, valid.Width);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedOwnerChecksAllocateNoPerInstanceValidationArrays()
    {
        var sheet = new DrawingStyleSheet(Enumerable.Range(0, 128).Select(index =>
            new DrawingStyleRule(DrawingStyleSelector.Any, [new(DrawingElement.WidthProperty, (double)index)])));
        using var target = new DrawingPanel { Theme = null };
        var matches = sheet.Match(target);
        bool[]? validated = null;
        for (var index = 0; index < 30; index++) sheet.ValidateOwners(matches, typeof(DrawingPanel), ref validated);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 1000; index++)
        {
            bool[]? nextInstance = null;
            sheet.ValidateOwners(matches, typeof(DrawingPanel), ref nextInstance);
        }
        var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"1000 shared checks of 128 matched rules: {bytes} B.");
        Assert.IsTrue(bytes < 4096, $"Immutable owner validation allocated repeated instance storage: {bytes} B.");
        bool[]? anotherInstance = null;
        sheet.ValidateOwners(matches, typeof(DrawingPanel), ref anotherInstance);
        Assert.AreSame(validated, anotherInstance);
    }

    [TestMethod]
    public void SharedOwnerPlanDoesNotRetainDetachedTargetsAndScopes()
    {
        var sheet = new DrawingStyleSheet([new(DrawingStyleSelector.ForType<DrawingButton>(),
            [new(DrawingButton.ContentProperty, "caption")])]);
        var references = AttachAndRelease(sheet);
        for (var index = 0; index < 3; index++)
        { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(references.Target.IsAlive, "A retained sheet must not retain targets from its successful checks.");
        Assert.IsFalse(references.Scope.IsAlive, "A retained sheet must not retain old membership scopes.");
        GC.KeepAlive(sheet);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedCardStyleAttachmentWork()
    {
        var sheet = new DrawingStyleSheet(Enumerable.Range(0, 64).Select(index =>
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPanel>(),
                [new(DrawingElement.WidthProperty, (double)index + 1)])));
        void Attach()
        {
            using var target = new DrawingPanel { Theme = null };
            using var lease = sheet.Attach(target);
            Assert.AreEqual(64d, target.Width);
        }
        for (var index = 0; index < 20; index++) Attach();
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        for (var index = 0; index < 95; index++) Attach();
        clock.Stop();
        var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"95 complete 64-rule style attach/release cycles: {clock.Elapsed.TotalMilliseconds:F3} ms, {bytes} B.");
        Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(10));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Target, WeakReference Scope) AttachAndRelease(DrawingStyleSheet sheet)
    {
        using var root = new DrawingPanel { Theme = null };
        var target = new DrawingButton { Theme = null };
        using var scope = sheet.AttachScope(root);
        root.Children.Add(target);
        Assert.AreEqual("caption", target.Content);
        root.Children.Remove(target);
        Assert.IsNull(target.Content);
        root.Children.Add(target);
        Assert.AreEqual("caption", target.Content);
        root.Children.Remove(target);
        return (new(target), new(root));
    }
}
