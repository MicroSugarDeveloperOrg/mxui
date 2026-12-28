using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class CssGradientPixelTests
{
    [TestMethod]
    public void TextAndStrokeRetainGradientOnGpuAtHighDpi()
    {
        using var device=new Direct3D11Device();IGpuSurfaceLease? output=null;
        using var backend=new Direct2DGpuDrawingBackend((lease,_)=>output=lease,device);
        using var scene=new DrawingScene();
        var ink=new LinearGradientBrush(Colors.Red,Colors.Blue);
        var text=new DrawingTextBlock {Width=240,Height=64,FontSize=28,Text="MMMMMMMMMMMMMMMMMMMM",Foreground=ink};
        scene.Content=new DrawingStack {Margin=new Thickness(30),HorizontalAlignment=HorizontalAlignment.Left,Spacing=20,
            Children={text,new DrawingBorder {Width=240,Height=70,BorderThickness=8,CornerRadius=new CornerRadius(14),BorderBrush=ink}}};
        var info=new RenderSurfaceInfo(new Size(1100,800),2200,1600,2,1);
        using(var session=backend.BeginGpuDraw(info,new(1,TimeSpan.Zero,TimeSpan.Zero)))
            DrawingOffscreenRenderer.Draw(scene.CreateRenderer(),session.Context,info);
        Assert.IsNotNull(output);var pixels=GpuPixelProbe.Read(device,output);var red=0;var blue=0;
        for(var y=60;y<160;y++)for(var x=70;x<530;x++)
        {
            var i=(y*2200+x)*4;
            if(x<200&&pixels[i+2]>pixels[i]+40&&pixels[i+3]>100)red++;
            if(x>400&&pixels[i]>pixels[i+2]+40&&pixels[i+3]>100)blue++;
        }
        Assert.IsTrue(red>100&&blue>100,$"GPU glyph paint must contain both gradient ends: {red}/{blue}");
        var clear=(180*2200+300)*4;Assert.AreEqual(0,pixels[clear+3],"Glyph mask must clear paint outside text.");
        var left=(232*2200+120)*4;var right=(232*2200+480)*4;
        Assert.IsTrue(pixels[left+2]>pixels[right+2]+100&&pixels[right]>pixels[left]+100,"GPU outline must retain its full gradient.");
    }
    [TestMethod]
    public void ConicCssPaintUsesTheSameProgramAtHighDpiOnGpu()
    {
        using var device = new Direct3D11Device(); IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        using var scene = new DrawingScene(); var border = new DrawingBorder { Width = 200, Height = 100 };
        BindableValueSubscription.ApplyLocal(border, DrawingElement.BackgroundProperty,
            DrawingCssPaint.Conic(0, new(.5, true), new(.5, true), new(Colors.Red, new(0, true)), new(Colors.Red, new(.5, true)), new(Colors.Blue, new(.5, true)), new(Colors.Blue, new(1, true))));
        scene.Content = border; var info = new RenderSurfaceInfo(new Size(200, 100), 400, 200, 2, 1);
        using (var session = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
            DrawingOffscreenRenderer.Draw(scene.CreateRenderer(), session.Context, info);
        Assert.IsNotNull(output); var pixels = GpuPixelProbe.Read(device, output);
        var right = (100 * 400 + 300) * 4; var left = (100 * 400 + 100) * 4;
        Assert.IsTrue(pixels[right + 2] > 250 && pixels[right] < 5, "BGRA GPU readback must contain the red half.");
        Assert.IsTrue(pixels[left] > 250 && pixels[left + 2] < 5, "BGRA GPU readback must contain the blue half.");
    }
}
