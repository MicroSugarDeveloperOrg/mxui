using MicroSugar.Mxui.Android;
using Android.App;
using Android.Content.Res;

namespace MicroSugar.Mxui.ContractTests;

[TestClass,DoNotParallelize]
public class AndroidSystemThemeTests
{
    [TestInitialize]
    public void Reset(){Application.Context=new();AndroidContext.CurrentActivity=null;}
    [TestMethod]
    public void ApplicationCallbackFollowsSystemWithoutActivityForwardingAndDeduplicatesLegacySignals()
    {
        var app=Application.Context;var provider=new SystemThemeProvider();var observed=new List<SystemTheme>();provider.Changed+=(_,args)=>observed.Add(args.NewTheme);
        provider.StartWatching();provider.StartWatching();Assert.AreEqual(1,app.Registrations);Assert.AreEqual(SystemTheme.Light,provider.GetCurrentTheme());
        try
        {
            app.Dispatch(UiMode.NightYes);Assert.AreEqual(SystemTheme.Dark,provider.GetCurrentTheme());CollectionAssert.AreEqual(new[]{SystemTheme.Dark},observed.ToArray());
            AndroidThemeNotifications.OnConfigurationChanged(app.Resources.Configuration);app.Dispatch(UiMode.NightYes);Assert.AreEqual(1,observed.Count);
            app.Dispatch(UiMode.NightNo);CollectionAssert.AreEqual(new[]{SystemTheme.Dark,SystemTheme.Light},observed.ToArray());
        }
        finally{provider.StopWatching();}
        Assert.AreEqual(1,app.Unregistrations);Assert.AreEqual(0,app.Callbacks.Count);provider.StopWatching();Assert.AreEqual(1,app.Unregistrations);
    }
    [TestMethod]
    public void StoppedAndPreviousGenerationCallbacksCannotNotifyAfterRestart()
    {
        var app=Application.Context;var provider=new SystemThemeProvider();var changes=0;provider.Changed+=(_,_)=>changes++;
        provider.StartWatching();var old=app.Callbacks.Single();provider.StopWatching();Assert.IsTrue(((Java.Lang.Object)old).IsDisposed);
        provider.StartWatching();try{app.Resources.Configuration.UiMode=UiMode.NightYes;old.OnConfigurationChanged(app.Resources.Configuration);Assert.AreEqual(0,changes);app.Dispatch(UiMode.NightYes);Assert.AreEqual(1,changes);}finally{provider.StopWatching();}
    }
    [TestMethod]
    public void FailedRegistrationCanRetryWithoutLeakingSubscription()
    {
        var app=Application.Context;var provider=new SystemThemeProvider();app.FailRegister=true;Assert.ThrowsExactly<InvalidOperationException>(provider.StartWatching);Assert.AreEqual(0,app.Callbacks.Count);
        app.FailRegister=false;provider.StartWatching();try{Assert.AreEqual(1,app.Callbacks.Count);Assert.AreEqual(2,app.Registrations);}finally{provider.StopWatching();}Assert.AreEqual(0,app.Callbacks.Count);
    }
    [TestMethod]
    public void SynchronousRegistrationNotificationCanStopWatchingWithoutLeakingNativeCallback()
    {
        var app=Application.Context;var provider=new SystemThemeProvider();provider.Changed+=(_,_)=>provider.StopWatching();app.Registered=()=>app.Dispatch(UiMode.NightYes);
        provider.StartWatching();Assert.AreEqual(0,app.Callbacks.Count);Assert.AreEqual(1,app.Unregistrations);
    }
}
