// Test-only native API doubles for the exact SystemThemeProvider source. This
// verifies subscription ownership and notifications, not JNI or Android dispatch.
namespace Java.Lang
{
    public class Object : IDisposable
    { public bool IsDisposed {get;private set;} public void Dispose()=>IsDisposed=true; }
}
namespace Android.Content
{
    public sealed class Intent : IDisposable { public bool Disposed;public Intent(){}public Intent(Intent other){}public void Dispose()=>Disposed=true; }
    public enum TrimMemory { Complete }
    public interface IComponentCallbacks2
    { void OnConfigurationChanged(Res.Configuration configuration);void OnLowMemory();void OnTrimMemory(TrimMemory level); }
}
namespace Android.Content.Res
{
    [Flags]public enum UiMode { NightUndefined=0,NightNo=16,NightYes=32,NightMask=48 }
    public sealed class Configuration { public UiMode UiMode {get;set;}=UiMode.NightNo; }
    public sealed class Resources { public Configuration Configuration {get;}=new(); }
}
namespace Android.App
{
    public enum Result { Ok, Canceled }
    public sealed class Application
    {
        public static Application Context {get;set;}=new();
        public Content.Res.Resources Resources {get;}=new();
        internal readonly List<Content.IComponentCallbacks2> Callbacks=new();
        internal int Registrations,Unregistrations;
        internal bool FailRegister;
        internal Action? Registered;
        public void RegisterComponentCallbacks(Content.IComponentCallbacks2 callback)
        {Registrations++;if(FailRegister)throw new InvalidOperationException("registration failed");Callbacks.Add(callback);Registered?.Invoke();}
        public void UnregisterComponentCallbacks(Content.IComponentCallbacks2 callback){Unregistrations++;Callbacks.Remove(callback);}
        internal void Dispatch(Content.Res.UiMode mode)
        {Resources.Configuration.UiMode=mode;foreach(var callback in Callbacks.ToArray())callback.OnConfigurationChanged(Resources.Configuration);}
    }
    public class Activity
    {
        public Application Application {get;set;}=Application.Context;
        public Content.Intent? Intent { get; set; }
        internal int LastRequestCode;internal string[]? LastPermissionNames;internal Action? Launch;
        public void RunOnUiThread(Action action)=>action();
        public void StartActivityForResult(Content.Intent intent,int code) { LastRequestCode=code;Launch?.Invoke(); }
        public void RequestPermissions(string[] names,int code) { LastRequestCode=code;LastPermissionNames=names;Launch?.Invoke(); }
        internal int NativeDispatchCount;
        internal Func<Views.KeyEvent?,bool>? NativeDispatch;
        public virtual bool OnCreateOptionsMenu(Views.IMenu? menu)=>false;
        public virtual bool OnPrepareOptionsMenu(Views.IMenu? menu)=>false;
        public virtual bool OnOptionsItemSelected(Views.IMenuItem item)=>false;
        public virtual bool DispatchKeyEvent(Views.KeyEvent? e)
        { NativeDispatchCount++;return NativeDispatch?.Invoke(e) ?? false; }
        internal int NativeBacks;
        public virtual void OnBackPressed() => NativeBacks++;
        public global::Android.Window.IOnBackInvokedDispatcher OnBackInvokedDispatcher { get; } = new global::Android.Window.BackDispatcher();
        internal int NativeResults, NativePermissions, NativeDestroyed;
        protected virtual void OnCreate(OS.Bundle? state) { }
        protected virtual void OnResume() { }
        protected virtual void OnNewIntent(Content.Intent? intent) { }
        protected virtual void OnDestroy() { NativeDestroyed++; }
        protected virtual void OnActivityResult(int requestCode, Result resultCode, Content.Intent? data) { NativeResults++; }
        public virtual void OnRequestPermissionsResult(int requestCode, string[] permissions, Content.PM.Permission[] grantResults) { NativePermissions++; }
    }
}
namespace Android.Views
{
    public interface IMenu {}
    public interface IMenuItem {}
    public enum Keycode { Unknown, Back }
    public enum KeyEventActions { Down, Up, Multiple }
    public sealed class KeyEvent
    {
        public Keycode KeyCode { get; set; }
        public KeyEventActions Action { get; set; }
        public int RepeatCount { get; set; }
    }
}
namespace Android.Window
{
    public interface IOnBackInvokedCallback { void OnBackInvoked(); }
    public interface IOnBackInvokedDispatcher
    {
        const int PriorityDefault = 0;
        void RegisterOnBackInvokedCallback(int priority, IOnBackInvokedCallback callback);
        void UnregisterOnBackInvokedCallback(IOnBackInvokedCallback callback);
    }
    internal sealed class BackDispatcher : IOnBackInvokedDispatcher
    {
        public void RegisterOnBackInvokedCallback(int priority, IOnBackInvokedCallback callback) { }
        public void UnregisterOnBackInvokedCallback(IOnBackInvokedCallback callback) { }
    }
}
namespace Android.OS { public sealed class Bundle { } }
namespace Android.Content.PM
{
    public enum Permission { Granted, Denied }
    // Minimal manifest flags used by the linked MxuiActivity source. Test-only;
    // production builds continue to use the Android SDK enum.
    [Flags]
    public enum ConfigChanges
    {
        Locale = 0x0004,
        Orientation = 0x0080,
        ScreenLayout = 0x0100,
        UiMode = 0x0200,
        ScreenSize = 0x0400,
        SmallestScreenSize = 0x0800,
        Density = 0x1000,
        LayoutDirection = 0x2000
    }
}
namespace MicroSugar.Mxui.Android
{
    public sealed class AndroidWindow(global::Android.App.Activity activity)
    {
        public global::Android.App.Activity Activity { get; } = activity;
        internal Action? ActivityClosed { get; set; }
    }
    internal static class FileDialogActivityResults
    {
        internal static Func<int,bool>? Handler;
        internal static bool OnActivityResult(global::Android.App.Activity owner, int code, global::Android.App.Result result, global::Android.Content.Intent? data) => Handler?.Invoke(code) ?? false;
    }
    internal static class AndroidNativeMenu { internal static bool Populate(global::Android.Views.IMenu menu)=>true;internal static bool OnItemSelected(global::Android.Views.IMenuItem item)=>false; }
    internal static class AndroidTrayNotifications
    {
        internal static void OnActivityIntent(global::Android.Content.Intent? intent) { }
        internal static Func<int,bool>? Handler;
        internal static bool OnRequestPermissionsResult(int code) => Handler?.Invoke(code) ?? false;
    }
}
