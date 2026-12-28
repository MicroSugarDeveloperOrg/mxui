using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK4;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GTK4.Render.Tests;

[TestClass, DoNotParallelize]
public sealed unsafe class ClipboardReadAbiTests
{
    private static string? _mime;
    private static nint _terminator;
    [TestMethod]
    public void ReadAsyncDelegateBindsAndPassesNullTerminatedUtf8WithoutArrayMarshalling()
    {
        // Bind the exact production delegate through an unmanaged entry point. The former
        // LPArray/LPUTF8Str declaration throws here, before GTK can even receive a call.
        var entry=(nint)(delegate* unmanaged[Cdecl]<nint,nint,int,nint,nint,nint,void>)&Probe;
        var start=Marshal.GetDelegateForFunctionPointer<Gtk4ClipboardData.Start>(entry);
        var mime=Marshal.StringToCoTaskMemUTF8("application/vnd.mxui.dock-panel");
        var vector=Marshal.AllocCoTaskMem(2*IntPtr.Size);
        try
        {
            Marshal.WriteIntPtr(vector,0,mime); Marshal.WriteIntPtr(vector,IntPtr.Size,0);
            start(0,vector,0,0,Ready,0);
            Assert.AreEqual("application/vnd.mxui.dock-panel",_mime); Assert.AreEqual(nint.Zero,_terminator);
        }
        finally { Marshal.FreeCoTaskMem(vector); Marshal.FreeCoTaskMem(mime); }
    }
    private static void Ready(nint source,nint result,nint data) { }
    [UnmanagedCallersOnly(CallConvs=new[]{typeof(CallConvCdecl)})]
    private static void Probe(nint source,nint vector,int priority,nint cancellable,nint callback,nint data)
    {
        _mime=Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(vector)); _terminator=Marshal.ReadIntPtr(vector,IntPtr.Size);
    }
}
