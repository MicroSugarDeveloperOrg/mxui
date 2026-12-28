using System.Runtime.CompilerServices;
#if !MXUI_TEST_VIEW_LIFETIME
#if IOS
using CoreFoundation;
using Foundation;
using UIKit;

UIApplication.Main(args, null, typeof(AppleRenderTestDelegate));

[Register(nameof(AppleRenderTestDelegate))]
public sealed class AppleRenderTestDelegate : UIApplicationDelegate
{
}

[Register(nameof(AppleRenderTestScene))]
[Preserve(AllMembers = true)]
public sealed class AppleRenderTestScene : UIWindowSceneDelegate
{
    public override void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        DispatchQueue.MainQueue.DispatchAsync(() => Environment.Exit(new AppleRenderTestRunner().Run()));
    }
}
#else
using AppKit;

NSApplication.Init();
NSApplication.SharedApplication.FinishLaunching();
return new AppleRenderTestRunner().Run();
#endif

#endif
internal sealed partial class AppleRenderTestRunner
{
    private int passed;
    private int failures;

    internal int Run()
    {
        RunTests();
        Console.WriteLine($"Apple render tests: {passed} passed, {failures} failed");
        return failures == 0 ? 0 : 1;
    }

    private void Check(Action test, [CallerArgumentExpression(nameof(test))] string name = "")
    {
        try
        {
            test();
            passed++;
            Console.WriteLine($"PASS {name}");
        }
        catch (Exception error)
        {
            failures++;
            Console.Error.WriteLine($"FAIL {name}: {error}");
        }
    }
}
