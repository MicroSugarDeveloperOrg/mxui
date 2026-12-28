using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.GTK4.Rendering;
public static class Gtk4PrintDrawingTarget
{
    public static void Draw(nint cairo,Size size,Action<IDrawingContext> paint)
    {using var context=new Cairo.Context(Cairo.Internal.ContextOwnedHandle.FromUnowned(cairo));context.Save();try{context.Scale(.75,.75);var info=new RenderSurfaceInfo(size,(int)Math.Ceiling(size.Width),(int)Math.Ceiling(size.Height),1,1,0);using var session=new Gtk4DrawingSession(context,info,static()=>{});paint(session.Context);}finally{context.Restore();}}
}
