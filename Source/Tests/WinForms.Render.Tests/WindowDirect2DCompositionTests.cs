using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;

namespace WinForms.Render.Tests;

[TestClass,DoNotParallelize]
public sealed class WindowDirect2DCompositionTests
{
    [TestMethod]
    public void NormalSizeTransparentDirect2DSurfacesRetainIndependentDevicesAndRecover()
    {
        Exception? failure=null;
        var thread=new Thread(()=>
        {
            try
            {
                using var window=new BufferedForm {ClientSize=new(1040,820),FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false};
                window.SetPerPixelAlpha(true,.75);
                var alpha=(IWinFormsWindowAlphaHost)window;
                using var title=WinFormsDirect2D.CreateHost();using var body=WinFormsDirect2D.CreateHost();
                var titleControl=(Control)title.PlatformView.View!;var bodyControl=(Control)body.PlatformView.View!;
                titleControl.Bounds=new(0,0,1040,64);bodyControl.Bounds=new(0,64,1040,756);
                window.Controls.Add(titleControl);window.Controls.Add(bodyControl);
                using var titleScene=new DrawingScene();using var bodyScene=new DrawingScene();
                titleScene.Content=new DrawingTextBlock {Theme=null,Text="D2D title 中文",Foreground=Colors.White};
                bodyScene.Content=new DrawingBorder {Theme=null,Background=new SolidColorBrush(new MicroSugar.Mxui.Media.Color(120,20,60,100)),Content=new DrawingTextBlock {Theme=null,Text="Transparent body",Foreground=Colors.White}};
                using var top=new RenderSurfaceController(title){Renderer=titleScene.CreateRenderer().UseGpu2DRender()};
                using var bottom=new RenderSurfaceController(body){Renderer=bodyScene.CreateRenderer().UseGpu2DRender()};
                titleScene.OnLoaded();bodyScene.OnLoaded();window.Show();
                var topGpu=title.GetFeature<IRenderSurfaceGpuDrawingFeature>()!;var bodyGpu=body.GetFeature<IRenderSurfaceGpuDrawingFeature>()!;
                Pump(()=>topGpu.PreservesContents&&bodyGpu.PreservesContents);
                Assert.IsTrue(alpha.UsesGpuComposition);Assert.AreEqual(alpha.GetCompositionWindow(titleControl),alpha.GetCompositionWindow(bodyControl));
                Assert.AreEqual(64,alpha.GetSurfacePlacement(bodyControl).Bounds.Y);
                var topDevice=title.GetFeature<IRenderSurfaceGraphicsDeviceFeature>()!.GraphicsDevice;
                var oldBodyDevice=body.GetFeature<IRenderSurfaceGraphicsDeviceFeature>()!.GraphicsDevice;
                Assert.AreNotSame(topDevice,oldBodyDevice);
                window.SetPerPixelAlpha(true,.45);bodyControl.Width=1000;bodyControl.Invalidate();bodyControl.Update();
                Assert.AreSame(topDevice,title.GetFeature<IRenderSurfaceGraphicsDeviceFeature>()!.GraphicsDevice);
                Assert.AreSame(oldBodyDevice,body.GetFeature<IRenderSurfaceGraphicsDeviceFeature>()!.GraphicsDevice);
                Assert.AreEqual(.45,alpha.AlphaOpacity);
                bottom.Retry();Pump(()=>bodyGpu.PreservesContents&&bottom.RecoveryStatus.Phase==RenderRecoveryPhase.Ready);
                Assert.AreNotSame(oldBodyDevice,body.GetFeature<IRenderSurfaceGraphicsDeviceFeature>()!.GraphicsDevice);
                Assert.AreSame(topDevice,title.GetFeature<IRenderSurfaceGraphicsDeviceFeature>()!.GraphicsDevice);
                Assert.IsNull(top.LastError,top.LastError?.ToString());Assert.IsNull(bottom.LastError,bottom.LastError?.ToString());
                top.Dispose();titleControl.Dispose();
                Assert.IsTrue(alpha.UsesGpuComposition,"The other live surface must retain window composition.");
                bodyControl.Invalidate();bodyControl.Update();Assert.IsNull(bottom.LastError,bottom.LastError?.ToString());
                window.Close();Assert.IsFalse(title.IsAvailable);Assert.IsFalse(body.IsAvailable);
            }
            catch(Exception error){failure=error;}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(40)),"D2D composition validation timed out.");
        if(failure is not null)ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private static void Pump(Func<bool> ready)
    {
        var timer=Stopwatch.StartNew();while(!ready()&&timer.Elapsed<TimeSpan.FromSeconds(5)){Application.DoEvents();Thread.Sleep(2);}
        Assert.IsTrue(ready(),"Native D2D frames did not become ready.");
    }
}
