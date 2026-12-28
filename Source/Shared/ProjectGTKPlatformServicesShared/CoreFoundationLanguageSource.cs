using System.Runtime.InteropServices;
using MicroSugar.Mxui.Localization;
namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>GTK on macOS uses CoreFoundation directly, without a Xamarin/Apple binding reference.</summary>
internal sealed class CoreFoundationLanguageSource : PlatformSystemLanguageSource
{
    private const string Library = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private nint _name; private GCHandle _lease;
    protected override string? ReadLanguage()
    {
        var languages = CFLocaleCopyPreferredLanguages(); if (languages == 0) return null;
        try { if (CFArrayGetCount(languages) == 0) return null; var bytes = new byte[512]; return CFStringGetCString(CFArrayGetValueAtIndex(languages, 0), bytes, bytes.Length, 0x08000100) ? System.Text.Encoding.UTF8.GetString(bytes).TrimEnd('\0') : null; }
        finally { CFRelease(languages); }
    }
    protected override void StartCore()
    {
        _name = CFStringCreateWithCString(0, "kCFLocaleCurrentLocaleDidChangeNotification", 0x08000100); _lease = GCHandle.Alloc(this);
        CFNotificationCenterAddObserver(CFNotificationCenterGetLocalCenter(), GCHandle.ToIntPtr(_lease), Callback, _name, 0, 4);
    }
    protected override void StopCore()
    {
        if (_lease.IsAllocated) { CFNotificationCenterRemoveObserver(CFNotificationCenterGetLocalCenter(), GCHandle.ToIntPtr(_lease), _name, 0); _lease.Free(); }
        if (_name != 0) { CFRelease(_name); _name = 0; }
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Notification(nint center, nint observer, nint name, nint obj, nint info);
    private static readonly Notification Callback = (_, observer, _, _, _) => ((CoreFoundationLanguageSource)GCHandle.FromIntPtr(observer).Target!).Refresh();
    [DllImport(Library)] private static extern nint CFLocaleCopyPreferredLanguages();
    [DllImport(Library)] private static extern nint CFArrayGetCount(nint array);
    [DllImport(Library)] private static extern nint CFArrayGetValueAtIndex(nint array, nint index);
    [DllImport(Library)] [return: MarshalAs(UnmanagedType.I1)] private static extern bool CFStringGetCString(nint text, [Out] byte[] buffer, nint size, uint encoding);
    [DllImport(Library)] private static extern nint CFStringCreateWithCString(nint allocator, [MarshalAs(UnmanagedType.LPStr)] string text, uint encoding);
    [DllImport(Library)] private static extern void CFRelease(nint value);
    [DllImport(Library)] private static extern nint CFNotificationCenterGetLocalCenter();
    [DllImport(Library)] private static extern void CFNotificationCenterAddObserver(nint center, nint observer, Notification callback, nint name, nint obj, int behavior);
    [DllImport(Library)] private static extern void CFNotificationCenterRemoveObserver(nint center, nint observer, nint name, nint obj);
}
