// Test-only UIKit / notification doubles: validates managed wiring, not UIKit dispatch.
namespace Foundation
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class ExportAttribute(string selector) : Attribute
    {
        public string Selector { get; } = selector;
    }
    public sealed class NSDictionary { }
    public class NSObject : IDisposable { public void Dispose() { } }
    public sealed class NSNotification { }
    public sealed class NSNotificationCenter
    {
        public static NSNotificationCenter DefaultCenter {get;} = new();
        internal readonly Dictionary<NSObject,(string Name,Action<NSNotification> Callback)> Observers = new();
        public NSObject AddObserver(string name, Action<NSNotification> callback)
        { var token = new NSObject(); Observers.Add(token,(name,callback)); return token; }
        public void RemoveObserver(NSObject observer) => Observers.Remove(observer);
        internal void Post(string name)
        { foreach (var entry in Observers.Values.ToArray()) if(entry.Name==name)entry.Callback(new()); }
    }
}
namespace UIKit
{
    public class UIScene { }
    public sealed class UIWindowScene : UIScene { }
    public sealed class UISceneSession { }
    public sealed class UISceneConnectionOptions { }
    public class UIWindowSceneDelegate
    {
        protected UIWindowSceneDelegate() { }
        protected UIWindowSceneDelegate(ObjCRuntime.NativeHandle handle) { }
        public virtual UIWindow? Window { get; set; }
        public virtual void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions options) { }
        public virtual void DidDisconnect(UIScene scene) { }
    }
    public sealed class UIWindow
    {
        public UIWindowScene? WindowScene { get; set; }
        public int Presentations { get; private set; }
        public void MakeKeyAndVisible() => Presentations++;
    }
    public interface IUIMenuBuilder { }
    public sealed class UIApplication
    {
        public const string DidEnterBackgroundNotification = "background";
        public const string WillEnterForegroundNotification = "foreground";
    }
    public class UIApplicationDelegate : IDisposable
    {
        internal int NativeBackground, NativeForeground;
        public virtual UIWindow? Window {get;set;}
        public virtual void DidEnterBackground(UIApplication application) => NativeBackground++;
        public virtual void WillEnterForeground(UIApplication application) => NativeForeground++;
        public virtual void WillTerminate(UIApplication application) =>
            throw new NotSupportedException("The optional UIKit delegate callback has no base implementation.");
        protected virtual void Dispose(bool disposing) { }
        public void Dispose() => Dispose(true);
    }
}
namespace MicroSugar.Mxui.iOS
{
    internal static class iOSNativeMenu
    {
        internal static void Build(UIKit.IUIMenuBuilder builder) { }
    }

    internal static class IOSTrayNotifications
    {
        internal static Action? Background, Foreground;
        internal static void OnApplicationDidEnterBackground() => Background?.Invoke();
        internal static void OnApplicationWillEnterForeground() => Foreground?.Invoke();
    }
}

namespace ObjCRuntime { public readonly struct NativeHandle { } }
