using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    public void HiddenSpinInsideRetiringTemplateDoesNotReconnectDisposedOwner()
    {
        using var f = new InputRasterFixture(); DrawingSpin? spin = null;
        var button = new DrawingButton { Template = new DrawingControlTemplate(_ => spin = new DrawingSpin { IsVisible = false }) };
        f.Scene.Content = button; f.Paint(); var old = spin!;
        button.Template = null; f.Paint(); Assert.IsTrue(old.IsDisposed);
    }
    [TestMethod]
    public void SkeletonVariantsRetainContentAndFollowMvvmAndMotionPolicy()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false; var page = new RenderSampleSkeletons { Margin = new Thickness(24) };
        f.Scene.Content = new DrawingScrollViewer { Content = page }; f.Paint();
        var visual = page.Main.TemplateNameScope!.Get<AntDesignSkeletonVisual>("PART_Placeholder"); Assert.IsTrue(visual.IsAnimating, $"Skeleton active={visual.IsActive}, motion={visual.IsMotionEnabled}, visible={visual.IsVisible}, rect={visual.LayoutRect}, root={visual.VisualRoot?.GetType().Name}, owner active={SkeletonAssist.GetIsActive(page.Main)}");
        var original = page.Main.Content; page.Model.Loading = false; f.Paint(); Assert.IsFalse(visual.IsAnimating);
        Assert.IsTrue(page.Main.TemplateNameScope.Get<DrawingContentPresenter>("PART_ContentPresenter").IsVisible);
        var input = ((DrawingStack)original!).Children.OfType<DrawingTextBox>().Single(); input.Text = "保留";
        page.Model.Loading = true; f.Paint(); Assert.IsFalse(input.IsInputEnabled); Assert.AreSame(original, page.Main.Content);
        page.Model.Loading = false; f.Paint(); Assert.AreEqual("保留", input.Text);
        foreach (var kind in new[] { SkeletonKind.Avatar, SkeletonKind.Button, SkeletonKind.Input, SkeletonKind.Image, SkeletonKind.Node })
        {
            var element = new DrawingSkeleton { Margin = new Thickness(24) }; SkeletonAssist.SetKind(element, kind); f.Scene.Content = element; f.Paint();
            Assert.IsTrue(element.LayoutRect.Width > 0); Assert.IsTrue(element.LayoutRect.Height > 0);
            Assert.IsTrue(element.LayoutRect.Width < 200, "Element placeholders use natural sizes unless Block is selected.");
        }
    }
    [TestMethod]
    public void SpinDelayBlocksEmbeddedInputAndPreservesCustomIndicatorAndProgress()
    {
        using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false; var count = 0;
        var button = new DrawingButton { Content = "业务操作" }; button.Click += (_, _) => count++;
        var spin = new DrawingSpin { Content = button, Description = "等待中", Delay = TimeSpan.FromMilliseconds(500), Width = 420, Margin = new Thickness(24) };
        f.Scene.Content = spin; f.Paint(); Assert.IsFalse(spin.IsActive); f.Click(button); Assert.AreEqual(1, count);
        f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(500)); f.Paint(); Assert.IsTrue(spin.IsActive);
        f.Click(button); Assert.AreEqual(1, count); Assert.IsFalse(button.IsInputEnabled);
        spin.IsSpinning = false; f.Paint(); f.Click(button); Assert.AreEqual(2, count);
        spin.Delay = TimeSpan.Zero; spin.IsSpinning = true; f.Paint();
        var indicator = spin.TemplateNameScope!.Get<AntDesignSpinIndicator>("PART_DefaultIndicator"); Assert.IsFalse(indicator.IsAnimating);
        var custom = new DrawingTextBlock { Text = "自定义指示器" }; spin.Indicator = custom; f.Paint(); Assert.IsFalse(indicator.IsVisible);
        Assert.AreSame(custom, spin.TemplateNameScope.Get<DrawingSpinPresenter>("PART_IndicatorPresenter").PresentedContent);
        spin.Indicator = null; spin.Percent = 65; f.Paint(); Assert.IsTrue(indicator.IsVisible); Assert.AreEqual(65d, indicator.Percent);
        Assert.IsFalse(custom.IsDisposed); Assert.IsNull(custom.VisualParent); Assert.IsNull(custom.LogicalParent);
    }
    [TestMethod]
    public void LoadingMotionStopsOnPolicyHideDetachAndTemplateReplacement()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false; var spin = new DrawingSpin { Margin = new Thickness(24) };
        var parent = new DrawingStack(); parent.Children.Add(spin); f.Scene.Content = parent; f.Paint();
        var visual = spin.TemplateNameScope!.Get<AntDesignSpinIndicator>("PART_DefaultIndicator"); Assert.IsTrue(visual.IsAnimating);
        f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(120)); Assert.IsTrue(visual.Phase > 0);
        f.Scene.AnimationsEnabled = false; f.Paint(); Assert.IsFalse(visual.IsAnimating); Assert.IsTrue(spin.IsActive);
        f.Scene.AnimationsEnabled = true; f.Paint(); Assert.IsTrue(visual.IsAnimating);
        f.Scene.IsReducedMotionPreferred = true; f.Paint(); Assert.IsFalse(visual.IsAnimating);
        f.Scene.IsReducedMotionPreferred = false; f.Paint(); Assert.IsTrue(visual.IsAnimating);
        parent.IsVisible = false; f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16)); Assert.IsFalse(visual.IsAnimating);
        parent.IsVisible = true; f.Paint(); Assert.IsTrue(visual.IsAnimating);
        f.Scene.Content = null; Assert.IsFalse(visual.IsAnimating); Assert.IsFalse(spin.IsDisposed);
        f.Scene.Content = parent; f.Paint(); Assert.IsTrue(visual.IsAnimating);
        spin.Percent = 50; f.Paint(); Assert.IsFalse(visual.IsAnimating); spin.Percent = null; f.Paint(); Assert.IsTrue(visual.IsAnimating);
        spin.Template = null; f.Paint(); Assert.IsFalse(visual.IsAnimating); Assert.IsTrue(visual.IsDisposed);
    }
    [TestMethod]
    public void FullscreenSpinCentersInSceneBlocksDismissAndRetiresWithTemplate()
    {
        using var f = new InputRasterFixture(); var spin = new DrawingSpin { IsSpinning = false, IsFullscreen = true, Description = "全屏加载", Margin = new Thickness(24) };
        var input = new DrawingTextBox { Text = "保留" }; var parent = new DrawingStack(); parent.Children.Add(input); parent.Children.Add(spin);
        f.Scene.Content = parent; f.Paint(); input.Focus(); var layout = (AntDesignSpinLayout)spin.TemplateRoot!;
        spin.IsSpinning = true; f.Paint(); Assert.IsTrue(layout.IsFullscreenOpen);
        f.Scene.OnTextInput(new TextInputEventArgs("X")); Assert.AreEqual("保留", input.Text, "Fullscreen loading owns keyboard focus.");
        var loading = spin.TemplateNameScope!.Get<DrawingStack>("PART_Loading");
        var rootBounds = BoundsInScene(loading); Assert.AreEqual(550d, rootBounds.X + rootBounds.Width / 2, 1);
        Assert.AreEqual(700d, rootBounds.Y + rootBounds.Height / 2, 1);
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Escape)); f.Paint(); Assert.IsTrue(layout.IsFullscreenOpen);
        spin.IsSpinning = false; f.Paint(); Assert.IsFalse(layout.IsFullscreenOpen); Assert.AreSame(layout, loading.VisualParent); Assert.AreSame(input, f.Scene.FocusedElement);
        spin.IsSpinning = true; f.Paint(); Assert.IsTrue(layout.IsFullscreenOpen);
        spin.IsEnabled = false; f.Paint(); Assert.IsTrue(layout.IsFullscreenOpen); spin.IsEnabled = true;
        parent.IsVisible = false; f.Paint(); Assert.IsFalse(layout.IsFullscreenOpen);
        parent.IsVisible = true; f.Paint(); Assert.IsTrue(layout.IsFullscreenOpen);
        f.Scene.Content = null; Assert.IsFalse(layout.IsFullscreenOpen); Assert.IsFalse(spin.IsDisposed);
        f.Scene.Content = parent; f.Paint(); Assert.IsTrue(layout.IsFullscreenOpen);
        spin.Template = null; f.Paint(); Assert.IsFalse(layout.IsFullscreenOpen); Assert.IsTrue(loading.IsDisposed);
        var references = AbandonFullscreen(f.Scene);
        for (var i = 0; i < 5; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsTrue(references.All(reference => !reference.IsAlive), "Unmounted fullscreen loading must be collectible without explicit disposal.");
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference[] AbandonFullscreen(DrawingScene scene)
    {
        var spin = new DrawingSpin { IsFullscreen = true }; scene.Content = spin; scene.UpdateLayout();
        var layout = (AntDesignSpinLayout)spin.TemplateRoot!; Assert.IsTrue(layout.IsFullscreenOpen);
        scene.Content = null; Assert.IsFalse(layout.IsFullscreenOpen);
        return new[] { new WeakReference(spin), new WeakReference(layout) };
    }
    public static void RenderLoadingGallery(string directory)
    {
        Directory.CreateDirectory(directory); using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            f.Scene.RequestedThemeVariant = theme;
            f.Scene.Content = new DrawingScrollViewer { Content = new RenderSampleSkeletons { Margin = new Thickness(24) } }; f.Paint();
            f.Bitmap.Save(Path.Combine(directory, $"skeleton-{theme}.png"));
            f.Scene.Content = new DrawingScrollViewer { Content = new RenderSampleSpins { Margin = new Thickness(24) } }; f.Paint();
            f.Bitmap.Save(Path.Combine(directory, $"spin-{theme}.png"));
        }
        f.Scene.RequestedThemeVariant = ThemeVariant.Light;
        foreach (var name in new[] { "skeleton", "spin" })
        {
            var sample = name == "skeleton" ? (DrawingElement)new RenderSampleSkeletons { Margin = new Thickness(24) } : new RenderSampleSpins { Margin = new Thickness(24) };
            f.Scene.Content = new DrawingScrollViewer { Content = sample }; f.Paint();
            for (var i = 0; i < 120; i++) f.Paint();
            var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
            for (var i = 0; i < 40; i++) f.Paint(); watch.Stop();
            Console.WriteLine($"{name} GDI full sample 1100x1400 @125%, motion ON, forced full paint: {watch.Elapsed.TotalMilliseconds / 40:F2} ms/frame, {(GC.GetAllocatedBytesForCurrentThread() - allocated) / 40} B/frame");
        }
        var fullscreen = new DrawingSpin { IsFullscreen = true, Description = "正在加载…" }; f.Scene.Content = fullscreen; f.Paint();
        f.Bitmap.Save(Path.Combine(directory, "spin-fullscreen.png"));
    }
    private static Rect BoundsInScene(IDrawingElement element)
    {
        var x = 0d; var y = 0d; for (var node = element; node is not null; node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
        return new Rect(x, y, element.LayoutRect.Width, element.LayoutRect.Height);
    }
}
