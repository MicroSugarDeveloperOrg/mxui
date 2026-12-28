using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Win2D;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace MicroSugar.Mxui.WinUI.Rendering;

internal sealed partial class WinUIDrawingSession
{
    public DrawingPaintMask PushTextMask(TextLayout layout,Point origin,Rect bounds)
    {
        CheckAccess();_=GetCaretBounds(layout,0);Finite(bounds.X);Finite(bounds.Y);Finite(bounds.Width);Finite(bounds.Height);
        if(bounds.Width<=0||bounds.Height<=0)throw new ArgumentOutOfRangeException(nameof(bounds));
        var scale=_dpi/96d;var width=checked((int)Math.Ceiling(bounds.Width*scale));var height=checked((int)Math.Ceiling(bounds.Height*scale));
        if((long)width*height>4*1024*1024)throw new InvalidOperationException("Text paint mask exceeds its 4-megapixel budget.");
        var target=new CanvasRenderTarget(_device,width,height,96);Win2DRasterDrawingSession? raster=null;DrawingPaintMask? mask=null;
        try
        {
            raster=new(_device,new RenderSurfaceInfo(new Size(bounds.Width,bounds.Height),width,height,scale,_generation),_layoutOwner,target:target);
            raster.ConcatTransform(DrawingTransform.Translation(-bounds.X,-bounds.Y));mask=raster.PushTextMask(layout,origin,bounds);
            var active=raster;var coverage=mask;var parent=_current;
            var scope=_states.Save(()=>()=>
            {
                try
                {
                    coverage.Dispose();var pixels=active.CompleteCanvas();
                    var source=new CanvasImageSource(_device,(float)bounds.Width,(float)bounds.Height,_dpi);
                    using(var drawing=source.CreateDrawingSession(Windows.UI.Color.FromArgb(0,0,0,0)))
                        drawing.DrawImage(pixels,new Windows.Foundation.Rect(0,0,bounds.Width,bounds.Height),new Windows.Foundation.Rect(0,0,width,height));
                    var image=new Image {Source=source,Width=bounds.Width,Height=bounds.Height,Stretch=Stretch.Fill,IsHitTestVisible=false};
                    Canvas.SetLeft(image,bounds.X);Canvas.SetTop(image,bounds.Y);parent.Children.Add(image);
                }
                finally{active.Dispose();target.Dispose();}
            });
            return new(mask.Context,scope);
        }
        catch{mask?.Dispose();raster?.Dispose();target.Dispose();throw;}
    }
}
