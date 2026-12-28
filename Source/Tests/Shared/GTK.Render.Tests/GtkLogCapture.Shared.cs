using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
namespace GLib;

[Flags]
internal enum LogLevelFlags : uint { Critical = 8, Warning = 16 }
internal delegate void LogFunc(string domain, LogLevelFlags level, string message);

internal static unsafe class Log
{
    private static readonly Dictionary<uint, GCHandle> Handlers = new();
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Receive(nint domain, uint level, nint message, nint data)
    {
        var handler = (LogFunc)GCHandle.FromIntPtr(data).Target!;
        handler(Marshal.PtrToStringUTF8(domain) ?? "", (LogLevelFlags)level, Marshal.PtrToStringUTF8(message) ?? "");
    }
    internal static uint SetLogHandler(string domain, LogLevelFlags flags, LogFunc callback)
    {
        var root = GCHandle.Alloc(callback);
        var id = g_log_set_handler(domain,(uint)flags,(nint)(delegate* unmanaged[Cdecl]<nint,uint,nint,nint,void>)&Receive,GCHandle.ToIntPtr(root));
        lock (Handlers) Handlers.Add(id, root);
        return id;
    }
    internal static void RemoveLogHandler(string domain,uint id)
    {
        g_log_remove_handler(domain,id);
        lock (Handlers) if (Handlers.Remove(id,out var root)) root.Free();
    }
}
