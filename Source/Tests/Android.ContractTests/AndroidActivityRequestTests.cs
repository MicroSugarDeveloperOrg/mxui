using Android.App;
using Android.Content;
using Android.Content.PM;
using MicroSugar.Mxui.Android;
namespace MicroSugar.Mxui.ContractTests;
[TestClass,DoNotParallelize]
public sealed class AndroidActivityRequestTests
{
    private readonly Activity _owner=new();
    [TestCleanup]public void Cleanup()=>AndroidActivityRequests.OnActivityDestroyed(_owner);
    [TestMethod]public async Task ResultCopiesBorrowedIntentAndIsOwnerScoped()
    {
        using var input=new Intent();var pending=AndroidActivityRequests.StartForResultAsync(_owner,input);var code=_owner.LastRequestCode;
        Assert.IsFalse(AndroidActivityRequests.OnActivityResult(new Activity(),code,Result.Ok,input));Assert.IsFalse(pending.IsCompleted);
        Assert.IsTrue(AndroidActivityRequests.OnActivityResult(_owner,code,Result.Ok,input));using var result=await pending;
        Assert.AreEqual(Result.Ok,result.Result);Assert.IsNotNull(result.Data);Assert.AreNotSame(input,result.Data);Assert.IsFalse(input.Disposed);
        Assert.IsFalse(AndroidActivityRequests.OnActivityResult(_owner,code,Result.Ok,input));
    }
    [TestMethod]public async Task MxuiActivityAutomaticallyRoutesResultsAndDestruction()
    {
        var host=new Host();using var input=new Intent();var pending=AndroidActivityRequests.StartForResultAsync(host,input);host.Result(host.LastRequestCode,input);
        using var result=await pending;Assert.AreEqual(1,host.NativeResults);
        var waiting=AndroidActivityRequests.StartForResultAsync(host,input);host.Destroy();await Assert.ThrowsExactlyAsync<TaskCanceledException>(()=>waiting);
    }
    [TestMethod]public async Task CancelledRequestKeepsItsSlotUntilTheLateResult()
    {
        using var input=new Intent();using var cancellation=new CancellationTokenSource();var first=AndroidActivityRequests.StartForResultAsync(_owner,input,cancellation.Token);var code=_owner.LastRequestCode;cancellation.Cancel();
        await Assert.ThrowsExactlyAsync<TaskCanceledException>(()=>first);
        var next=AndroidActivityRequests.StartForResultAsync(_owner,input);Assert.AreNotEqual(code,_owner.LastRequestCode);
        Assert.IsTrue(AndroidActivityRequests.OnActivityResult(_owner,code,Result.Ok,input));Assert.IsFalse(next.IsCompleted);
        AndroidActivityRequests.OnActivityResult(_owner,_owner.LastRequestCode,Result.Canceled,null);using var result=await next;Assert.IsNull(result.Data);
    }
    [TestMethod]public async Task CancelledUnansweredRequestsCannotOverwriteAnOlderSlot()
    {
        using var input=new Intent();var slots=new HashSet<int>();
        for(var i=0;i<256;i++) { using var cancellation=new CancellationTokenSource();var pending=AndroidActivityRequests.StartForResultAsync(_owner,input,cancellation.Token);Assert.IsTrue(slots.Add(_owner.LastRequestCode));cancellation.Cancel();await Assert.ThrowsExactlyAsync<TaskCanceledException>(()=>pending); }
        Assert.ThrowsExactly<InvalidOperationException>(()=>AndroidActivityRequests.StartForResultAsync(_owner,input));
        AndroidActivityRequests.OnActivityDestroyed(_owner);var next=AndroidActivityRequests.StartForResultAsync(_owner,input);
        AndroidActivityRequests.OnActivityResult(_owner,_owner.LastRequestCode,Result.Canceled,null);using var result=await next;
    }
    [TestMethod]public async Task PermissionsRequireEveryRequestedNameAndPreserveOtherCallbacks()
    {
        var pending=AndroidActivityRequests.RequestPermissionsAsync(_owner,new[]{"audio","audio","camera"});var code=_owner.LastRequestCode;
        CollectionAssert.AreEqual(new[]{"audio","camera"},_owner.LastPermissionNames);
        Assert.IsFalse(AndroidActivityRequests.OnActivityResult(_owner,code,Result.Ok,null));
        Assert.IsTrue(AndroidActivityRequests.OnRequestPermissionsResult(_owner,code,new[]{"audio"},new[]{Permission.Granted}));Assert.IsFalse(await pending);
        pending=AndroidActivityRequests.RequestPermissionsAsync(_owner,new[]{"audio","camera"});
        AndroidActivityRequests.OnRequestPermissionsResult(_owner,_owner.LastRequestCode,new[]{"camera","audio"},new[]{Permission.Granted,Permission.Granted});Assert.IsTrue(await pending);
        Assert.IsFalse(AndroidActivityRequests.OnRequestPermissionsResult(_owner,42,[],[]));
    }
    [TestMethod]public async Task FailedLaunchReturnsAnErrorAndFreesItsUnlaunchedSlot()
    {
        _owner.Launch=()=>throw new InvalidOperationException("native launch failed");using var input=new Intent();
        for(var i=0;i<300;i++)await Assert.ThrowsExactlyAsync<InvalidOperationException>(()=>AndroidActivityRequests.StartForResultAsync(_owner,input));
    }
    [TestMethod]public async Task DestroyingAnotherOwnerDoesNotCancelThisOwnersRequest()
    {
        using var input=new Intent();var pending=AndroidActivityRequests.StartForResultAsync(_owner,input);
        AndroidActivityRequests.OnActivityDestroyed(new Activity());Assert.IsFalse(pending.IsCompleted);
        AndroidActivityRequests.OnActivityDestroyed(_owner);await Assert.ThrowsExactlyAsync<TaskCanceledException>(()=>pending);
    }
    [TestMethod]public async Task RequestDispatchHasABoundedDirectedBudget()
    {
        using var input=new Intent();var start=GC.GetAllocatedBytesForCurrentThread();var clock=System.Diagnostics.Stopwatch.StartNew();
        for(var i=0;i<10000;i++) { var pending=AndroidActivityRequests.StartForResultAsync(_owner,input);AndroidActivityRequests.OnActivityResult(_owner,_owner.LastRequestCode,Result.Canceled,null);using var result=await pending; }
        clock.Stop();var bytes=GC.GetAllocatedBytesForCurrentThread()-start;Console.WriteLine($"10,000 native result routing cycles: {clock.Elapsed.TotalMilliseconds:F2}ms, {bytes}B; budget 3s / 32MiB. Native double only, not JNI latency.");
        Assert.IsLessThan(3000d,clock.Elapsed.TotalMilliseconds);Assert.IsLessThan(32L*1024*1024,bytes);
    }
    private sealed class Host : MxuiActivity
    { internal void Result(int code,Intent data)=>OnActivityResult(code,global::Android.App.Result.Ok,data);internal void Destroy()=>OnDestroy(); }
}
