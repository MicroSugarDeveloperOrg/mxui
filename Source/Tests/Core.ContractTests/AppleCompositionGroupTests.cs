using System.Globalization;
using CoreAnimation;
using Foundation;
using MicroSugar.Mxui.CompositionTestSupport;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Apple;
using MicroSugar.Mxui.Rendering.Composition;
using Runtime = MicroSugar.Mxui.CompositionTestSupport.AppleNativeDoubleRuntime;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class AppleCompositionGroupTests
{
    [TestInitialize] public void Initialize() => Runtime.Reset();
    [TestCleanup] public void Cleanup() { Assert.AreEqual(0, Runtime.Depth); Assert.AreEqual(0, Runtime.Objects.Count, "Every fake native wrapper, including copies, must be released."); }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void KeyFramesRetainPhaseAcrossPauseAndReverse(bool group)
    {
        using var fixture = new AppleCompositionFixture();
        using var layer = fixture.Create();
        var request = new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty,
            [new(0, 2), new(.25, 14), new(1, 8)], TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(.5), 2, autoReverse: true, holdFinalValue: true)
            .FromPosition(TimeSpan.FromSeconds(.25));
        using var handle = group
            ? Start(layer, new([request], [new(CompositionVisual.OffsetXProperty, 0)]))
            : layer.StartAnimation(request);
        void Check(double expected) => Assert.AreEqual(expected, fixture.Values()[0], 1e-7);
        Check(2);
        Runtime.Now += .5; Check(14);
        handle.Pause();
        Runtime.Now += 10; Check(14);
        handle.Resume();
        Runtime.Now += 1; Check(10);
        Runtime.Now += 1; Check(14);
        Runtime.Now += 2; Check(2);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(false, false)]
    public void FlipFromZeroMatchesSharedProjectedQuadAtMidpointAndEnd(bool aroundX, bool grouped)
    {
        using var fixture = new AppleCompositionFixture();
        using var layer = fixture.Create();
        var axis = aroundX ? CompositionVisual.RotationAngleXProperty : CompositionVisual.RotationAngleYProperty;
        var flip = new IndependentDoubleAnimation(axis, 0, 55, TimeSpan.FromSeconds(2), CompositionEasing.Linear, holdFinalValue: true);
        var constants = new IndependentCompositionBaseline[]
        {
            new(CompositionVisual.CenterPointXProperty, 8), new(CompositionVisual.CenterPointYProperty, 6),
            new(CompositionVisual.PerspectiveDepthProperty, 40)
        };
        if (!grouped)
            foreach (var item in constants) layer.SetValue(item.Property, item.Value);
        using var animation = grouped
            ? Start(layer, new(new[] { flip }.Concat(constants.Select(item =>
                new IndependentDoubleAnimation(item.Property, item.Value, item.Value, flip.Duration))).ToArray(),
                constants.Append(new IndependentCompositionBaseline(axis, 0)).ToArray()))
            : layer.StartAnimation(flip);

        // Project the four image corners from the installed CA model and sampled key path.
        // Do not use the input homography, which could hide a missing native pivot or perspective.
        var pixels = fixture.Pixels;
        var clip = fixture.Root.Sublayers.Single();
        var bounds = layer.Bounds;
        var size = fixture.Info.LogicalSize;
        var start = Runtime.Now;
        foreach (var fraction in new[] { .5, 1.0 })
        {
            Runtime.Now = start + fraction * flip.Duration.TotalSeconds;
            double angle = pixels.Sample(aroundX ? "transform.rotation.x" : "transform.rotation.y");
            var shared = IndependentCompositionProjection.Compute(aroundX ? 55 * fraction : 0, aroundX ? 0 : 55 * fraction, 40, new Point(8, 6));
            Point Project(double x, double y)
            {
                double dx = x - pixels.AnchorPoint.X * bounds.Width, dy = y - pixels.AnchorPoint.Y * bounds.Height;
                double z = (aroundX ? dy : -dx) * Math.Sin(angle);
                double w = 1 + (double)clip.SublayerTransform.M34 * z;
                double cx = clip.AnchorPoint.X * size.Width, cy = clip.AnchorPoint.Y * size.Height;
                double px = pixels.Position.X + dx * (aroundX ? 1 : Math.Cos(angle));
                double py = pixels.Position.Y + dy * (aroundX ? Math.Cos(angle) : 1);
                return new Point(cx + (px - cx) / w, cy + (py - cy) / w);
            }

            // Compare the native quad's pixel coverage with inverse mapping through the shared transform.
            var quad = new[] { Project(0, 0), Project(bounds.Width, 0),
                Project(bounds.Width, bounds.Height), Project(0, bounds.Height) };
            for (int y = 0; y < size.Height; y++)
            for (int x = 0; x < size.Width; x++)
            {
                var sample = new Point(x + .5 - bounds.X, y + .5 - bounds.Y);
                bool expected = shared.TryUnproject(sample, out var local) &&
                    local.X >= 0 && local.X < bounds.Width && local.Y >= 0 && local.Y < bounds.Height;
                bool covered = true;
                for (int i = 0; i < quad.Length; i++)
                {
                    var a = quad[i];
                    var b = quad[(i + 1) % quad.Length];
                    if ((b.X - a.X) * (y + .5 - a.Y) < (b.Y - a.Y) * (x + .5 - a.X)) { covered = false; break; }
                }
                Assert.AreEqual(expected, covered, $"Progress {fraction}, pixel ({x}, {y})");
            }
        }
    }

    [TestMethod]
    public void FlatAnimationDoesNotAdoptUnusedProjectionCenter()
    {
        using var fixture = new AppleCompositionFixture();
        using var layer = fixture.Create();
        layer.SetValue(CompositionVisual.CenterPointXProperty, 8);
        layer.SetValue(CompositionVisual.PerspectiveDepthProperty, 40);
        using var group = Start(layer);
        Assert.AreEqual(0d, fixture.Pixels.AnchorPoint.X);
        Assert.AreEqual(0d, (double)fixture.Root.Sublayers.Single().SublayerTransform.M34);
    }

    [TestMethod]
    public void ContentBatchKeepsPausedClocksAndCommitsDensityTogether()
    {
        using var fixture = new AppleCompositionFixture(); Runtime.Capture = null;
        using var root = fixture.Create(); using var child = fixture.Create(); using var group = Start(root, Request(true));
        var rootPixels = fixture.Root.Sublayers[0].Sublayers[0]; var childPixels = fixture.Root.Sublayers[1].Sublayers[0];
        var oldA = rootPixels.Contents; var oldB = childPixels.Contents; var commits = Runtime.Commits;
        Assert.ThrowsExactly<FormatException>(() => fixture.Feature.UpdateContents(new[] {
            new IndependentCompositionContentUpdate(root, _ => { }, new(2, 2)), new IndependentCompositionContentUpdate(child, _ => throw new FormatException("paint"), new(2, 2)) }));
        Assert.AreSame(oldA, rootPixels.Contents); Assert.AreSame(oldB, childPixels.Contents); Assert.AreEqual(commits, Runtime.Commits);
        fixture.Feature.UpdateContents(new[] { new IndependentCompositionContentUpdate(root, _ => { }, new(2, 2)), new IndependentCompositionContentUpdate(child, _ => { }, new(2, 2)) });
        Assert.AreEqual(commits + 1, Runtime.Commits); Assert.IsTrue(group.IsPaused); Assert.IsFalse(group.IsCanceled);
        Assert.AreEqual(new Point(2, 2), ((IIndependentCompositionRasterizationLayer)root).RasterScale);
        Assert.AreEqual(new Point(2, 2), ((IIndependentCompositionRasterizationLayer)child).RasterScale);
    }
    [TestMethod]
    public void TreeReparentPreservesLocalClocksClipsGroupsAndDescendantOwnership()
    {
        using var fixture = new AppleCompositionFixture(); Runtime.Capture = null;
        using var root = fixture.Create(); var rootClip = fixture.Root.Sublayers[0]; var rootPixels = rootClip.Sublayers[0];
        using var child = fixture.Create(); var childClip = fixture.Root.Sublayers[1]; var childPixels = childClip.Sublayers[0];
        using var group = Start(root, Request(true));
        var local = childPixels.ConvertTimeFromLayer(Runtime.Now, null); var commits = Runtime.Commits;
        fixture.Feature.SetTree(new(new[] { new IndependentCompositionTreeNode(root, clip: new Rect(1, 2, 10, 11)), new IndependentCompositionTreeNode(child, root) }));
        Assert.AreEqual(commits + 1, Runtime.Commits); Assert.IsTrue(group.IsPaused); Assert.IsFalse(group.IsCanceled);
        Assert.AreEqual(local, childPixels.ConvertTimeFromLayer(Runtime.Now, null), 1e-9);
        Assert.AreSame(childClip, rootPixels.Sublayers.Single(layer => layer.Name != "mxui.content-version")); Assert.IsTrue(rootPixels.AllowsGroupOpacity);
        Assert.IsFalse(childClip.MasksToBounds); Assert.IsTrue(rootClip.MasksToBounds);
        Assert.AreEqual(new CoreGraphics.CGRect(1, 2, 10, 11), ((CAShapeLayer)rootPixels.Mask!).Path!.Rect);
        ((IIndependentCompositionMutableContentLayer)child).UpdateContent(_ => { }); Assert.IsTrue(group.IsPaused);
        root.Dispose(); Assert.IsTrue(child.IsDisposed); Assert.AreEqual(0, fixture.Root.Sublayers.Count);
        Assert.AreEqual(0, fixture.Feature.NativeLayers.ActiveLayerCount);
    }

    [TestMethod]
    public void TreeCommitFailureRestoresStructureMaskAndOriginalTiming()
    {
        using var fixture = new AppleCompositionFixture(); Runtime.Capture = null;
        using var root = fixture.Create(); var rootClip = fixture.Root.Sublayers[0]; var rootPixels = rootClip.Sublayers[0];
        using var child = fixture.Create(); var childClip = fixture.Root.Sublayers[1];
        fixture.Feature.SetTree(new(new[] { new IndependentCompositionTreeNode(root, clip: new Rect(1, 2, 10, 11)), new IndependentCompositionTreeNode(child, root) }));
        var begin = rootClip.BeginTime; var offset = rootClip.TimeOffset;
        var error = new FormatException("tree commit"); Runtime.Faults.Add("Commit", error);
        Assert.AreSame(error, Assert.ThrowsExactly<FormatException>(() => fixture.Feature.SetTree(new(new[] { new IndependentCompositionTreeNode(child), new IndependentCompositionTreeNode(root, child) }))));
        Assert.AreSame(rootClip, fixture.Root.Sublayers.Single()); Assert.AreSame(childClip, rootPixels.Sublayers.Single(layer => layer.Name != "mxui.content-version"));
        Assert.AreEqual(begin, rootClip.BeginTime); Assert.AreEqual(offset, rootClip.TimeOffset);
        Assert.AreEqual(new CoreGraphics.CGRect(1, 2, 10, 11), ((CAShapeLayer)rootPixels.Mask!).Path!.Rect);
        root.Dispose(); Assert.IsTrue(child.IsDisposed);
    }
    [TestMethod]
    [DataRow("RemoveGroup")] [DataRow("Model:opacity")] [DataRow("Dispose:delegate")]
    public void IndividualCompletionFailureReleasesWrappersAndRetiresLayer(string operation)
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create();
        using var handle = layer.StartAnimation(new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .2, TimeSpan.FromSeconds(1)));
        var animation = fixture.Pixels.Animations["opacity"];
        animation.Delegate!.AnimationStopped(animation, true);
        var error = new InvalidOperationException(operation); Runtime.Faults.Add(operation, error);
        fixture.Drain();
        Assert.AreSame(error, layer.LastCallbackError); Assert.IsTrue(layer.IsDisposed);
        Assert.AreEqual(0, fixture.Root.Sublayers.Count); Assert.AreEqual(1, Runtime.Objects.Count);
    }
    private static IndependentCompositionAnimationGroup Request(bool paused = false, CompositionEasing easing = CompositionEasing.Linear)
        => new(new[]
        {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 2, 10, TimeSpan.FromSeconds(.4), easing,
                TimeSpan.FromSeconds(.1), holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 4, 20, TimeSpan.FromSeconds(1), easing, TimeSpan.FromSeconds(.1)),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, .2, .8, TimeSpan.FromSeconds(.8), easing,
                TimeSpan.FromSeconds(.1), holdFinalValue: true)
        }, new[] { new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .6),
            new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 12),
            new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, -3) }, paused);
    private static IIndependentCompositionAnimation Start(IIndependentCompositionLayer layer, IndependentCompositionAnimationGroup? request = null)
        => ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(request ?? Request());
    private static void Values(AppleCompositionFixture fixture, double x, double y, double opacity)
    {
        var values = fixture.Values(); Assert.AreEqual(x, values[0], 1e-7); Assert.AreEqual(y, values[1], 1e-7); Assert.AreEqual(opacity, values[2], 1e-7);
    }

    [TestMethod]
    [DataRow("en-US")] [DataRow("fr-FR")] [DataRow("ar-SA")]
    public void RealFactoryCreatesOneNativeGroupWithTypedPathsDelaysFillAndExplicitBaselines(string culture)
    {
        var prior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create();
            layer.SetValue(CompositionVisual.OpacityProperty, 0); Runtime.Frames.Clear(); var before = Runtime.Commits;
            using var handle = Start(layer); Assert.AreEqual(before + 1, Runtime.Commits);
            Assert.AreEqual(1, Runtime.Frames.Count); Assert.AreEqual(1, fixture.Pixels.Animations.Count);
            var native = (CAAnimationGroup)fixture.Pixels.Animations["mxui.independent.group"];
            Assert.AreEqual(1d, native.BeginTime); Assert.AreEqual(1.1, native.Duration); Assert.IsFalse(native.RemovedOnCompletion);
            CollectionAssert.AreEqual(new[] { "transform.translation.x", "transform.translation.y", "opacity" }, native.Animations.Cast<CABasicAnimation>().Select(a => a.KeyPath).ToArray());
            Assert.AreEqual(CAFillMode.Backwards, native.Animations[1].FillMode);
            Assert.AreEqual(CAFillMode.Both, native.Animations[0].FillMode);
            Assert.IsTrue(native.Animations.All(child => child.Delegate is null)); Values(fixture, 2, 4, .2);
            Runtime.Now = 100.6; Assert.AreEqual(10d, fixture.Values()[0], 1e-7); Assert.IsTrue(fixture.Values()[1] > 4);
            Runtime.Now = 102; Values(fixture, 10, 12, .8);
            Assert.IsFalse(handle.IsCompleted, "No UI completion callback was delivered.");
            Assert.AreEqual(1, fixture.Paints); handle.Dispose(); Values(fixture, -3, 12, .6);
            Assert.AreEqual(1f, fixture.Pixels.Speed); Assert.AreEqual(0d, fixture.Pixels.BeginTime); Assert.AreEqual(0d, fixture.Pixels.TimeOffset);
        }
        finally { CultureInfo.CurrentCulture = prior; }
    }

    [TestMethod]
    [DataRow(CompositionEasing.Linear)] [DataRow(CompositionEasing.EaseIn)]
    [DataRow(CompositionEasing.EaseOut)] [DataRow(CompositionEasing.EaseInOut)]
    public void AllMembersShareOneTimeDomainAcrossReverseRepeatAndAtomicPauseResume(CompositionEasing easing)
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create();
        var request = new IndependentCompositionAnimationGroup(new[]
        {
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 12, TimeSpan.FromSeconds(.5), easing, TimeSpan.FromSeconds(.02), 2, true, true),
            new IndependentDoubleAnimation(CompositionVisual.OffsetYProperty, 0, 24, TimeSpan.FromSeconds(.5), easing, TimeSpan.FromSeconds(.02), 2, true, true),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .4, TimeSpan.FromSeconds(.5), easing, TimeSpan.FromSeconds(.02), 2, true, true)
        }, new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 3), new IndependentCompositionBaseline(CompositionVisual.OffsetYProperty, 6),
            new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .8) });
        using var handle = Start(layer, request);
        foreach (var elapsed in new[] { .1, .4, .6, .8, 1.1, 1.4, 1.8 })
        {
            Runtime.Now = 100 + elapsed; var values = fixture.Values();
            Assert.AreEqual(2 * values[0], values[1], 1e-7); Assert.AreEqual(1 - values[0] / 20, values[2], 1e-7);
        }
        var held = fixture.Values(); var reads = Runtime.ClockReads; var commits = Runtime.Commits;
        handle.Pause(); Assert.AreEqual(reads + 1, Runtime.ClockReads); Assert.AreEqual(commits + 1, Runtime.Commits);
        Runtime.Now += 100; CollectionAssert.AreEqual(held, fixture.Values()); handle.Pause(); Assert.AreEqual(commits + 1, Runtime.Commits);
        handle.Resume(); Assert.AreEqual(reads + 2, Runtime.ClockReads); Assert.AreEqual(commits + 2, Runtime.Commits);
        Values(fixture, held[0], held[1], held[2]); Assert.AreEqual(1, fixture.Pixels.Animations.Count);
        Assert.AreEqual(1, Runtime.Operations.Count(step => step == "AddGroup"), "Pause/resume must not rebuild or reinstall member animations.");
        Runtime.Now += 1; Values(fixture, 0, 0, 1);
    }

    [TestMethod]
    public void InitialPauseNeverAdvancesAndDelaySurvivesLongWaitAndShortCompletedMemberPause()
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create(); using var handle = Start(layer, Request(true));
        Values(fixture, 2, 4, .2); Assert.IsTrue(handle.IsPaused); Assert.AreEqual(0f, fixture.Pixels.Speed);
        Runtime.Now += 500; Values(fixture, 2, 4, .2); Assert.IsFalse(handle.IsCompleted);
        handle.Resume(); Runtime.Now += .05; Values(fixture, 2, 4, .2);
        Runtime.Now += .65; Assert.AreEqual(10d, fixture.Values()[0], 1e-7); var held = fixture.Values();
        handle.Pause(); Runtime.Now += 100; CollectionAssert.AreEqual(held, fixture.Values());
        handle.Resume(); Runtime.Now += 1; Values(fixture, 10, 12, .8); handle.Dispose(); Values(fixture, -3, 12, .6);
    }

    [TestMethod]
    public void GroupCompletionIsNotificationOnlyOldCallbacksAndObserverFailureAreIsolated()
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create(); using var handle = Start(layer);
        Runtime.Now += 2; var native = fixture.Pixels.Animations["mxui.independent.group"]; var oldDelegate = native.Delegate!;
        var observer = new InvalidOperationException("observer"); var count = 0;
        handle.Completed += (_, _) => { count++; throw observer; }; fixture.Notify(false); Assert.AreEqual(0, fixture.Callbacks.Count);
        fixture.Notify(); fixture.Notify(); var commits = Runtime.Commits; fixture.Drain();
        Assert.AreEqual(1, count); Assert.AreSame(observer, layer.LastCallbackError); Assert.IsTrue(handle.IsCompleted);
        Assert.AreEqual(commits, Runtime.Commits); Assert.AreEqual(1, fixture.Pixels.Animations.Count);
        handle.Pause(); handle.Resume(); Assert.AreEqual(commits, Runtime.Commits);
        handle.Dispose(); Values(fixture, -3, 12, .6); using var next = Start(layer);
        oldDelegate.AnimationStopped(native, true); fixture.Drain(); Assert.IsFalse(next.IsCompleted); Assert.IsFalse(next.IsCanceled);
    }

    [TestMethod]
    [DataRow("Prepare:transform.translation.y")] [DataRow("Timing:BeginTime")] [DataRow("Timing:TimeOffset")]
    [DataRow("Timing:Speed")] [DataRow("Model:transform.translation.y")] [DataRow("Model:opacity")] [DataRow("AddGroup")]
    public void InitialFailureRollsBackInsideTransactionBeforeAnyCommitCanExposePartialHiddenState(string operation)
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create(); layer.SetValue(CompositionVisual.OpacityProperty, 0);
        Runtime.Frames.Clear(); var error = new InvalidOperationException(operation); Runtime.Faults.Add(operation, error);
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(() => Start(layer)));
        Assert.IsFalse(layer.IsDisposed); Assert.AreEqual(0, fixture.Pixels.Animations.Count);
        Values(fixture, 0, 0, 0); Assert.AreEqual(1f, fixture.Pixels.Speed); Assert.AreEqual(0d, fixture.Pixels.BeginTime);
        Assert.IsTrue(Runtime.Frames.Count > 0); foreach (var frame in Runtime.Frames) CollectionAssert.AreEqual(new[] { 0d, 0, 0 }, frame);
        using var next = Start(layer); Assert.IsFalse(next.IsCanceled);
    }

    [TestMethod]
    [DataRow("Timing:BeginTime")] [DataRow("Timing:TimeOffset")] [DataRow("Timing:Speed")]
    public void PauseFailureRestoresEveryBaselineInTheSameTransaction(string operation)
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create(); using var handle = Start(layer); Runtime.Now += .3;
        Runtime.Frames.Clear(); var error = new InvalidOperationException(operation); Runtime.Faults.Add(operation, error);
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(handle.Pause)); Assert.IsTrue(handle.IsCanceled); Assert.IsFalse(handle.IsPaused);
        Assert.IsFalse(layer.IsDisposed); Values(fixture, -3, 12, .6);
        foreach (var frame in Runtime.Frames) CollectionAssert.AreEqual(new[] { -3d, 12, .6 }, frame);
        Assert.AreEqual(0, fixture.Pixels.Animations.Count); using var next = Start(layer); Assert.IsFalse(next.IsCanceled);
    }

    [TestMethod]
    public void ResumeFailureRestoresGroupWithoutRestartingCompletedShortMember()
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create(); using var handle = Start(layer);
        Runtime.Now += .7; handle.Pause(); Runtime.Now += 10; Runtime.Faults.Add("Timing:Speed", new InvalidOperationException("resume"));
        Assert.Throws<InvalidOperationException>(handle.Resume); Assert.IsTrue(handle.IsCanceled); Values(fixture, -3, 12, .6);
        Assert.AreEqual(1, Runtime.Operations.Count(step => step == "AddGroup"));
    }

    [TestMethod]
    [DataRow("Begin")] [DataRow("Commit")]
    public void TransactionFailureRetiresEntireLayerRatherThanLeavingUnknownNativeState(string operation)
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create(); Runtime.Frames.Clear();
        var error = new InvalidOperationException(operation); Runtime.Faults.Add(operation, error);
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(() => Start(layer)));
        Assert.IsTrue(layer.IsDisposed); Assert.AreEqual(0, fixture.Root.Sublayers.Count);
        foreach (var frame in Runtime.Frames) Assert.AreEqual(0, frame.Length);
    }

    [TestMethod]
    public void DoubleFailureDuringInstallAndRollbackRetiresLayerAndPreservesFirstDiagnostic()
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create(); Runtime.Frames.Clear();
        var error = new InvalidOperationException("install"); Runtime.Faults.Add("AddGroup", error);
        Runtime.Faults.Add("RemoveGroup", new InvalidOperationException("rollback"));
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(() => Start(layer))); Assert.IsTrue(layer.IsDisposed);
        Assert.AreEqual(0, fixture.Root.Sublayers.Count); foreach (var frame in Runtime.Frames) Assert.AreEqual(0, frame.Length);
    }

    [TestMethod]
    public void InstallAndCommitDoubleFailurePreservesInstallDiagnosticAndRetiresBeforeLaterPublication()
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create(); Runtime.Frames.Clear();
        var error = new InvalidOperationException("install"); Runtime.Faults.Add("AddGroup", error);
        Runtime.Faults.Add("Commit", new InvalidOperationException("commit"));
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(() => Start(layer))); Assert.IsTrue(layer.IsDisposed);
        Assert.AreEqual(0, fixture.Root.Sublayers.Count); foreach (var frame in Runtime.Frames) Assert.AreEqual(0, frame.Length);
    }

    [TestMethod]
    public void ParentLayerTimeIsConvertedAndPrivateLayerTimingIsRestored()
    {
        using var fixture = new AppleCompositionFixture();
        fixture.Root.BeginTime = 40; fixture.Root.TimeOffset = 3; fixture.Root.Speed = .5f;
        using var layer = fixture.Create(); fixture.Pixels.BeginTime = 4; fixture.Pixels.TimeOffset = 2; fixture.Pixels.Speed = .75f;
        using var handle = Start(layer); Values(fixture, 2, 4, .2);
        Runtime.Now += .6; Assert.AreEqual(6d, fixture.Values()[0], 1e-7);
        handle.Pause(); var held = fixture.Values(); Runtime.Now += 40; Values(fixture, held[0], held[1], held[2]);
        handle.Resume(); Values(fixture, held[0], held[1], held[2]); handle.Dispose(); Values(fixture, -3, 12, .6);
        Assert.AreEqual(4d, fixture.Pixels.BeginTime); Assert.AreEqual(2d, fixture.Pixels.TimeOffset); Assert.AreEqual(.75f, fixture.Pixels.Speed);
    }

    [TestMethod]
    [DataRow("Model:transform.translation.x")] [DataRow("Dispose:delegate")]
    public void CancelOrReleaseFailureStillReleasesAllObjectsAndRetiresCompleteLayer(string operation)
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create(); using var handle = Start(layer);
        var error = new InvalidOperationException(operation); Runtime.Faults.Add(operation, error);
        Assert.AreSame(error, Assert.Throws<InvalidOperationException>(handle.Dispose)); Assert.IsTrue(handle.IsCanceled);
        Assert.IsTrue(layer.IsDisposed); Assert.AreEqual(0, fixture.Root.Sublayers.Count); Assert.AreEqual(1, Runtime.Objects.Count, "Only caller-owned parent remains.");
    }

    [TestMethod]
    public void HeldOwnershipRequiresIdleLayerAndRejectsRepaintBeforePainterThenScalarReplacementWithdrawsAllMembers()
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create(); using var handle = Start(layer);
        Assert.Throws<InvalidOperationException>(() => Start(layer)); var paints = 0;
        Assert.Throws<InvalidOperationException>(() => layer.Update(layer.Bounds, _ => paints++)); Assert.AreEqual(0, paints);
        layer.SetValue(CompositionVisual.OffsetXProperty, 8); Assert.IsTrue(handle.IsCanceled); Values(fixture, 8, 12, .6);
        Assert.AreEqual(0, fixture.Pixels.Animations.Count);
        using var group = Start(layer); using var scalar = layer.StartAnimation(new(CompositionVisual.OffsetYProperty, 1, 2, TimeSpan.FromSeconds(.3)));
        Assert.IsTrue(group.IsCanceled); Assert.AreEqual(1, fixture.Pixels.Animations.Count);
        Assert.Throws<InvalidOperationException>(() => Start(layer)); scalar.Dispose(); using var next = Start(layer);
    }

    [TestMethod]
    [DataRow(1d, 1d)] [DataRow(1.5d, 2d)] [DataRow(2d, 2d)]
    public void LocalTopLeftOffsetsAreNotRescaledAndDpiChangeWithdrawsWholeGroup(double scale, double scaleY)
    {
        using var fixture = new AppleCompositionFixture(scale, scaleY); using var layer = fixture.Create(); using var handle = Start(layer);
        Assert.AreEqual(2.25, fixture.Pixels.Position.X); Assert.AreEqual(3.5, fixture.Pixels.Position.Y); Values(fixture, 2, 4, .2);
        Assert.AreEqual(4.25, fixture.Pixels.Position.X + fixture.Values()[0]); Assert.AreEqual(7.5, fixture.Pixels.Position.Y + fixture.Values()[1]);
        fixture.Notify(); fixture.ChangeDpi(1.25); fixture.Drain(); Assert.IsTrue(handle.IsCanceled); Assert.IsTrue(layer.IsDisposed);
        Assert.AreEqual(0, fixture.Root.Sublayers.Count); Assert.IsFalse(handle.IsCompleted);
    }

    [TestMethod]
    public void HideAndFeatureDisposeReleaseAllLayersEvenWhenFirstGroupCleanupFails()
    {
        using var fixture = new AppleCompositionFixture(); using var first = fixture.Create(); using var second = fixture.Create();
        using var a = Start(first); using var b = Start(second); Runtime.Faults.Add("Dispose:delegate", new InvalidOperationException("cleanup"));
        Assert.Throws<InvalidOperationException>(fixture.Hide); Assert.IsTrue(first.IsDisposed); Assert.IsTrue(second.IsDisposed);
        Assert.IsTrue(a.IsCanceled); Assert.IsTrue(b.IsCanceled); Assert.AreEqual(1, Runtime.Objects.Count);
    }

    [TestMethod]
    public void WrongThreadDoesNotWithdrawOrMutateGroup()
    {
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create(); using var handle = Start(layer);
        var commits = Runtime.Commits; NSThread.IsMain = false;
        try { Assert.Throws<InvalidOperationException>(handle.Pause); Assert.Throws<InvalidOperationException>(handle.Dispose); }
        finally { NSThread.IsMain = true; }
        Assert.IsFalse(handle.IsCanceled); Assert.AreEqual(commits, Runtime.Commits); Assert.AreEqual(1, fixture.Pixels.Animations.Count);
    }

    [TestMethod]
    public void EveryTypedPropertyBaselineAndNativeLimitsAreValidatedBeforeAllocation()
    {
        var properties = new[] { CompositionVisual.OpacityProperty, CompositionVisual.OffsetXProperty, CompositionVisual.OffsetYProperty,
            CompositionVisual.ScaleXProperty, CompositionVisual.ScaleYProperty, CompositionVisual.RotationAngleProperty };
        var plan = new AppleCompositionGroupPlan(new(properties.Select(p => new IndependentDoubleAnimation(p, .25, .75, TimeSpan.FromTicks(1))).ToArray(),
            properties.Reverse().Select(p => new IndependentCompositionBaseline(p, .625)).ToArray()), _ => .5);
        Assert.AreEqual(6, plan.Members.Count); Assert.IsTrue(plan.Members.All(m => m.Baseline == .625 && m.Previous == .5));
        CollectionAssert.AreEqual(new[] { "opacity", "transform.translation.x", "transform.translation.y", "transform.scale.x", "transform.scale.y", "transform.rotation.z" }, plan.Members.Select(m => m.KeyPath).ToArray());
        plan.ValidateParentTime(100); Assert.Throws<NotSupportedException>(() => plan.ValidateParentTime(double.NaN));
        Assert.Throws<NotSupportedException>(() => plan.ValidateParentTime(1e12));
        var curve = new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 1, TimeSpan.FromSeconds(1), iterationCount: 16777217);
        Assert.Throws<NotSupportedException>(() => new AppleCompositionGroupPlan(new(new[] { curve }, new[] { new IndependentCompositionBaseline(curve.Property, 0) }), _ => 0));
        using var fixture = new AppleCompositionFixture(); using var layer = fixture.Create();
        Assert.AreEqual(IndependentCompositionGroupGuarantees.ExactProjection, fixture.Feature.GroupGuarantees); // Timing + coordinates + projection; no translated-pixel equivalence.
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.SelectExactTranslationGroup(fixture.Feature, null, Request().Animations).Route);
        Assert.AreEqual(IndependentCompositionEasings.Linear, fixture.Feature.IndependentCapabilities.ExactEasings);
    }
}
