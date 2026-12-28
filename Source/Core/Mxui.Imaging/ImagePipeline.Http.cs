using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
namespace MicroSugar.Mxui.Imaging;
public sealed partial class ImagePipeline
{
    /// <summary>Cache failures are reported without failing an otherwise valid image request; callbacks run on the loading thread.</summary>
    public event EventHandler<Exception>? EncodedCacheFailed;
    private void CacheFailed(Exception error){foreach(EventHandler<Exception> handler in EncodedCacheFailed?.GetInvocationList()??Array.Empty<Delegate>())try{handler(this,error);}catch{}}
    private async Task<byte[]> ReadHttp(ImageRequest request,Uri uri,CancellationToken token,Action<TimeSpan>? setLifetime,IProgress<ImageLoadProgress>? progress)
    {
        HttpClient client;lock(_gate){Check();client=_http??=new HttpClient();}
        CacheControlHeaderValue? requestPolicy=null;if(request.Headers.TryGetValue("Cache-Control",out var cacheControl))CacheControlHeaderValue.TryParse(cacheControl,out requestPolicy);
        var forceRevalidate=requestPolicy?.NoCache==true||requestPolicy?.MaxAge==TimeSpan.Zero||(request.Headers.TryGetValue("Pragma",out var pragma)&&pragma.IndexOf("no-cache",StringComparison.OrdinalIgnoreCase)>=0);
        var cache=request.UseCache&&requestPolicy?.NoStore!=true?_options.EncodedCache:null;var key=ImageCacheIdentity.ForEncoded(request);EncodedImageCacheEntry? previous=null;
        if(cache is not null)
        {
            try{previous=await cache.ReadAsync(key,token).ConfigureAwait(false);if(previous?.Length>_options.MaximumEncodedBytes)previous=null;}
            catch(OperationCanceledException){throw;}catch(Exception error){CacheFailed(error);}
            if(previous is not null&&!forceRevalidate&&!previous.MustRevalidate&&previous.Expires>DateTimeOffset.UtcNow)
            {
                var remaining=previous.Expires-DateTimeOffset.UtcNow;setLifetime?.Invoke(remaining<_options.CacheLifetime?remaining:_options.CacheLifetime);Report(progress,new(ImageLoadStage.Reading,previous.Length,previous.Length,true));return previous.CopyBytes();
            }
        }
        for(var attempt=0;;attempt++)
        {
            using var message=new HttpRequestMessage(HttpMethod.Get,uri);
            foreach(var header in request.Headers)if(!message.Headers.TryAddWithoutValidation(header.Key,header.Value))throw new ArgumentException("Unsupported image request header.");
            if(previous?.EntityTag is { } etag&&!message.Headers.Contains("If-None-Match"))message.Headers.TryAddWithoutValidation("If-None-Match",etag);
            if(previous?.LastModified is { } modified&&!message.Headers.Contains("If-Modified-Since"))message.Headers.IfModifiedSince=modified;
            HttpResponseMessage response;
            try{response=await client.SendAsync(message,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);}
            catch(HttpRequestException)when(attempt<_options.RetryCount){await Task.Delay(TimeSpan.FromMilliseconds(100*(attempt+1)),token).ConfigureAwait(false);continue;}
            using(response)
            {
                if(attempt<_options.RetryCount&&((int)response.StatusCode==429||(int)response.StatusCode>=500)){await Task.Delay(TimeSpan.FromMilliseconds(100*(attempt+1)),token).ConfigureAwait(false);continue;}
                var notModified=response.StatusCode==HttpStatusCode.NotModified&&previous is not null;
                if(!notModified)response.EnsureSuccessStatusCode();
                var policy=response.Headers.CacheControl;
                var forbidden=requestPolicy?.NoStore==true||policy?.NoStore==true||response.Headers.Vary.Contains("*");
                var revalidate=forceRevalidate||(policy?.NoCache??(notModified&&previous!.MustRevalidate));
                var lifetime=policy?.MaxAge??(notModified?previous!.FreshnessLifetime:_options.CacheLifetime);
                if(lifetime<TimeSpan.Zero)lifetime=TimeSpan.Zero;if(lifetime>TimeSpan.FromDays(365))lifetime=TimeSpan.FromDays(365);
                if(policy?.MaxAge is null&&response.Content.Headers.Expires is { } expires)lifetime=expires-(response.Headers.Date??DateTimeOffset.UtcNow);
                if(lifetime<TimeSpan.Zero)lifetime=TimeSpan.Zero;if(lifetime>TimeSpan.FromDays(365))lifetime=TimeSpan.FromDays(365);
                var age=response.Headers.Age??TimeSpan.Zero;var remaining=lifetime-age;if(remaining<TimeSpan.Zero)remaining=TimeSpan.Zero;
                var decodedLifetime=forbidden||revalidate?TimeSpan.Zero:remaining<_options.CacheLifetime?remaining:_options.CacheLifetime;setLifetime?.Invoke(decodedLifetime);
                byte[] bytes;
                if(notModified){bytes=previous!.CopyBytes();Report(progress,new(ImageLoadStage.Reading,bytes.Length,bytes.Length,true));}
                else
                {
                    if(response.Content.Headers.ContentLength>_options.MaximumEncodedBytes)throw new InvalidDataException("Encoded image exceeds budget.");
                    using var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false);bytes=await ReadBounded(stream,token,progress,response.Content.Headers.ContentLength).ConfigureAwait(false);
                }
                if(cache is not null)
                {
                    try
                    {
                        if(forbidden)await cache.RemoveAsync(key,token).ConfigureAwait(false);
                        else await cache.StoreAsync(key,new EncodedImageCacheEntry(bytes,DateTimeOffset.UtcNow+remaining,response.Headers.ETag?.ToString()??(notModified?previous!.EntityTag:null),response.Content.Headers.LastModified??(notModified?previous!.LastModified:null),lifetime,revalidate),token).ConfigureAwait(false);
                    }
                    catch(OperationCanceledException){throw;}catch(Exception error){CacheFailed(error);}
                }
                return bytes;
            }
        }
    }
}
