using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingRootScopeMembershipTests
{
    private sealed class DynamicKey : DrawingPanel
    {
        private Type _key = typeof(DrawingTextBlock);
        public override Type StyleKey => _key;
        internal void Select(Type key) { _key = key; NotifyStyleChanged(); }
    }

    [TestMethod]
    public void RootClassAndResourcesStayLiveWithoutStylingItsChildren()
    {
        using var root = new DrawingPanel { Theme = null };
        using var child = new DrawingBorder { Theme = null }; root.Children.Add(child);
        root.Resources["width"] = 31d;
        using var lease = new DrawingStyleSheet([new(DrawingStyleSelector.Scope.And(DrawingStyleSelector.ForClass("active")),
            [new(DrawingElement.WidthProperty, new DrawingStyleResourceReference("width"))])]).AttachScope(root);
        Assert.IsTrue(double.IsNaN(root.Width)); root.StyleClasses.Add("active");
        Assert.AreEqual(31d, root.Width); Assert.IsTrue(double.IsNaN(child.Width));
        root.Resources["width"] = 47d; Assert.AreEqual(47d, root.Width);
        root.Width = 99d; root.Resources["width"] = 53d; Assert.AreEqual(99d, root.Width);
        root.ClearValue(DrawingElement.WidthProperty); Assert.AreEqual(53d, root.Width);
        using var later = new DrawingBorder { Theme = null }; root.Children.Add(later);
        Assert.IsTrue(double.IsNaN(later.Width)); root.StyleClasses.Remove("active"); Assert.IsTrue(double.IsNaN(root.Width));
        lease.Dispose(); root.StyleClasses.Add("active"); Assert.IsTrue(double.IsNaN(root.Width));
    }

    [TestMethod]
    public void ATypeCandidateCanBecomeEligibleAndChangeAgain()
    {
        using var root = new DynamicKey { Theme = null };
        using var lease = new DrawingStyleSheet([new(DrawingStyleSelector.Scope.And(DrawingStyleSelector.ForType<DrawingButton>()),
            [new(DrawingElement.WidthProperty, 51d)])]).AttachScope(root);
        Assert.IsTrue(double.IsNaN(root.Width)); root.Select(typeof(DrawingButton)); Assert.AreEqual(51d, root.Width);
        root.Select(typeof(DrawingTextBlock)); Assert.IsTrue(double.IsNaN(root.Width));
        root.Select(typeof(DrawingButton)); Assert.AreEqual(51d, root.Width);
        lease.Dispose(); Assert.IsTrue(double.IsNaN(root.Width));
    }

    [TestMethod]
    public void ScopePositionStillTracksCollectionsOutsideTheAttachedRoot()
    {
        using var parent = new DrawingPanel { Theme = null };
        using var first = new DrawingBorder { Theme = null }; using var root = new DrawingBorder { Theme = null };
        parent.Children.Add(first); parent.Children.Add(root);
        using var lease = new DrawingStyleSheet([new(DrawingStyleSelector.Scope.And(DrawingStyleSelector.NthChild(0, 2)),
            [new(DrawingElement.WidthProperty, 63d)])]).AttachScope(root);
        Assert.AreEqual(63d, root.Width); parent.Children.Remove(first); Assert.IsTrue(double.IsNaN(root.Width));
        parent.Children.Insert(0, first); Assert.AreEqual(63d, root.Width);
    }

    [TestMethod]
    public void SheetsWithVariableDeclarationsContinueToVisitDescendants()
    {
        using var root = new DrawingPanel { Theme = null };
        using var child = new DrawingBorder { Theme = null }; root.Children.Add(child);
        using var declaration = new DrawingStyleSheet([], [new("--width", 71d)]).AttachScope(root);
        using var consumer = new DrawingStyleSheet([new(DrawingStyleSelector.Scope,
            [new(DrawingElement.WidthProperty, new DrawingStyleVariableReference("--width", 7d))])]).AttachScope(child);
        Assert.AreEqual(71d, child.Width); declaration.Dispose(); Assert.AreEqual(7d, child.Width);
    }

    [TestMethod]
    public void DisposalDuringTheInitialSetterDoesNotLeaveAContributingLease()
    {
        using var root = new DrawingBorder { Theme = null };
        root.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(root.Width)) root.Dispose(); };
        using var lease = new DrawingStyleSheet([new(DrawingStyleSelector.Scope,
            [new(DrawingElement.WidthProperty, 83d)])]).AttachScope(root);
        Assert.IsTrue(root.IsDisposed);
    }

    [TestMethod]
    public void AFailedInitialSetterReleasesItsSessionAndAllowsAnotherAttachment()
    {
        using var root = new DrawingBorder { Theme = null }; var failed = false;
        root.PropertyChanged += (_, args) =>
        { if (args.PropertyName == nameof(root.Width) && !failed) { failed = true; throw new InvalidOperationException("setter failure"); } };
        Assert.ThrowsExactly<InvalidOperationException>(() => new DrawingStyleSheet([new(DrawingStyleSelector.Scope,
            [new(DrawingElement.WidthProperty, 83d)])]).AttachScope(root));
        Assert.IsTrue(double.IsNaN(root.Width));
        using var lease = new DrawingStyleSheet([new(DrawingStyleSelector.Scope,
            [new(DrawingElement.WidthProperty, 97d)])]).AttachScope(root);
        Assert.AreEqual(97d, root.Width);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void ManyIndependentScopeAttachmentsRecordTheAllocationBudget()
    {
        var sheet = new DrawingStyleSheet([new(DrawingStyleSelector.Scope, [new(DrawingElement.WidthProperty, 37d)])]);
        using (var warm = new DrawingBorder { Theme = null }) using (sheet.AttachScope(warm)) Assert.AreEqual(37d, warm.Width);
        var roots = Enumerable.Range(0, 500).Select(_ => new DrawingBorder { Theme = null }).ToArray();
        var leases = new List<IDisposable>();
        try
        {
            var before = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
            foreach (var root in roots) leases.Add(sheet.AttachScope(root));
            watch.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine($"Isolated 500 root-only scope attachments: {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B; ordinary controls/sheet, no renderer or reduced viewport.");
            Assert.IsTrue(roots.All(root => root.Width == 37d));
            Assert.IsTrue(bytes < 1_600_000, $"Scope attachment allocated {bytes} B; root-only membership must not allocate whole-tree workspaces.");
            Assert.IsTrue(watch.Elapsed < TimeSpan.FromSeconds(10));
        }
        finally { foreach (var lease in leases) lease.Dispose(); foreach (var root in roots) root.Dispose(); }
    }
}
