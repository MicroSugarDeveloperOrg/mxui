using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.Media;
using Brushes=MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod,DataRow(SecondEngine.On)]
    public void ClosureAxisAndDynamicColorGalleryStylesReachRasterPixels(bool skia)
    {
        using var f=new InputRasterFixture(skia);f.Scene.Background=Brushes.White;f.Scene.IsReducedMotionPreferred=false;
        using var styles=GalleryAppearance.Create().AttachScope(f.Scene);
        var box=new DrawingBorder {Theme=null,Width=240,Height=100,Foreground=Brushes.Blue,Margin=new Thickness(30),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
            Child=new DrawingTextBlock {Text="Hover",Foreground=Brushes.Black}};
        box.StyleClasses.Add("css-axis-closure");f.Scene.Content=box;f.Paint(TimeSpan.FromMilliseconds(1000));
        var bounds=SwitchWaveSceneRect(box);var before=BoxPixel(f.Bitmap,bounds.Left+5,bounds.Top+50);
        f.Pointer(box,MicroSugar.Mxui.Input.PointerPhase.Moved);f.Paint(TimeSpan.Zero);f.Paint(TimeSpan.FromMilliseconds(500));
        Assert.AreEqual(76d,box.GetValue(DrawingCssBackground.PositionProperty)[0].X.Resolve(160),.01);
        Assert.AreNotEqual(before,BoxPixel(f.Bitmap,bounds.Left+5,bounds.Top+50));
        box.StyleClasses.Remove("css-axis-closure");box.StyleClasses.Add("css-color-motion-closure");
        f.Scene.OnPointerMoved(new(MicroSugar.Mxui.Input.PointerPhase.Moved,MicroSugar.Mxui.Input.PointerDeviceType.Mouse){X=1000,Y=1200});
        f.Paint(TimeSpan.Zero);f.Paint(TimeSpan.FromMilliseconds(1500));
        var ink=((SolidColorBrush)box.BorderBrush!).Color;var pixel=BoxPixel(f.Bitmap,bounds.Left+3,bounds.Top+50);
        Assert.IsTrue(Math.Abs(pixel.R-ink.R)<4&&Math.Abs(pixel.G-ink.G)<4&&Math.Abs(pixel.B-ink.B)<4);
        box.Foreground=Brushes.Red;f.Paint(TimeSpan.Zero);var changed=BoxPixel(f.Bitmap,bounds.Left+3,bounds.Top+50);
        Assert.AreNotEqual(pixel,changed,"Changing currentColor must repaint the existing keyframe phase.");
    }
    [TestMethod,DataRow(SecondEngine.On)]
    public void BackgroundListTransitionsPaintIntermediateFramesThroughGalleryStyles(bool skia)
    {
        using var f=new InputRasterFixture(skia);f.Scene.Background=Brushes.White;f.Scene.IsReducedMotionPreferred=false;
        using var styles=GalleryAppearance.Create().AttachScope(f.Scene);
        var box=new DrawingBorder {Width=240,Height=100,FontSize=20,Margin=new Thickness(30),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
            Child=new DrawingTextBlock {Text="Hover",Foreground=Brushes.Black}};
        box.StyleClasses.Add("css-background-list-transition");f.Scene.Content=box;f.Paint(TimeSpan.FromMilliseconds(2000));
        int[] Capture(){var bounds=SwitchWaveSceneRect(box);return Enumerable.Range(0,18).SelectMany(y=>Enumerable.Range(0,40).Select(x=>BoxPixel(f.Bitmap,bounds.X+x*6+2,bounds.Y+y*5+2).ToArgb())).ToArray();}
        var before=Capture();f.Pointer(box,MicroSugar.Mxui.Input.PointerPhase.Moved);f.Paint(TimeSpan.Zero);f.Paint(TimeSpan.FromMilliseconds(350));var middle=Capture();
        f.Paint(TimeSpan.FromMilliseconds(1700));var after=Capture();
        Assert.IsTrue(before.Zip(middle,(a,b)=>a!=b).Count(changed=>changed)>30,$"Transition must paint a moving intermediate frame, bounds={SwitchWaveSceneRect(box)}, motion={box.IsMotionEnabled}, position={box.GetValue(DrawingCssBackground.PositionProperty)[0]}.");
        Assert.IsTrue(after.Zip(middle,(a,b)=>a!=b).Count(changed=>changed)>30,"Intermediate paint must differ from the final state.");
        Assert.AreEqual(240d,box.LayoutRect.Width);Assert.AreEqual(100d,box.LayoutRect.Height);
        Assert.AreEqual(3,box.GetValue(DrawingCssBackground.PositionProperty).Count);Assert.AreEqual(2,box.GetValue(DrawingCssBackground.SizeProperty).Count);
    }
    [PerformanceBudget, TestMethod,DataRow(SecondEngine.On)]
    public void AnimatedBackgroundListsKeepNormalViewportAllocationAndFrameIncrementBounded(bool skia)
    {
        using var f=new InputRasterFixture(skia);f.Scene.IsReducedMotionPreferred=false;using var styles=GalleryAppearance.Create().AttachScope(f.Scene);
        var box=new DrawingBorder {Width=420,Height=130,FontSize=18,Margin=new Thickness(30),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
            Child=new DrawingTextBlock {Text="Hover to pause",Foreground=Brushes.Black}};
        box.StyleClasses.Add("css-background-list-motion");f.Scene.Content=box;f.Paint(TimeSpan.Zero);
        (double P95,long Bytes) Sample()
        {
            for(var i=0;i<8;i++)f.Paint(TimeSpan.FromMilliseconds(16));
            var times=new double[36];var before=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<times.Length;i++){var started=System.Diagnostics.Stopwatch.GetTimestamp();f.Paint(TimeSpan.FromMilliseconds(16));times[i]=System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;}
            var bytes=(GC.GetAllocatedBytesForCurrentThread()-before)/times.Length;Array.Sort(times);return(times[34],bytes);
        }
        Assert.IsTrue(box.IsMotionEnabled);
        f.Pointer(box,MicroSugar.Mxui.Input.PointerPhase.Moved);f.Paint(TimeSpan.Zero);var pausedPosition=box.GetValue(DrawingCssBackground.PositionProperty);var paused=Sample();
        Assert.AreEqual(pausedPosition,box.GetValue(DrawingCssBackground.PositionProperty),"Hover must pause the preview during baseline sampling.");
        f.Scene.OnPointerMoved(new(MicroSugar.Mxui.Input.PointerPhase.Moved,MicroSugar.Mxui.Input.PointerDeviceType.Mouse){X=1000,Y=1200});f.Paint(TimeSpan.Zero);var moving=Sample();
        Assert.AreNotEqual(pausedPosition,box.GetValue(DrawingCssBackground.PositionProperty),"Performance sampling must exercise active list interpolation.");
        Console.WriteLine($"Background list 2/3 layers, 1100x1400 DIP,125% {(skia?"Skia":"GDI")}: paused={paused.P95:F2}ms/{paused.Bytes}B; moving={moving.P95:F2}ms/{moving.Bytes}B; delta={moving.P95-paused.P95:F2}ms/{moving.Bytes-paused.Bytes}B.");
        Assert.IsTrue(moving.Bytes-paused.Bytes<256*1024,"Background list sampling must not add a full-frame managed buffer.");
        Assert.IsTrue(moving.P95-paused.P95<25,"Small three-layer paint motion must stay within its incremental 25ms P95 budget.");
    }
}
