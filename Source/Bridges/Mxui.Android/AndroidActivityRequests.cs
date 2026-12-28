using Android.App;
using Android.Content;
using Android.Content.PM;
namespace MicroSugar.Mxui.Android;

/// <summary>Owned copy of an Activity result. Dispose after consuming its Intent; the callback's borrowed Intent is untouched.</summary>
public sealed class AndroidActivityResult : IDisposable
{
    public Result Result {get;}public Intent? Data {get;}
    internal AndroidActivityResult(Result result,Intent? data) { Result=result;Data=data is null?null:new Intent(data); }
    public void Dispose()=>Data?.Dispose();
}
/// <summary>Framework-owned Activity/permission requests, automatically forwarded by MxuiActivity.
/// Custom Activity bases forward results and destruction through these same three entry points.
/// Cancelled launched slots remain reserved until the late result or owner destruction, preventing result reuse.</summary>
public static class AndroidActivityRequests
{
    private const int First=0x5200,Capacity=256;
    private static readonly object Gate=new();private static readonly Dictionary<int,Request> Pending=new();private static int _sequence;
    private sealed class Request(Activity owner)
    {
        internal readonly WeakReference<Activity> Owner=new(owner);
        internal readonly TaskCompletionSource<AndroidActivityResult> Result=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<bool> Permissions=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal string[]? Names;internal CancellationTokenRegistration Cancellation;
        internal bool IsCompleted=>Names is null?Result.Task.IsCompleted:Permissions.Task.IsCompleted;
        internal void Cancel(CancellationToken token) { if(Names is null)Result.TrySetCanceled(token);else Permissions.TrySetCanceled(token); }
        internal void Fail(Exception error) { if(Names is null)Result.TrySetException(error);else Permissions.TrySetException(error); }
    }
    private static int Register(Request request,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();int code=0;Request[] stale;
        lock(Gate)
        {
            var abandoned=Pending.Where(p=>!p.Value.Owner.TryGetTarget(out _)).ToArray();stale=abandoned.Select(p=>p.Value).ToArray();foreach(var old in abandoned)Pending.Remove(old.Key);
            for(var i=0;i<Capacity;i++) { var candidate=First+(++_sequence&(Capacity-1));if(Pending.ContainsKey(candidate))continue;Pending.Add(candidate,request);code=candidate;break; }
        }
        foreach(var abandoned in stale) { abandoned.Cancellation.Dispose();abandoned.Cancel(new CancellationToken(true)); }
        if(code==0)throw new InvalidOperationException("All framework Activity request slots are in use; wait for outstanding results.");
        request.Cancellation=token.Register(()=>request.Cancel(token));return code;
    }
    private static void Launch(Activity owner,Request request,int code,Action action)
    {
        try
        {
            owner.RunOnUiThread(()=>
            {
                if(request.IsCompleted) { Remove(request,code);return; }
                try { action(); }catch(Exception error) { Remove(request,code);request.Fail(error); }
            });
        }
        catch(Exception error) { Remove(request,code);request.Fail(error); }
    }
    private static void Remove(Request request,int code)
    { lock(Gate) { if(Pending.TryGetValue(code,out var found)&&ReferenceEquals(found,request))Pending.Remove(code); }request.Cancellation.Dispose(); }
    public static Task<AndroidActivityResult> StartForResultAsync(Activity owner,Intent intent,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(owner);ArgumentNullException.ThrowIfNull(intent);
        var request=new Request(owner);var code=Register(request,cancellationToken);
#pragma warning disable CS0618 // Static Activity routing deliberately supports hosts without AndroidX.
        Launch(owner,request,code,()=>owner.StartActivityForResult(intent,code));
#pragma warning restore CS0618
        return request.Result.Task;
    }
    public static Task<bool> RequestPermissionsAsync(Activity owner,IReadOnlyList<string> permissions,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(owner);ArgumentNullException.ThrowIfNull(permissions);
        if(permissions.Count==0 || permissions.Any(string.IsNullOrWhiteSpace))throw new ArgumentException("Explicit nonempty permissions are required.",nameof(permissions));
        var request=new Request(owner){Names=permissions.Distinct(StringComparer.Ordinal).ToArray()};var code=Register(request,cancellationToken);
        Launch(owner,request,code,()=>owner.RequestPermissions(request.Names,code));return request.Permissions.Task;
    }
    public static bool OnActivityResult(Activity owner,int requestCode,Result resultCode,Intent? data)
    {
        Request? request;
        lock(Gate) { if(!Pending.TryGetValue(requestCode,out request)||request.Names is not null||!request.Owner.TryGetTarget(out var target)||!ReferenceEquals(owner,target))return false;Pending.Remove(requestCode); }
        request.Cancellation.Dispose();try { var result=new AndroidActivityResult(resultCode,data);if(!request.Result.TrySetResult(result))result.Dispose(); }catch(Exception error) { request.Fail(error); }return true;
    }
    public static bool OnRequestPermissionsResult(Activity owner,int requestCode,string[]? permissions,Permission[]? grantResults)
    {
        Request? request;
        lock(Gate) { if(!Pending.TryGetValue(requestCode,out request)||request.Names is null||!request.Owner.TryGetTarget(out var target)||!ReferenceEquals(owner,target))return false;Pending.Remove(requestCode); }
        request.Cancellation.Dispose();
        var granted=request.Names.All(name=>permissions is not null && grantResults is not null && Array.IndexOf(permissions,name) is var index && index>=0 && index<grantResults.Length && grantResults[index]==Permission.Granted);
        request.Permissions.TrySetResult(granted);return true;
    }
    public static void OnActivityDestroyed(Activity owner)
    {
        Request[] requests;
        lock(Gate) { var entries=Pending.Where(p=>!p.Value.Owner.TryGetTarget(out var target)||ReferenceEquals(owner,target)).ToArray();requests=entries.Select(p=>p.Value).ToArray();foreach(var entry in entries)Pending.Remove(entry.Key); }
        foreach(var request in requests) { request.Cancellation.Dispose();request.Cancel(new CancellationToken(true)); }
    }
}
