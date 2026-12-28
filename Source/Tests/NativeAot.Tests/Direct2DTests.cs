using MicroSugar.Mxui;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct2D;
using MicroSugar.Mxui.Typography;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;

namespace MxuiNativeTests;

internal static class Direct2DTests
{
    [SupportedOSPlatform("windows10.0")]
    internal static void Run()
    {
        if(!OperatingSystem.IsWindowsVersionAtLeast(10))throw new PlatformNotSupportedException();
        var frames=0;
        using var backend=new Direct2DGpuDrawingBackend((surface,_)=>
        {
            if(!surface.TryAcquireRead(out var read))throw new InvalidOperationException("Unpublished GPU frame.");
            read!.Dispose();frames++;
        });
        var info=new RenderSurfaceInfo(new Size(640,360),960,540,1.5,1);
        for(var i=0;i<3;i++)
        using(var frame=backend.BeginGpuDraw(info,new(i+1,TimeSpan.Zero,TimeSpan.Zero)))
        {
            var context=frame.Context;
            context.FillRectangle(new Rect(0,0,640,360),Colors.Black);
            using(context.Save())
            {
                context.ClipRectangle(new Rect(10,10,600,330));
                ((IBrushDrawingContext)context).FillRectangle(new Rect(20,20,200,80),new LinearGradientBrush(Colors.Red,Colors.Blue));
                using(((IBoundedRasterEffectLayerDrawingContext)context).PushBlur(2,4*1024*1024,new Rect(30,120,120,60)))
                    context.FillEllipse(new Rect(30,120,120,60),Colors.Red);
                var text=(ITextStrokeDrawingContext)context;
                using var layout=text.CreateTextLayout(new TextLayoutRequest("Native Direct2D 中文",new FontDescriptor("Arial",24)));
                text.DrawTextLayout(layout,new Point(240,40),Colors.White);
                text.StrokeTextLayout(layout,new Point(240,100),Colors.Blue,new DrawingStrokeStyle(1));
            }
        }
        if(frames!=3||backend.FrameAllocationCount!=1||backend.Metrics.Read().ReadbackTicks!=0)throw new InvalidOperationException("GPU reuse/readback contract failed.");
        if(!backend.RequestRecovery())throw new InvalidOperationException("Device recovery failed.");
        using(var frame=backend.BeginGpuDraw(info,new(4,TimeSpan.Zero,TimeSpan.Zero)))frame.Context.FillRectangle(new Rect(0,0,20,20),Colors.Green);
        Console.WriteLine($"Direct2D smoke PASS; dynamic-code-compiled={RuntimeFeature.IsDynamicCodeCompiled}; frames={frames}; backend={backend.BackendName}");
    }
}
