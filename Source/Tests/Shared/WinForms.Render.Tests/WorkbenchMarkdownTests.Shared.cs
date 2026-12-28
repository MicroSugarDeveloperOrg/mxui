using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Input;
using System.Diagnostics;
namespace MicroSugar.Mxui.WinForms.Render.Tests;
public partial class AntDesignInputTests
{
    private static void WorkbenchSta(Action action)
    {
        Exception? error=null;var thread=new Thread(()=>{try{action();}catch(Exception failure){error=failure;}});
        thread.SetApartmentState(ApartmentState.STA);thread.Start();Assert.IsTrue(thread.Join(TimeSpan.FromMinutes(5)),"Workbench UI validation timed out.");
        if(error is not null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
