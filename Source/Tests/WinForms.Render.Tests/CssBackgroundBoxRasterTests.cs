using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod, DataRow(SecondEngine.On)]
    public void SharedLayoutBrushUsesTheSameInkInBackgroundTextAndBorder(bool skia)
    {
        using var f=new InputRasterFixture(skia); f.Scene.Background=Brushes.White;
        var ink=new DrawingLayoutBrush(Brushes.Red);
        var background=new DrawingBorder { Width=160,Height=60,Background=ink };
        var border=new DrawingBorder { Width=160,Height=60,BorderThickness=6,BorderBrush=ink };
        var text=new DrawingTextBlock { Text="MMMM",FontSize=24,Foreground=ink };
        f.Scene.Content=new DrawingStack { Margin=new Thickness(30),Spacing=16,HorizontalAlignment=HorizontalAlignment.Left,Children={background,border,text} }; f.Paint();
        static bool Red(System.Drawing.Color c)=>c.R>220&&c.G<70&&c.B<70;
        var bg=SwitchWaveSceneRect(background); var edge=SwitchWaveSceneRect(border); var glyph=SwitchWaveSceneRect(text);
        Assert.IsTrue(Red(BoxPixel(f.Bitmap,bg.X+80,bg.Y+30)));
        Assert.IsTrue(Red(BoxPixel(f.Bitmap,edge.X+80,edge.Y+2)),"Border must unwrap the shared brush rather than default to black.");
        var colored=0;
        for(var y=2;y<Math.Min(34,glyph.Height);y++) for(var x=1;x<Math.Min(100,glyph.Width);x++) if(Red(BoxPixel(f.Bitmap,glyph.X+x,glyph.Y+y)))colored++;
        Assert.IsTrue(colored>30,"The existing text color channel must retain the wrapped ink.");
        Assert.AreSame(ink,background.Background); Assert.AreSame(ink,border.BorderBrush); Assert.AreSame(ink,text.Foreground);
    }
    [TestMethod]
    [DataRow(SecondEngine.On, 1d)]
    [DataRow(SecondEngine.On, 1.5d)]
    public void TraditionalBackgroundAreasReachRoundedRasterClipsWithoutCss(bool skia, double dpi)
    {
        using var f = new InputRasterFixture(skia, dpi); f.Scene.Background = Brushes.White;
        var box = new DrawingBorder { Width = 180, Height = 120, Margin = new Thickness(40),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Background = Brushes.Blue, BorderThickness = 8, BorderBrush = Brushes.Transparent,
            Padding = new Thickness(12,16,20,14), CornerRadius = new CornerRadius(48,48,48,48,32,32,32,32) };
        f.Scene.Content = box;
        System.Drawing.Color Pixel(double x, double y)
        {
            var bounds = SwitchWaveSceneRect(box);
            return f.Bitmap.GetPixel((int)Math.Round((bounds.X+x)*dpi),(int)Math.Round((bounds.Y+y)*dpi));
        }
        static bool Blue(System.Drawing.Color c) => c.B > 245 && c.R < 10 && c.G < 10;
        static bool White(System.Drawing.Color c) => c.R > 245 && c.G > 245 && c.B > 245;
        foreach (var clip in Enum.GetValues<DrawingBrushBox>())
        {
            var declared = new DrawingLayoutBrush(Brushes.Blue,clip); box.Background = declared; f.Paint();
            Assert.IsTrue(Blue(Pixel(90,60)), $"Center for {clip}");
            Assert.AreEqual(clip == DrawingBrushBox.BorderBox, Blue(Pixel(4,60)), $"Border band for {clip}");
            Assert.AreEqual(clip != DrawingBrushBox.ContentBox, Blue(Pixel(12,60)), $"Padding band for {clip}");
            var inset = clip == DrawingBrushBox.BorderBox ? new Point(0,0) : clip == DrawingBrushBox.PaddingBox ? new Point(8,8) : new Point(20,24);
            Assert.IsTrue(White(Pixel(inset.X+1,inset.Y+1)), $"Inset elliptical corner for {clip}");
            Assert.AreSame(declared,box.Background,"Drawing must preserve the client brush.");
        }
        box.Background = Brushes.Blue; f.Paint();
        Assert.IsTrue(Blue(Pixel(4,60)),"Removing the optional parameter restores traditional full-background painting.");
    }
}
