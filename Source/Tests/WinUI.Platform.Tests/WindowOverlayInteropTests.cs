using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.WinUI.Platform.Tests;
[TestClass,DoNotParallelize]
public sealed class WindowOverlayInteropTests
{
    [TestMethod] public void OverlayIsOwnedTopmostTransparentAndNonactivatingWithDeterministicSubclassRelease()
    {
        Exception? failure=null;
        var thread=new Thread(()=>
        {
            nint owner=0, overlay=0;
            try
            {
                owner=CreateWindowExW(0,"STATIC","owner",0x80000000,150,180,400,300,0,0,0,0);
                overlay=CreateWindowExW(0,"STATIC","overlay",0x80000000,0,0,60,60,0,0,0,0);
                Assert.AreNotEqual(nint.Zero,owner); Assert.AreNotEqual(nint.Zero,overlay);
                var active=GetActiveWindow();
                var origin=WindowOverlayInterop.ScreenOrigin(owner,new Rect(20,30,40,40),1.5);
                Assert.AreEqual((180,225),origin);
                using(var native=new WindowOverlayInterop(overlay,owner))
                {
                    Assert.AreEqual(owner,GetWindow(overlay,4));
                    var style=(long)User32Interop.GetWindowLongPtr(overlay,-20);
                    Assert.AreEqual(0x080000a0L,style&0x080000a0L);
                    Assert.AreEqual(new nint(-1),SendMessageW(overlay,0x84,0,0));
                    Assert.AreEqual(new nint(3),SendMessageW(overlay,0x21,0,0));
                    native.RaiseWithoutActivation(); Assert.AreEqual(active,GetActiveWindow());
                    Assert.AreNotEqual(0L,(long)User32Interop.GetWindowLongPtr(overlay,-20)&8); // WS_EX_TOPMOST
                }
                // The same HWND can be leased again; a destroyed HWND can also be retired safely.
                using(var native=new WindowOverlayInterop(overlay,owner)) { DestroyWindow(overlay); overlay=0; }
                Assert.IsTrue(IsWindow(owner));
            }
            catch(Exception error) { failure=error; }
            finally { if(overlay!=0) DestroyWindow(overlay); if(owner!=0) DestroyWindow(owner); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(15)));
        if(failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,nint parent,nint menu,nint instance,nint data);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window,uint command);
    [DllImport("user32.dll")] private static extern nint GetActiveWindow();
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window,uint message,nuint wParam,nint lParam);
}
