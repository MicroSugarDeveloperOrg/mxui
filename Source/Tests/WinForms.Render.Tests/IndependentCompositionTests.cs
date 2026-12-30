using System.Windows.Forms;
using MicroSugar.Mxui.WinForms.Render.Tests;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.NativeWindows;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class IndependentCompositionTests
{
    [TestMethod]
    public void DwmInputMetadataWaitsForNativeReceiptAndRetainsOldImageOnFailedOrPendingPublication()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM unavailable.");
        using var host = new WinFormsRenderSurfaceHost(); host.SetFrame(new Rect(0, 0, 128, 96));
        var feature = (WindowsIndependentCompositionFeature)host.GetFeature<IRenderSurfaceIndependentCompositionFeature>()!;
        long receipt = 0; feature.PresentationTimestampOverride = () => receipt;
        using var layer = feature.CreateLayer(new Rect(2, 3, 32, 24), _ => { });
        var source = (IIndependentCompositionPresentationLayer)layer;
        Assert.IsFalse(source.TryGetPresentation(out _));
        receipt = System.Diagnostics.Stopwatch.GetTimestamp(); Assert.IsTrue(source.TryGetPresentation(out var first));
        Assert.AreEqual(1L, first.ContentVersion); Assert.AreEqual(IndependentCompositionSampleSource.NativeFrameStatistics, first.Source);
        feature.BeforeNativeCommit = () => { feature.BeforeNativeCommit = null; throw new FormatException("commit"); };
        Assert.ThrowsExactly<FormatException>(() => feature.UpdateContents(new[] { new IndependentCompositionContentUpdate(layer, _ => { }) })); feature.BeforeNativeCommit = null;
        Assert.AreEqual(1L, ((IIndependentCompositionContentVersionLayer)layer).ContentVersion);
        receipt = 0; feature.UpdateContents(new[] { new IndependentCompositionContentUpdate(layer, _ => { }) }); layer.SetValue(CompositionVisual.OffsetXProperty, 20);
        Assert.IsTrue(source.TryGetPresentation(out var pending)); Assert.AreEqual(first, pending);
        receipt = System.Diagnostics.Stopwatch.GetTimestamp(); Assert.IsTrue(source.TryGetPresentation(out var next));
        Assert.AreEqual(2L, next.ContentVersion); Assert.AreEqual(22d, next.Transform.OffsetX);
    }

    [TestMethod]
    public void DwmGeometryUsesNativeReportedFrameTimeInsteadOfUiElapsedTime()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM unavailable.");
        using var host = new WinFormsRenderSurfaceHost(); host.SetFrame(new Rect(0, 0, 128, 96));
        var feature = (WindowsIndependentCompositionFeature)host.GetFeature<IRenderSurfaceIndependentCompositionFeature>()!;
        using var layer = feature.CreateLayer(new Rect(2, 3, 32, 24), _ => { });
        using var animation = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(new(new[] { new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 80, TimeSpan.FromSeconds(2)) },
            new[] { new IndependentCompositionBaseline(CompositionVisual.OffsetXProperty, 0) }));
        feature.PresentationTimestampOverride = () => System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency;
        Assert.IsTrue(((IIndependentCompositionPresentationLayer)layer).TryGetPresentation(out var shown));
        Assert.IsTrue(shown.Transform.OffsetX >= 42 && shown.Transform.OffsetX < 50, shown.Transform.OffsetX.ToString());
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void AutomaticStyleUsesActualDwmBoundaryAndWithdrawsSharedPixelsWithoutApplicationLease(bool skia)
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM is unavailable in this session.");
        using var host = new WinFormsRenderSurfaceHost(); host.SetFrame(new Rect(0, 0, 128, 96));
        var info = host.Surface.Info;
        using var bitmap = new System.Drawing.Bitmap(info.PixelWidth, info.PixelHeight);
        using var graphics = System.Drawing.Graphics.FromImage(bitmap);
        var feature = (WindowsIndependentCompositionFeature)host.GetFeature<IRenderSurfaceIndependentCompositionFeature>()!;
        using var scene = new DrawingScene(null) { Background = MicroSugar.Mxui.Media.Brushes.White };
        using var target = new DrawingPanel { IsHitTestVisible = false, Background = MicroSugar.Mxui.Media.Brushes.Red };
        scene.Children.Add(target);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new DispatchBitmapSurface(graphics, info, feature)); renderer.Resize(info);
        target.Arrange(new Rect(8, 8, 40, 32)); DrawingComposition.SetPreferNativeStyleAnimations(target, true);
        var declarations = new[] { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
            new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .35) }, TimeSpan.FromSeconds(1))) };
        using var styles = new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.ForClass("active"),
            Array.Empty<DrawingStyleSetter>(), animations: declarations) }).Attach(target);
        try
        {
            target.StyleClasses.Add("active"); Assert.AreEqual(0L, feature.AllocatedPixelBytes);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            // Shared pixels stay until DWM has processed the hidden layer.
            for (var i = 0; i < 200 && DrawingComposition.GetStyleAnimationDispatch(target)!.State == DrawingDecorationState.AwaitingPresentation; i++)
            {
                Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel((int)(12 * info.ScaleX), (int)(12 * info.ScaleY)).ToArgb());
                Thread.Sleep(5); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            }
            Assert.AreEqual(DrawingDecorationState.Native, DrawingComposition.GetStyleAnimationDispatch(target)!.State);
            Assert.IsTrue(feature.AllocatedPixelBytes > 0); Assert.AreEqual(1, feature.NativeLayers.ActiveLayerCount);
            Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel((int)(12 * info.ScaleX), (int)(12 * info.ScaleY)).ToArgb());
            target.StyleClasses.Remove("active"); Assert.IsTrue(feature.AllocatedPixelBytes > 0, "The layer covers the element until the shared frame shows it again.");
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(0L, feature.AllocatedPixelBytes);
            Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel((int)(12 * info.ScaleX), (int)(12 * info.ScaleY)).ToArgb());
            Assert.AreEqual(1d, target.Opacity); Assert.IsTrue(target.IsVisible);
        }
        finally { renderer.Detach(); }
    }
    private sealed class DispatchBitmapSurface(System.Drawing.Graphics graphics, RenderSurfaceInfo info,
        WindowsIndependentCompositionFeature feature) : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly object _layoutOwner = new();
        public bool IsAvailable => true; public RenderSurfaceInfo Info => info;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => feature as T ?? this as T;
        public IDrawingSession BeginDraw() => new WinFormsDrawingSession(graphics, info, _layoutOwner, () => { });
    }
    [TestMethod]
    public void CompleteSubtreeRetainsHiddenDwmPublicationForContentAndWithdrawsOnGeometryChange()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM is unavailable in this session.");
        using var host = new WinFormsRenderSurfaceHost(); host.SetFrame(new Rect(0, 0, 128, 96));
        using var scene = new DrawingScene(null); using var target = new DrawingPanel { IsHitTestVisible = false };
        using var child = new DrawingBorder { Background = MicroSugar.Mxui.Media.Brushes.Red, Opacity = .5 };
        target.Children.Add(child); scene.Children.Add(target); var renderer = scene.CreateRenderer();
        renderer.Attach(host.Surface); renderer.Resize(host.Surface.Info);
        target.Arrange(new Rect(8, 8, 40, 32)); child.Arrange(new Rect(2, 2, 16, 12));
        try
        {
            var feature = (WindowsIndependentCompositionFeature)host.GetFeature<IRenderSurfaceIndependentCompositionFeature>()!;
            var declarations = new[] { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
                new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .35) }, TimeSpan.FromSeconds(1))) };
            using var session = scene.Decorations.StartSubtree(target, declarations);
            Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State, session.Reason);
            Assert.IsTrue(feature.AllocatedPixelBytes > 0); Assert.IsFalse(scene.Animations.HasActiveAnimations);
            Assert.AreEqual(TimeSpan.Zero, session.Position); Assert.AreEqual(1d, target.Opacity); Assert.IsTrue(target.IsVisible);
            session.Pause(); child.Background = MicroSugar.Mxui.Media.Brushes.Blue;
            // Mutable pixels stay hidden until the shared removal frame; geometry still withdraws ownership.
            Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State);
            Assert.IsTrue(feature.AllocatedPixelBytes > 0); Assert.IsTrue(session.IsPaused);
            target.Arrange(new Rect(8, 8, 44, 32));
            Assert.AreEqual(DrawingDecorationState.Shared, session.State); Assert.IsTrue(session.IsPaused);
            Assert.AreEqual(0L, feature.AllocatedPixelBytes); Assert.AreEqual(0, feature.NativeLayers.ActiveLayerCount);
            session.Dispose(); Assert.AreEqual(1d, target.Opacity);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void FrameworkSchedulerRetiresActualDwmPixelsBeforeDirectPublisherAndPreservesSharedBinding()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM is unavailable in this session.");
        using var host = new WinFormsRenderSurfaceHost(); host.SetFrame(new Rect(0, 0, 128, 96));
        using var scene = new DrawingScene(null); using var target = new DrawingBorder { IsHitTestVisible = false };
        scene.Children.Add(target); var renderer = scene.CreateRenderer(); renderer.Attach(host.Surface); renderer.Resize(host.Surface.Info);
        target.Arrange(new Rect(2, 3, 32, 24));
        try
        {
            var feature = (WindowsIndependentCompositionFeature)host.GetFeature<IRenderSurfaceIndependentCompositionFeature>()!;
            var declarations = new[] { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
                new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .35) }, TimeSpan.FromSeconds(1))) };
            var publication = new DrawingCompositionPublication(new Rect(2, 3, 32, 24), new Rect(0, 0, 32, 24),
                DrawingCompositionPlacement.TargetOverlay, DrawingCompositionSnapshotGuarantees.FixedDecoration);
            using var playback = scene.Decorations.Start(target, declarations, publication,
                context => context.FillRectangle(publication.InkBounds, MicroSugar.Mxui.Media.Color.FromRgb(20, 120, 230)));
            Assert.AreEqual(DrawingDecorationState.Native, playback.State); Assert.IsTrue(feature.AllocatedPixelBytes > 0);
            Assert.IsFalse(scene.Animations.HasActiveAnimations); playback.Pause(); var position = playback.Position;
            using var external = feature.CreateLayer(new Rect(0, 0, 8, 8), context =>
            {
                Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.AreEqual(0, feature.NativeLayers.ActiveLayerCount);
                // The new publisher allocates its own double-buffer before painting;
                // only the 8x8 DIP layer at the current device scale may remain.
                var info = host.Surface.Info;
                var width = (long)Math.Ceiling(8 * info.ScaleX);
                var height = (long)Math.Ceiling(8 * info.ScaleY);
                Assert.AreEqual(width * height * 4 * 2, feature.AllocatedPixelBytes);
                context.FillRectangle(new Rect(0, 0, 8, 8), MicroSugar.Mxui.Media.Colors.Red);
            });
            Assert.AreEqual(position, playback.Position); Assert.IsTrue(playback.IsPaused); playback.Resume();
            using var binding = new DrawingSourceBinding(DrawingSourceReference.Self, _ => .4);
            target.SetBinding(DrawingElement.OpacityProperty, binding);
            Assert.AreEqual(DrawingDecorationState.Suppressed, playback.State); Assert.AreEqual(.4, target.Opacity);
            Assert.IsFalse(scene.Animations.HasActiveAnimations); playback.Dispose(); Assert.IsFalse(external.IsDisposed);
            Assert.AreEqual(1, feature.NativeLayers.ActiveLayerCount); external.Dispose();
            Assert.AreEqual(0L, feature.AllocatedPixelBytes); Assert.AreEqual(0, feature.NativeLayers.ActiveLayerCount);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void StrictTargetDecorationReleasesDwmLayerWhenAVisibleSiblingPaintsLater()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM is unavailable in this session.");
        using var host = new WinFormsRenderSurfaceHost(); host.SetFrame(new Rect(0, 0, 128, 96));
        using var scene = new DrawingScene(null); using var target = new DrawingBorder { IsHitTestVisible = false };
        using var sibling = new DrawingBorder { IsHitTestVisible = false, ZIndex = -1 };
        scene.Children.Add(sibling); scene.Children.Add(target); var renderer = scene.CreateRenderer();
        renderer.Attach(host.Surface); renderer.Resize(host.Surface.Info); target.Arrange(new Rect(2, 3, 32, 24));
        try
        {
            var publication = new DrawingCompositionPublication(new Rect(2, 3, 32, 24), new Rect(0, 0, 32, 24),
                DrawingCompositionPlacement.TargetOverlay, DrawingCompositionSnapshotGuarantees.All);
            var declarations = new[] { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
                new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .35) }, TimeSpan.FromSeconds(1))) };
            var feature = (WindowsIndependentCompositionFeature)host.GetFeature<IRenderSurfaceIndependentCompositionFeature>()!;
            var paints = 0;
            Assert.IsTrue(DrawingIndependentCompositionLease.TryStart(target, declarations, CompositionContentRequirements.None,
                feature, publication, context => { paints++; context.FillRectangle(publication.InkBounds, MicroSugar.Mxui.Media.Color.FromRgb(20, 120, 230)); },
                out var lease, out var reason, out var error, host: host), reason + error);
            using (lease)
            {
                Assert.IsTrue(feature.AllocatedPixelBytes > 0); sibling.ZIndex = 1;
                Assert.IsFalse(lease!.IsActive); Assert.AreEqual(0L, feature.AllocatedPixelBytes); Assert.AreEqual(1, paints);
                StringAssert.Contains(lease.RevocationReason!, "LaterPaintedContent");
            }
            Assert.IsFalse(DrawingIndependentCompositionLease.TryStart(target, declarations, CompositionContentRequirements.None,
                feature, publication, _ => Assert.Fail(), out _, out reason, out _));
            StringAssert.Contains(reason, "LaterPaintedContent"); Assert.AreEqual(0L, feature.AllocatedPixelBytes);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void SharedPagePublishesGeneratedCssAndRevocationRunsTheSameSharedDeclaration()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM is unavailable in this session.");
        using var host = new WinFormsRenderSurfaceHost(); host.SetFrame(new Rect(0, 0, 700, 1200));
        using var scene = new DrawingScene(null); using var page = new RenderSampleComposition();
        scene.Children.Add(page); scene.Arrange(new Rect(0, 0, 700, 1200)); scene.OnLoaded();
        var renderer = scene.CreateRenderer(); renderer.Attach(host.Surface); renderer.Resize(host.Surface.Info);
        try
        {
            var feature = (WindowsIndependentCompositionFeature)host.GetFeature<IRenderSurfaceIndependentCompositionFeature>()!;
            page.PublishDeclared.OnClick(); StringAssert.Contains(page.CompositionStatus.Text!, "CSS 线性声明已发布");
            Assert.IsTrue(feature.AllocatedPixelBytes > 0);
            page.InvalidateDeclared.OnClick(); Assert.AreEqual(0L, feature.AllocatedPixelBytes);
            Assert.IsTrue(scene.Animations.HasActiveAnimations); StringAssert.Contains(page.CompositionStatus.Text!, "CSS 声明已回退共享");
            page.CancelIndependent.OnClick(); Assert.IsFalse(scene.Animations.HasActiveAnimations);
            page.PublishDeclared.OnClick(); Assert.IsTrue(feature.AllocatedPixelBytes > 0);
            var decoration = (DrawingBorder)((DrawingAdorner)page.CompositionAdornerScope.AdornerLayer.GetAdorners(page.CompositedButton).Single()).Child!;
            using var binding = new DrawingSourceBinding(DrawingSourceReference.Self, _ => .4);
            decoration.SetBinding(DrawingElement.OpacityProperty, binding);
            Assert.AreEqual(0L, feature.AllocatedPixelBytes); Assert.AreEqual(.4, decoration.Opacity);
            Assert.IsFalse(scene.Animations.HasActiveAnimations); StringAssert.Contains(page.CompositionStatus.Text!, "保留现有属性贡献");
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void DeclaredLeaseReleasesActualDwmPixelsOnHostGeometryChange()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM is unavailable in this session.");
        using var host = new WinFormsRenderSurfaceHost(); host.SetFrame(new Rect(0, 0, 128, 96));
        using var target = new DrawingBorder { IsHitTestVisible = false };
        var declarations = new[] { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
            new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .35) }, TimeSpan.FromSeconds(1))) };
        var feature = host.GetFeature<IRenderSurfaceIndependentCompositionFeature>(); Assert.IsNotNull(feature);
        var paints = 0;
        Assert.IsTrue(DrawingIndependentCompositionLease.TryStart(target, declarations, CompositionContentRequirements.None, feature,
            new Rect(2, 3, 32, 24), context => { paints++; context.FillRectangle(new Rect(0, 0, 32, 24), MicroSugar.Mxui.Media.Color.FromRgb(20, 120, 230)); },
            out var lease, out var reason, out var error, host: host), reason + error);
        using (lease)
        {
            var revoked = 0; lease!.Revoked += (_, _) => revoked++;
            host.SetFrame(new Rect(0, 0, 140, 110));
            Assert.IsFalse(lease.IsActive); Assert.AreEqual(1, revoked); Assert.AreEqual(1, paints);
            Assert.AreEqual(0L, ((WindowsIndependentCompositionFeature)feature).AllocatedPixelBytes);
        }
    }
    [TestMethod]
    public void NativeChildClipAndParentFirstDestructionAreSafe()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM is unavailable in this session.");
        using var parent = new Form(); using var child = new NativeCompositionChildWindow(parent.Handle);
        child.SetFrame(10, 20, 64, 48); child.SetClip(2, 3, 12, 13); child.SetClip(2, 3, 12, 13);
        var region = CreateRectRgn(0, 0, 0, 0);
        try
        {
            Assert.AreNotEqual(0, GetWindowRgn(child.Handle, region)); GetRgnBox(region, out var bounds);
            Assert.AreEqual(2, bounds.Left); Assert.AreEqual(3, bounds.Top); Assert.AreEqual(14, bounds.Right); Assert.AreEqual(16, bounds.Bottom);
        }
        finally { DeleteObject(region); }
        parent.Dispose(); child.Dispose(); child.Dispose(); Assert.AreEqual(nint.Zero, child.Handle);
    }
    [TestMethod]
    public void NegotiatedDwmPlaybackOwnsAndRetiresItsWholeLayer()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM is unavailable in this session.");
        using var host = new WinFormsRenderSurfaceHost(); host.SetFrame(new Rect(0, 0, 128, 96));
        var feature = host.GetFeature<IRenderSurfaceIndependentCompositionFeature>(); Assert.IsNotNull(feature);
        var capabilities = ((IIndependentCompositionCapabilitiesProvider)feature).IndependentCapabilities;
        Assert.AreEqual(IndependentCompositionExecution.PlatformClock, capabilities.Execution);
        Assert.AreEqual(IndependentCompositionProperties.All | IndependentCompositionProperties.Projection, capabilities.Properties);
        Assert.AreEqual(IndependentCompositionCapabilities.PlatformClock.ExactEasings, capabilities.ExactEasings);
        var selection = IndependentCompositionSelection.Select(feature, null, new[]
        {
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .5, TimeSpan.FromSeconds(1)),
            new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 30, TimeSpan.FromSeconds(1))
        }, requiredFeatures: IndependentCompositionAnimationFeatures.PauseResume);
        Assert.AreEqual(IndependentCompositionRoute.Independent, selection.Route);
        var paints = 0;
        Assert.IsTrue(selection.TryStart(new Rect(2, 3, 32, 24), context =>
        { paints++; context.FillRectangle(new Rect(0, 0, 32, 24), MicroSugar.Mxui.Media.Color.FromRgb(20, 120, 230)); },
            new[] { new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .6) }, out var playback, out var error), error?.ToString());
        using (playback)
        {
            playback!.Pause(); playback.Resume(); Assert.AreEqual(1, paints);
            host.Dispose(); Assert.IsTrue(playback.IsDisposed);
        }
        Assert.AreEqual(0L, ((WindowsIndependentCompositionFeature)feature).AllocatedPixelBytes);
    }
    [TestMethod]
    public void ActualDwmLayerPublishesOnceAndCleansUpWithoutSceneFrames()
    {
        if (!WindowsIndependentCompositionFeature.IsAvailable) Assert.Inconclusive("DWM is unavailable in this session.");
        using var host = new WinFormsRenderSurfaceHost(); host.SetFrame(new Rect(0, 0, 128, 96));
        var feature = host.GetFeature<IRenderSurfaceIndependentCompositionFeature>();
        Assert.IsNotNull(feature, "Hardware DirectComposition creation failed.");
        var native = (WindowsIndependentCompositionFeature)feature;
        var paints = 0;
        using var layer = feature.CreateLayer(new Rect(2, 3, 32, 24), context =>
        { paints++; context.FillRectangle(new Rect(0, 0, 32, 24), MicroSugar.Mxui.Media.Color.FromRgb(20, 120, 230)); });
        var bytes = native.AllocatedPixelBytes; Assert.IsTrue(bytes > 0);
        var original = new InvalidOperationException("Painter failed before publication");
        Assert.AreSame(original, Assert.ThrowsExactly<InvalidOperationException>(() => layer.Update(new Rect(5, 8, 40, 30), _ => throw original)));
        Assert.AreEqual(new Rect(2, 3, 32, 24), layer.Bounds); Assert.AreEqual(bytes, native.AllocatedPixelBytes);
        using var offset = layer.StartAnimation(new(CompositionVisual.OffsetXProperty, 0, 40, TimeSpan.FromMilliseconds(50), iterationCount: 3, autoReverse: true));
        using var rotation = layer.StartAnimation(new(CompositionVisual.RotationAngleProperty, 0, .3, TimeSpan.FromMilliseconds(50)));
        using var scale = layer.StartAnimation(new(CompositionVisual.ScaleXProperty, 1, 1.2, TimeSpan.FromMilliseconds(50)));
        using var opacity = layer.StartAnimation(new(CompositionVisual.OpacityProperty, 1, .5, TimeSpan.FromMilliseconds(50)));
        offset.Pause(); Assert.IsTrue(offset.IsPaused); offset.Resume(); Assert.IsFalse(offset.IsPaused);
        // This blocks the HWND thread deliberately. Native playback does not call the painter.
        Thread.Sleep(350); Assert.AreEqual(1, paints);
        Application.DoEvents(); Assert.IsTrue(offset.IsCompleted); Assert.IsTrue(rotation.IsCompleted);
        host.Dispose(); Assert.IsTrue(layer.IsDisposed); Assert.IsTrue(offset.IsCanceled);
        Assert.AreEqual(0L, native.AllocatedPixelBytes); Assert.IsTrue(native.IsDisposed);
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowRgn(nint window, nint region);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern int GetRgnBox(nint region, out NativeRect rect);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern int DeleteObject(nint value);
}
