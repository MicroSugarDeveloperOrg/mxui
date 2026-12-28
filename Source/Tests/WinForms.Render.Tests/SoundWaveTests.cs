using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod] public void SoundWaveRejectsInvalidOrUnboundedWorkloads()
    {
        using var wave = new DrawingSoundWave();
        wave.Amplitude = double.NaN; wave.Speed = double.PositiveInfinity;
        wave.Detail = 193; wave.LineCount = 25; wave.Mode = (SoundWaveMode)99;
        Assert.AreEqual(.7, wave.Amplitude); Assert.AreEqual(1d, wave.Speed);
        Assert.AreEqual(96, wave.Detail); Assert.AreEqual(10, wave.LineCount); Assert.AreEqual(SoundWaveMode.Layered, wave.Mode);
    }
    [TestMethod] public void SoundWaveMvvmMotionAndTemplateRetirementUseTheExistingSceneLifecycle()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        var model = new SoundWavePageViewModel(); var page = new SoundWavePage(model);
        f.Scene.Content = new DrawingScrollViewer { Content = page }; f.Paint();
        var visual = page.LayeredWave.TemplateNameScope!.Get<AntDesignSoundWaveVisual>("PART_Wave");
        Assert.IsTrue(visual.IsAnimating); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(100)); Assert.IsTrue(visual.Phase > 0);
        model.IsPlaying = false; f.Paint(); Assert.IsFalse(visual.IsAnimating);
        model.IsPlaying = true; model.Speed = 0; f.Paint(); Assert.IsFalse(visual.IsAnimating);
        model.Speed = 2; model.Amplitude = .25; f.Paint(); Assert.IsTrue(visual.IsAnimating); Assert.AreEqual(.25, visual.Amplitude);
        f.Scene.IsReducedMotionPreferred = true; f.Paint(); Assert.IsFalse(visual.IsAnimating);
        f.Scene.IsReducedMotionPreferred = false; f.Paint(); Assert.IsTrue(visual.IsAnimating);
        f.Scene.AnimationsEnabled = false; f.Paint(); Assert.IsFalse(visual.IsAnimating);
        f.Scene.AnimationsEnabled = true; f.Paint(); Assert.IsTrue(visual.IsAnimating);
        page.IsVisible = false; f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16)); Assert.IsFalse(visual.IsAnimating);
        page.IsVisible = true; f.Paint(); Assert.IsTrue(visual.IsAnimating);
        var content = f.Scene.Content; f.Scene.Content = null; Assert.IsFalse(visual.IsAnimating);
        f.Scene.Content = content; f.Paint(); Assert.IsTrue(visual.IsAnimating);
        page.LayeredWave.Template = new DrawingControlTemplate(static _ => new DrawingBorder()); f.Paint();
        Assert.IsTrue(visual.IsDisposed); Assert.IsFalse(visual.IsAnimating);
    }
    [TestMethod, DataRow(SecondEngine.On)] public void SoundWaveThemePaletteChangesWithoutChangingExplicitUserColors(bool skia)
    {
        using var f = new InputRasterFixture(skia); var page = new SoundWavePage(new SoundWavePageViewModel());
        f.Scene.Content = new DrawingScrollViewer { Content = page }; f.Scene.RequestedThemeVariant = ThemeVariant.Light; f.Paint();
        var light = ((SolidColorBrush)page.ThemeWave.Foreground!).Color; var custom = page.LayeredWave.Foreground;
        f.Scene.RequestedThemeVariant = ThemeVariant.Dark; f.Paint();
        Assert.AreNotEqual(light, ((SolidColorBrush)page.ThemeWave.Foreground!).Color);
        Assert.AreSame(custom, page.LayeredWave.Foreground);
    }
    [PerformanceBudget, TestMethod] public void SoundWaveFullPageHasBoundedSoftwareFrameCost()
    {
        using var f = new InputRasterFixture(); f.Scene.IsReducedMotionPreferred = false;
        f.Scene.Content = new DrawingScrollViewer { Content = new SoundWavePage(new SoundWavePageViewModel()) };
        for (var i = 0; i < 5; i++) { f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16)); f.Paint(); }
        var times = new double[60]; var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < times.Length; i++)
        {
            var start = Stopwatch.GetTimestamp(); f.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16)); f.Paint();
            times[i] = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
        }
        var allocated = (GC.GetAllocatedBytesForCurrentThread() - before) / times.Length; Array.Sort(times); var p95 = times[56];
        Console.WriteLine($"SoundWave complete page,1100x1400 DIP@125%,Software/GDI,4 animated visuals: P95 {p95:F2}ms,max {times[59]:F2}ms,{allocated}B/frame; directed offscreen budget50ms/1MiB,not display latency.");
        Assert.IsLessThan(50d, p95); Assert.IsLessThan(1024L * 1024, allocated);
    }
}
