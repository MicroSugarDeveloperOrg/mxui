using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Brushes=MicroSugar.Mxui.Media.Brushes;
using Color=MicroSugar.Mxui.Media.Color;
using Brush=MicroSugar.Mxui.Media.Brush;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    private static Brush TextStrokeInk(string kind) => kind switch
    {
        "image"=>new DrawingImageBrush(DrawingImage.FromRgba32(2,1,new byte[]{255,0,0,255,0,0,255,255}),ImageStretch.Fill),
        "layers"=>new DrawingLayeredBrush(new SolidColorBrush(Color.FromArgb(128,255,0,0)),new LinearGradientBrush(Colors.Lime,Colors.Blue)),
        _=>new LinearGradientBrush(Colors.Red,Colors.Blue)
    };
    [TestMethod]
    [DataRow(SecondEngine.On,"linear")]
    [DataRow(SecondEngine.On,"image")]
    [DataRow(SecondEngine.On,"layers")]
    public void TextAndBorderPaintCompleteBrushesRatherThanFirstColor(bool skia,string kind)
    {
        using var f=new InputRasterFixture(skia); f.Scene.Background=Brushes.White;
        var ink=TextStrokeInk(kind);
        var text=new DrawingTextBlock {Width=240,Height=64,FontSize=28,Text="MMMMMMMMMMMMMMMMMMMM",Foreground=ink};
        var border=new DrawingBorder {Width=240,Height=70,BorderThickness=8,BorderBrush=ink,CornerRadius=new CornerRadius(14)};
        f.Scene.Content=new DrawingStack {Margin=new Thickness(30),Spacing=20,HorizontalAlignment=HorizontalAlignment.Left,Children={text,border}};f.Paint();
        var bounds=SwitchWaveSceneRect(text); var left=0;var right=0;
        for(var y=1;y<45;y++)for(var x=5;x<235;x++)
        {
            var p=BoxPixel(f.Bitmap,bounds.X+x,bounds.Y+y);
            if(kind=="layers") {if(x<70&&p.G>60&&p.R<220&&p.B<180)left++; if(x>170&&p.B>60&&p.R<220&&p.G<180)right++;}
            else {if(x<70&&p.R>p.B+40&&p.G<150)left++; if(x>170&&p.B>p.R+40&&p.G<150)right++;}
        }
        Assert.IsTrue(left>40&&right>40,$"Both ends of the glyphs must retain the paint, {kind}: {left}/{right}");
        var clear=BoxPixel(f.Bitmap,bounds.X+120,bounds.Y+58);Assert.IsTrue(clear.R>245&&clear.G>245&&clear.B>245,"Paint must not leak outside the glyph alpha.");
        var edge=SwitchWaveSceneRect(border);var a=BoxPixel(f.Bitmap,edge.X+30,edge.Y+3);var b=BoxPixel(f.Bitmap,edge.X+210,edge.Y+3);
        if(kind=="layers")Assert.IsTrue(a.G>b.G+40&&b.B>a.B+40,$"Layered stroke: {a}/{b}");
        else Assert.IsTrue(a.R>b.R+100&&b.B>a.B+100,$"Full stroke brush: {a}/{b}");
        Assert.AreSame(ink,text.Foreground);Assert.AreSame(ink,border.BorderBrush);
        var inside=BoxPixel(f.Bitmap,edge.X+120,edge.Y+35);Assert.IsTrue(inside.R>245&&inside.G>245&&inside.B>245,"Stroke must not fill its interior.");
    }
    [TestMethod,DataRow(SecondEngine.On)]
    public void RetainedTextBrushReusesCoverageAfterBrushReplacement(bool skia)
    {
        using var f=new InputRasterFixture(skia);var text=new DrawingTextBlock {Width=360,Height=60,Text="Brush 中文 retained glyphs",FontSize=28,Foreground=TextStrokeInk("linear"),Margin=new Thickness(30)};
        f.Scene.Content=text;var old=RenderPerformanceDiagnostics.Sink;var masks=0;
        RenderPerformanceDiagnostics.Sink=(stage,_,_)=>{if(stage=="Brush.TextMask.Rasterize")masks++;};
        try
        {
            f.Paint();if(!skia)Assert.AreEqual(1,masks);masks=0;
            for(var i=0;i<5;i++)f.Paint(TimeSpan.Zero);
            text.Foreground=TextStrokeInk("image");f.Paint();Assert.AreEqual(0,masks,"Changing paint must not shape or rasterize retained text again.");
            text.FontSize=32;f.Paint();if(!skia)Assert.AreEqual(1,masks);
        }
        finally {RenderPerformanceDiagnostics.Sink=old;}
    }
    [TestMethod]
    [DataRow(SecondEngine.On,1d)]
    [DataRow(SecondEngine.On,1.5d)]
    [DataRow(SecondEngine.On,2d)]
    public void BrushTextPreservesExplicitRichRunOpacityAcrossDpi(bool skia,double dpi)
    {
        using var f=new InputRasterFixture(skia,dpi);f.Scene.Background=Brushes.White;
        var text=new DrawingTextBlock {Width=320,Height=64,TextStyle=new MicroSugar.Mxui.Typography.FontDescriptor("Arial",28,MicroSugar.Mxui.Typography.FontWeight.Bold),Foreground=TextStrokeInk("linear"),
            RichText=new RichTextDocument([new RichTextRun("MMMM",new TextRunStyle(Color:Color.FromArgb(128,0,255,0))),new RichTextRun("MMMMMMMMMMMM")])};
        f.Scene.Content=new DrawingStack {Margin=new Thickness(30),HorizontalAlignment=HorizontalAlignment.Left,Children={text}};f.Paint();
        var bounds=SwitchWaveSceneRect(text);var green=new List<(int X,int Y,System.Drawing.Color Color)>();var blue=0;
        for(var y=0;y<50*dpi;y++)for(var x=0;x<310*dpi;x++)
        {
            var p=f.Bitmap.GetPixel((int)Math.Round(bounds.X*dpi)+x,(int)Math.Round(bounds.Y*dpi)+y);
            if(x<70*dpi&&p.G>245&&p.R is >100 and <220&&p.B is >100 and <220)green.Add(((int)Math.Round(bounds.X*dpi)+x,(int)Math.Round(bounds.Y*dpi)+y,p));
            if(x>230*dpi&&p.B>p.R+50&&p.G<150)blue++;
        }
        var artifacts=Environment.GetEnvironmentVariable("MXUI_BRUSH_ARTIFACTS");
        if(!string.IsNullOrEmpty(artifacts)){Directory.CreateDirectory(artifacts);f.Bitmap.Save(Path.Combine(artifacts,$"rich-{skia}-{dpi}.png"));}
        Assert.IsTrue(green.Count>30&&blue>30,$"Explicit half-opacity green and inherited gradient must both survive ({skia}, {dpi}, {bounds}): {green.Count}/{blue}");
        text.Foreground=Brushes.Black;f.Paint();
        foreach(var pixel in green)
        {
            var original=f.Bitmap.GetPixel(pixel.X,pixel.Y);
            Assert.IsTrue(Math.Abs(original.R-pixel.Color.R)<=2&&Math.Abs(original.G-pixel.Color.G)<=2&&Math.Abs(original.B-pixel.Color.B)<=2,
                "Explicit rich ink must match the backend's original solid foreground path, including its native alpha rasterization.");
        }
    }
    [PerformanceBudget, TestMethod,DataRow(SecondEngine.On)]
    public void RetainedBrushTextHasBoundedIncrementAtNormalViewport(bool skia)
    {
        using var f=new InputRasterFixture(skia);var text=new DrawingTextBlock {Width=480,Height=64,FontSize=28,
            Text="Retained gradient 中文 glyphs",Foreground=Brushes.Black,Margin=new Thickness(30)};f.Scene.Content=text;
        (double P95,long Bytes) Sample(Brush ink)
        {
            text.Foreground=ink;for(var i=0;i<8;i++)f.Paint(TimeSpan.Zero);
            var times=new double[36];var before=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<times.Length;i++){var started=System.Diagnostics.Stopwatch.GetTimestamp();f.Paint(TimeSpan.Zero);times[i]=System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;}
            var bytes=(GC.GetAllocatedBytesForCurrentThread()-before)/times.Length;Array.Sort(times);return(times[34],bytes);
        }
        var solid=Sample(Brushes.Black);var complex=Sample(TextStrokeInk("linear"));
        Console.WriteLine($"Brush text normal viewport=1100x1400 DPI=1.25 {(skia?"Skia":"GDI")}: solid P95={solid.P95:F2}ms/{solid.Bytes}B; gradient P95={complex.P95:F2}ms/{complex.Bytes}B; delta={complex.P95-solid.P95:F2}ms/{complex.Bytes-solid.Bytes}B.");
        Assert.IsTrue(complex.Bytes-solid.Bytes<256*1024,"One retained text mask must not add a full-frame managed allocation.");
        Assert.IsTrue(complex.P95-solid.P95<20,"The retained small text paint must stay within its 20ms incremental P95 budget at the normal viewport.");
    }
}
