using System.Net;
using System.Net.Http;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.Imaging;

/// <summary>Source readers return owned streams, except ImageSource.Stream, which always remains borrowed.</summary>
public interface IImageAssetReader { Task<Stream> OpenAsync(string asset,CancellationToken cancellationToken); }
public sealed class ImagePipelineOptions
{
    public long MaximumEncodedBytes { get; set; }=33554432;
    public long MaximumCacheBytes { get; set; }=134217728;
    public int MaximumConcurrentLoads { get; set; }=4;
    public int RetryCount { get; set; }=1;
    public TimeSpan Timeout { get; set; }=TimeSpan.FromSeconds(30);
    public TimeSpan CacheLifetime { get; set; }=TimeSpan.FromMinutes(5);
    public ImageDecodeLimits DecodeLimits { get; set; }=new();
    /// <summary>Null reads the assets packaged with the application, as the native image control does.</summary>
    public IImageAssetReader? Assets { get; set; }
    public IEncodedImageCache? EncodedCache { get; set; }
    /// <summary>Null uses the image codec of the system.</summary>
    public IImageSequenceDecoder? Decoder { get; set; }
    /// <summary>Borrowed; caller retains ownership. When omitted an application-owned client is created lazily.</summary>
    public HttpClient? HttpClient { get; set; }
    internal ImagePipelineOptions Copy()
    {
        if(MaximumEncodedBytes<1||MaximumCacheBytes<0||MaximumConcurrentLoads<1||RetryCount<0||RetryCount>5||Timeout<=TimeSpan.Zero||Timeout.TotalMilliseconds>int.MaxValue||CacheLifetime<TimeSpan.Zero||CacheLifetime.TotalDays>365||DecodeLimits is null)throw new ArgumentOutOfRangeException(nameof(ImagePipelineOptions));
        return (ImagePipelineOptions)MemberwiseClone();
    }
}
/// <summary>Application-scoped async loading, bounded LRU, subscriber cancellation and in-flight deduplication.
/// GPU representations remain exclusively owned by each drawing backend.</summary>
public sealed partial class ImagePipeline : ISizedDrawingImageSourceLoader,IAsyncOnlyDrawingImageSourceLoader,IDisposable
{
    private sealed class Cached(ImageSequence image,DateTime expires){public ImageSequence Image=image;public DateTime Expires=expires;}
    private sealed class Pending { public readonly CancellationTokenSource Cancellation=new();public readonly TaskCompletionSource<ImageSequence> Completion=new(TaskCreationOptions.RunContinuationsAsynchronously);public readonly List<IProgress<ImageLoadProgress>> Progress=new();public int Users;public long CacheEpoch; }
    private readonly ImagePipelineOptions _options;private readonly object _gate=new();private readonly SemaphoreSlim _slots;
    private readonly Dictionary<ImageRequest,Pending> _pending=new();
    private readonly Dictionary<ImageRequest,LinkedListNode<KeyValuePair<ImageRequest,Cached>>> _cache=new();
    private readonly LinkedList<KeyValuePair<ImageRequest,Cached>> _lru=new();private long _bytes,_cacheEpoch;private bool _disposed;
    private HttpClient? _http;private readonly CancellationTokenSource _shutdown=new();
    private readonly IMxuiApplication? _application;
    public ImagePipeline(ImagePipelineOptions? options=null):this(options,null){}
    internal ImagePipeline(ImagePipelineOptions? options,IMxuiApplication? application){_application=application;_options=(options??new()).Copy();_options.Decoder??=new PlatformSequenceDecoder(CurrentApplication);_slots=new(_options.MaximumConcurrentLoads);_http=_options.HttpClient;}
    private IMxuiApplication? CurrentApplication()=>_application??(MxuiApplication.IsInitialized?MxuiApplication.SharedApplication:null);
    private PlatformImageCodec? Platform=>PlatformImaging.For(CurrentApplication())?.Decoder.Codec;
    public long CachedBytes { get {lock(_gate)return _bytes;} }
    public int CachedCount { get {lock(_gate)return _cache.Count;} }
    public Task<ImageSequence> LoadAsync(ImageRequest request,CancellationToken cancellationToken=default)=>LoadAsync(request,null,cancellationToken);
    public async Task<ImageSequence> LoadAsync(ImageRequest request,IProgress<ImageLoadProgress>? progress,CancellationToken cancellationToken=default)
    {
        if(request is null)throw new ArgumentNullException(nameof(request));cancellationToken.ThrowIfCancellationRequested();
        // A borrowed, one-shot stream cannot participate in shared requests or cache keys.
        if(request.Source.Stream is not null){lock(_gate)Check();return await ReadDecode(request,cancellationToken,progress:progress).ConfigureAwait(false);}
        Pending pending=null!;var start=false;ImageSequence? hit=null;
        lock(_gate)
        {
            Check();if(request.UseCache&&_cache.TryGetValue(request,out var cached))
            {
                if(cached.Value.Value.Expires>DateTime.UtcNow){_lru.Remove(cached);_lru.AddFirst(cached);hit=cached.Value.Value.Image;}
                else Remove(cached);
            }
            if(hit is null){if(!_pending.TryGetValue(request,out pending!)){pending=new(){CacheEpoch=_cacheEpoch};_pending.Add(request,pending);start=true;}pending.Users++;if(progress is not null)pending.Progress.Add(progress);}
        }
        if(hit is not null){Report(progress,new(ImageLoadStage.Completed,0,fromCache:true));return hit;}
        if(start)_=Complete(request,pending);
        try
        {
            var cancelled=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using(cancellationToken.Register(()=>cancelled.TrySetResult(true)))
            {if(await Task.WhenAny(pending.Completion.Task,cancelled.Task).ConfigureAwait(false)!=pending.Completion.Task)throw new OperationCanceledException(cancellationToken);return await pending.Completion.Task.ConfigureAwait(false);}
        }
        finally
        {
            var cancel=false;lock(_gate){if(progress is not null)pending.Progress.Remove(progress);pending.Users--;if(pending.Users==0&&!pending.Completion.Task.IsCompleted&&_pending.TryGetValue(request,out var active)&&ReferenceEquals(active,pending)){_pending.Remove(request);cancel=true;}}
            if(cancel)SafeCancel(pending.Cancellation);
        }
    }
    private async Task Complete(ImageRequest request,Pending pending)
    {
        try
        {
            var lifetime=_options.CacheLifetime;
            var result=await ReadDecode(request,pending.Cancellation.Token,value=>lifetime=value,new PendingProgress(this,pending)).ConfigureAwait(false);
            lock(_gate)
            {
                if(!_disposed&&_pending.TryGetValue(request,out var current)&&ReferenceEquals(current,pending)&&!pending.Cancellation.IsCancellationRequested)
                {
                    if(request.UseCache&&pending.CacheEpoch==_cacheEpoch&&Cost(request,result)<=_options.MaximumCacheBytes&&lifetime>TimeSpan.Zero)
                    {
                        var node=_lru.AddFirst(new KeyValuePair<ImageRequest,Cached>(request,new(result,DateTime.UtcNow+lifetime)));_cache.Add(request,node);_bytes+=Cost(request,result);
                        while(_bytes>_options.MaximumCacheBytes)Remove(_lru.Last!);
                    }
                    _pending.Remove(request);
                }
            }
            pending.Completion.TrySetResult(result);
        }
        catch(OperationCanceledException){pending.Completion.TrySetCanceled();}
        catch(Exception error){pending.Completion.TrySetException(error);_ = pending.Completion.Task.Exception;}
        finally {lock(_gate)if(_pending.TryGetValue(request,out var current)&&ReferenceEquals(current,pending))_pending.Remove(request);pending.Cancellation.Dispose();}
    }
    private async Task<ImageSequence> ReadDecode(ImageRequest request,CancellationToken token,Action<TimeSpan>? setLifetime=null,IProgress<ImageLoadProgress>? progress=null)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token,_shutdown.Token);timeout.CancelAfter(_options.Timeout);var ct=timeout.Token;
        await _slots.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var encoded=await Task.Run(()=>ReadSource(request,ct,setLifetime,progress),ct).ConfigureAwait(false);
            if(encoded.LongLength>_options.MaximumEncodedBytes)throw new InvalidDataException("Encoded image exceeds budget.");
            Report(progress,new(ImageLoadStage.Decoding,encoded.Length,encoded.Length));
            ImageSequence result;
            try{result=_options.Decoder is IAsyncImageSequenceDecoder asynchronous?await asynchronous.DecodeAsync(encoded,request,_options.DecodeLimits,ct).ConfigureAwait(false):await Task.Run(()=>_options.Decoder!.Decode(encoded,request,_options.DecodeLimits,ct),ct).ConfigureAwait(false);}
            catch(Exception error)when(error is not OperationCanceledException)
            {
                if(request.UseCache&&_options.EncodedCache is { } cache&&Uri.TryCreate(request.Source.Path,UriKind.Absolute,out var uri)&&uri.Scheme is "http" or "https")
                {try{await cache.RemoveAsync(ImageCacheIdentity.ForEncoded(request),ct).ConfigureAwait(false);}catch(Exception cacheError){CacheFailed(cacheError);}}
                throw;
            }
            ct.ThrowIfCancellationRequested();Report(progress,new(ImageLoadStage.Completed,encoded.Length,encoded.Length));return result;
        }
        finally{_slots.Release();}
    }
    private async Task<byte[]> ReadSource(ImageRequest request,CancellationToken token,Action<TimeSpan>? setLifetime,IProgress<ImageLoadProgress>? progress)
    {
        var source=request.Source;
        if(source.ByteLength is { } length&&length>_options.MaximumEncodedBytes)throw new InvalidDataException("Encoded image exceeds budget.");
        if(source.Bytes is { } bytes)return bytes;
        if(source.Stream is { } borrowed)return await ReadBounded(borrowed,token,progress).ConfigureAwait(false);
        if(source.Asset is { } asset)
        {
            if(asset.Split('/').Any(p=>p.Length==0||p=="."||p=="..")||asset.Contains('\\')||asset.Contains(':'))throw new ArgumentException("Asset must be a relative link path.");
            using var stream=await (_options.Assets is { } assets?assets.OpenAsync(asset,token):Platform?.OpenAsync(source,token)??throw new NotSupportedException("Set ImagePipelineOptions.Assets to read assets without a platform.")).ConfigureAwait(false);return await ReadBounded(stream,token,progress).ConfigureAwait(false);
        }
        if(Uri.TryCreate(source.Path,UriKind.Absolute,out var uri)&&uri.Scheme is "http" or "https")
        {
            return await ReadHttp(request,uri,token,setLifetime,progress).ConfigureAwait(false);
        }
        if(source.Path is null)throw new ArgumentException("Image source has no content.");
        using(var file=Platform is { } platform?await platform.OpenAsync(source,token).ConfigureAwait(false):File.OpenRead(source.Path))return await ReadBounded(file,token,progress).ConfigureAwait(false);
    }
    private async Task<byte[]> ReadBounded(Stream stream,CancellationToken token,IProgress<ImageLoadProgress>? progress=null,long? total=null)
    {
        using var output=new MemoryStream();var buffer=new byte[16384];int count;var watch=System.Diagnostics.Stopwatch.StartNew();
        while((count=await stream.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))!=0){if(output.Length+count>_options.MaximumEncodedBytes)throw new InvalidDataException("Encoded image exceeds budget.");output.Write(buffer,0,count);if(watch.ElapsedMilliseconds>=100){Report(progress,new(ImageLoadStage.Reading,output.Length,total));watch.Restart();}}Report(progress,new(ImageLoadStage.Reading,output.Length,total));return output.ToArray();
    }
    private static void Report(IProgress<ImageLoadProgress>? progress,ImageLoadProgress value){try{progress?.Report(value);}catch{ /* A consumer observer cannot corrupt the load or other subscribers. */ }}
    private sealed class PendingProgress(ImagePipeline owner,Pending pending):IProgress<ImageLoadProgress>
    {public void Report(ImageLoadProgress value){IProgress<ImageLoadProgress>[] observers;lock(owner._gate)observers=pending.Progress.ToArray();foreach(var observer in observers)ImagePipeline.Report(observer,value);}}
    private static long Cost(ImageRequest request,ImageSequence image)=>checked(image.ByteSize+(request.Source.ByteLength??0));
    private void Check(){if(_disposed)throw new ObjectDisposedException(nameof(ImagePipeline));}
    private void Remove(LinkedListNode<KeyValuePair<ImageRequest,Cached>> node){_bytes-=Cost(node.Value.Key,node.Value.Value.Image);_cache.Remove(node.Value.Key);_lru.Remove(node);}
    private static void SafeCancel(CancellationTokenSource source){try{source.Cancel();}catch(ObjectDisposedException){}catch(AggregateException){}}
    public void Clear(){lock(_gate){Check();_cacheEpoch++;_cache.Clear();_lru.Clear();_bytes=0;}}
    public void Dispose(){Pending[] pending;HttpClient? owned;lock(_gate){if(_disposed)return;_disposed=true;pending=_pending.Values.ToArray();_pending.Clear();_cache.Clear();_lru.Clear();_bytes=0;owned=_options.HttpClient is null?_http:null;}_http=null;foreach(var item in pending)SafeCancel(item.Cancellation);SafeCancel(_shutdown);owned?.Dispose();EncodedCacheFailed=null;}
    public DrawingImage Load(ImageSource source)=>throw new NotSupportedException("ImagePipeline is async-only. Enable LoadAsynchronously.");
    public DrawingImage Load(ImageSource source,int maxPixelWidth,int maxPixelHeight)=>Load(source);
    public async Task<DrawingImage> LoadAsync(ImageSource source,CancellationToken cancellationToken=default)=>(await LoadAsync(new ImageRequest(source,animate:false),cancellationToken).ConfigureAwait(false)).Frames[0].Pixels;
    public async Task<DrawingImage> LoadAsync(ImageSource source,int maxPixelWidth,int maxPixelHeight,CancellationToken cancellationToken=default)=>(await LoadAsync(new ImageRequest(source,maxPixelWidth,maxPixelHeight,false),cancellationToken).ConfigureAwait(false)).Frames[0].Pixels;
}
