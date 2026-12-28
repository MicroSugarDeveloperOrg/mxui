using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.WinForms.Rendering;
using Brushes=MicroSugar.Mxui.Media.Brushes;
using Size=MicroSugar.Mxui.Size;

namespace MicroSugar.Mxui.WinForms.Render.Tests;
[TestClass]
public sealed class FocusDamagePixelTests
{
    [TestMethod]
    [DataRow(SecondEngine.On,1d)]
#if !MXUI_TEST_SKIA // Skia is compared at whole scales only.
    [DataRow(SecondEngine.On,1.5d)]
#endif
    public void FocusClickAndWaveStayLocalAndMatchFullPaint(bool skia,double scale)
    {
        using var bitmap=new Bitmap((int)(1280*scale),(int)(780*scale));using var graphics=Graphics.FromImage(bitmap);
        using var scene=new DrawingScene(null){Background=Brushes.White};using var panel=new DrawingPanel();scene.Children.Add(panel);
        using var a=new DrawingButton{Content="Focus A"};using var b=new DrawingButton{Content="Focus B"};using var body=new DrawingBorder{Background=Brushes.Blue};
        panel.Children.Add(a);panel.Children.Add(b);panel.Children.Add(body);
        using var styles=AntDesignStyles.Attach(scene);
        var info=new RenderSurfaceInfo(new Size(1280,780),bitmap.Width,bitmap.Height,scale,scale,1);var renderer=scene.CreateRenderer();if(skia)renderer=renderer.UseSecondEngine();
        using var surface=new Surface(graphics,info);renderer.Attach(surface);renderer.Resize(info);scene.OnLoaded();
        panel.Arrange(new(0,0,1280,780));a.Measure(100,40);a.Arrange(new(20,20,100,40));b.Measure(100,40);b.Arrange(new(140,20,100,40));body.Arrange(new(20,150,1240,610));
        scene.OnGotFocus(EventArgs.Empty);
        try
        {
            void Full(int frame){graphics.Clear(System.Drawing.Color.White);renderer.Render(new(frame,TimeSpan.Zero,TimeSpan.Zero));}
            Full(1);Full(2);Full(3);
            scene.OnPointerPressed(new(PointerPhase.Pressed,PointerDeviceType.Mouse){PointerId=1,Button=MouseButton.Left,X=180,Y=35});
            scene.OnPointerReleased(new(PointerPhase.Released,PointerDeviceType.Mouse){PointerId=1,Button=MouseButton.Left,X=180,Y=35});
            Assert.AreSame(b,scene.FocusedElement);
            void Compare(int frame,TimeSpan delta)
            {
                Assert.IsNotNull(scene.PendingDamage,"Bounded focus feedback must not fall back to full paint.");var damage=scene.PendingDamage!.Value;
                Assert.IsTrue(damage.Bottom<100,$"Focus/wave damaged unrelated body: {damage}");
                var state=graphics.Save();graphics.SetClip(RectangleF.FromLTRB((float)Math.Floor(damage.Left*scale),(float)Math.Floor(damage.Top*scale),(float)Math.Ceiling(damage.Right*scale),(float)Math.Ceiling(damage.Bottom*scale)));
                using(var white=new SolidBrush(System.Drawing.Color.White))graphics.FillRectangle(white,0,0,bitmap.Width,bitmap.Height);
                renderer.Render(new(frame,TimeSpan.Zero,delta,damage));graphics.Restore(state);
                using var partial=(Bitmap)bitmap.Clone();Full(frame+1);
                for(var y=0;y<bitmap.Height;y++)for(var x=0;x<bitmap.Width;x++)if(partial.GetPixel(x,y)!=bitmap.GetPixel(x,y))Assert.Fail($"Partial focus paint differs at {x},{y}, skia={skia}, damage={damage}");
            }
            Compare(4,TimeSpan.FromMilliseconds(80));
            scene.OnKeyDown(new(Key.Tab,ModifierKeys.Shift));Assert.AreSame(a,scene.FocusedElement);Compare(6,TimeSpan.Zero);
            var notifications=0; scene.Invalidated += (_,_) => notifications++;
            Compare(8,TimeSpan.FromSeconds(2)); // The last wave frame must erase its old halo as well.
            Assert.AreEqual(0,notifications,"A consumed final animation frame must not request another full frame.");
            b.InvalidateVisual(); Assert.AreEqual(1,notifications,"Subsequent real changes must still wake the host.");
        }
        finally {renderer.Detach();}
    }
    private sealed class Surface(Graphics graphics,RenderSurfaceInfo info):IRenderSurface,IDrawingSurfaceFeature,IDisposable
    {
        private readonly GdiPathCache _paths=new();private readonly DrawingRasterEffectCache _effects=new();private readonly object _owner=new();
        public bool IsAvailable=>true;public RenderSurfaceInfo Info=>info;
        public T? GetFeature<T>() where T:class,IRenderSurfaceFeature=>this as T;
        public IDrawingSession BeginDraw()=>new WinFormsDrawingSession(graphics,info,_owner,()=>{},_effects,pathCache:_paths);
        public void Dispose(){_paths.Dispose();_effects.Clear();}
    }
}
