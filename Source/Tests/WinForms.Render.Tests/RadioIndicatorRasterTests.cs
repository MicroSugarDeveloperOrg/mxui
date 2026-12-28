using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using Size=MicroSugar.Mxui.Size;
using Point=MicroSugar.Mxui.Point;
namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class RadioIndicatorRasterTests
{
    [TestMethod]
    public void RoundIndicatorsMatchUnclippedCoverageAcrossDpi()
    {
        var total=0;
        foreach(var theme in new[]{ThemeVariant.Light,ThemeVariant.Dark})
        foreach(var scale in new[]{1d,1.25,1.5,2})
        {
            using var bitmap=new Bitmap((int)(1100*scale),(int)(1400*scale)); using var graphics=Graphics.FromImage(bitmap);
            using var scene=new DrawingScene(null){RequestedThemeVariant=theme};using var styles=AntDesignStyles.Attach(scene);
            scene.SetDynamicResource(DrawingElement.BackgroundProperty,"antd.surface");
            var page=new DrawingStack{Width=1000,Spacing=16,Margin=new Thickness(24.25),VerticalAlignment=VerticalAlignment.Top};scene.Children.Add(page);
            page.Children.Add(new DrawingTextBlock{Text="Radio · 默认模板 / 未裁剪抗锯齿参考",FontSize=24});
            var pairs=new List<(DrawingRadioButton A,DrawingRadioButton B)>();
            for(var index=0;index<6;index++)
            {
                var row=new DrawingSpace{Spacing=40,ClipToBounds=false};
                DrawingRadioButton Create(string key)=>new(){Width=200,Height=44,Content=index%3==0?"Unchecked":index%3==1?"Checked":"Disabled",IsChecked=index%3==1,IsEnabled=index%3!=2,GroupName=key};
                var a=Create("a"+index);var b=Create("b"+index);row.Children.Add(a);row.Children.Add(b);page.Children.Add(row);pairs.Add((a,b));
                if(index>=3)row.Margin=new Thickness(0,.25,0,0);
            }
            foreach(var pair in pairs)pair.B.TemplateNameScope!.Get<DrawingCheckIndicator>("PART_Indicator").ClipToBounds=false;
            var info=new RenderSurfaceInfo(new Size(1100,1400),bitmap.Width,bitmap.Height,scale,1);var surface=new RadioSurface(graphics,info);var renderer=scene.CreateRenderer();renderer.Attach(surface);renderer.Resize(info);scene.OnLoaded();
            for(var i=0;i<3;i++){page.Measure(1100,1400);page.Arrange(new Rect(0,0,1100,1400));renderer.Render(new(i,TimeSpan.Zero,TimeSpan.Zero));}
            var differences=0;
            foreach(var pair in pairs)
            {
                var a=pair.A.TemplateNameScope!.Get<DrawingCheckIndicator>("PART_Indicator");var b=pair.B.TemplateNameScope!.Get<DrawingCheckIndicator>("PART_Indicator");var pa=Origin(a);var pb=Origin(b);var diff=0;
                for(var y=0;y<(int)(16*scale);y++)for(var x=0;x<(int)(16*scale);x++)if(bitmap.GetPixel((int)(pa.X*scale)+x,(int)(pa.Y*scale)+y).ToArgb()!=bitmap.GetPixel((int)(pb.X*scale)+x,(int)(pb.Y*scale)+y).ToArgb())diff++;
                differences+=diff;
            }
            total+=differences;Console.WriteLine($"Radio scale={scale}: {differences} pixels differ from the unclipped reference.");
            renderer.Detach();
        }
        Console.WriteLine($"Total radio AA reference differences: {total}");Assert.AreEqual(0, total, "Radio clips antialiasing coverage.");
    }
    private static Point Origin(IDrawingElement n){double x=0,y=0;for(var p=n;p!=null;p=p.VisualParent){x+=p.LayoutRect.X;y+=p.LayoutRect.Y;}return new(x,y);}
    private sealed class RadioSurface(Graphics graphics, RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly object _owner = new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new MicroSugar.Mxui.WinForms.Rendering.WinFormsDrawingSession(graphics, info, _owner, () => { });
    }
}
