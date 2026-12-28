using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.GTK.Rendering;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
public static class GtkPrintDrawingTarget
{
    public static void Draw(nint cairo,Size size,Action<IDrawingContext> paint)
    {using var context=Cairo.Context.Borrow(cairo);context.Save();try{context.Scale(.75,.75);var info=new RenderSurfaceInfo(size,(int)Math.Ceiling(size.Width),(int)Math.Ceiling(size.Height),1,1,0);using var session=new GtkDrawingSession(context,info,static()=>{});paint(session.Context);}finally{context.Restore();}}
}
