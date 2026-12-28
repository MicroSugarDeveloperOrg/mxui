using System.Security.Cryptography;
using System.Text;
namespace MicroSugar.Mxui.Imaging;

/// <summary>Immutable encoded transport response. Cache stores no decoded/native/GPU objects.</summary>
public sealed class EncodedImageCacheEntry
{
    private readonly byte[] _bytes;
    public int Length=>_bytes.Length;
    public string? EntityTag {get;}
    public DateTimeOffset? LastModified {get;}
    public DateTimeOffset Expires {get;}
    public TimeSpan FreshnessLifetime {get;}
    public bool MustRevalidate {get;}
    public EncodedImageCacheEntry(byte[] bytes,DateTimeOffset expires,string? entityTag=null,DateTimeOffset? lastModified=null,TimeSpan? freshnessLifetime=null,bool mustRevalidate=false)
    {_bytes=(byte[])(bytes??throw new ArgumentNullException(nameof(bytes))).Clone();Expires=expires;EntityTag=entityTag;LastModified=lastModified;FreshnessLifetime=freshnessLifetime??TimeSpan.Zero;MustRevalidate=mustRevalidate;}
    public byte[] CopyBytes()=>(byte[])_bytes.Clone();
}
/// <summary>Borrowed application cache. Cancellation/failure must not corrupt an existing entry.</summary>
public interface IEncodedImageCache
{
    Task<EncodedImageCacheEntry?> ReadAsync(string key,CancellationToken cancellationToken);
    Task StoreAsync(string key,EncodedImageCacheEntry entry,CancellationToken cancellationToken);
    Task RemoveAsync(string key,CancellationToken cancellationToken);
}
public static class ImageCacheIdentity
{
    /// <summary>Includes all explicit headers and identity partition, never emits credentials into file names.</summary>
    public static string ForEncoded(ImageRequest request)
    {
        using var bytes=new MemoryStream();using(var writer=new BinaryWriter(bytes,Encoding.UTF8,true))
        {writer.Write(request.Source.Path??request.Source.Asset??"");writer.Write(request.Partition);writer.Write(request.Revision);foreach(var header in request.Headers.OrderBy(p=>p.Key,StringComparer.OrdinalIgnoreCase)){writer.Write(header.Key.ToUpperInvariant());writer.Write(header.Value);}}
        using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes.ToArray())).Replace("-","").ToLowerInvariant();
    }
}
/// <summary>Opt-in bounded disk cache for desktop/mobile. Browsers may supply an IndexedDB adapter.
/// Immutable version publication via atomic rename, length-checked records and per-instance serialized pruning; does not own the caller's directory.</summary>
public sealed class FileEncodedImageCache : IEncodedImageCache
{
    private readonly string _directory;private readonly long _maximumBytes;private readonly int _maximumEntryBytes;private readonly SemaphoreSlim _gate=new(1,1);private long _publication;
    public FileEncodedImageCache(string directory,long maximumBytes=268435456,int maximumEntryBytes=33554432)
    {if(string.IsNullOrWhiteSpace(directory)||maximumBytes<1||maximumEntryBytes<1)throw new ArgumentException("Invalid disk cache budget.");_directory=Path.GetFullPath(directory);_maximumBytes=maximumBytes;_maximumEntryBytes=maximumEntryBytes;}
    private string FilePath(string key){if(key.Length!=64||key.Any(c=>c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))throw new ArgumentException("Invalid cache identity.");return Path.Combine(_directory,key+".");}
    private static bool OwnedFile(FileInfo file){var parts=file.Name.Split('.');return parts.Length==4&&parts[0].Length==64&&parts[0].All(Uri.IsHexDigit)&&parts[1].Length==19&&parts[1].All(char.IsDigit)&&parts[2].Length==32&&parts[2].All(Uri.IsHexDigit)&&parts[3]=="mximg";}
    private static void String(BinaryWriter writer,string? value){var bytes=Encoding.UTF8.GetBytes(value??"");if(bytes.Length>16384)throw new InvalidDataException("Cache metadata exceeds budget.");writer.Write(bytes.Length);writer.Write(bytes);}
    private static string? String(BinaryReader reader){var length=reader.ReadInt32();if(length<0||length>16384)throw new InvalidDataException("Invalid cache metadata.");var bytes=reader.ReadBytes(length);if(bytes.Length!=length)throw new EndOfStreamException();return length==0?null:Encoding.UTF8.GetString(bytes);}
    public async Task<EncodedImageCacheEntry?> ReadAsync(string key,CancellationToken cancellationToken)
    {
        var prefix=FilePath(key);await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if(!Directory.Exists(_directory))return null;var file=Directory.GetFiles(_directory,Path.GetFileName(prefix)+"*.mximg").OrderByDescending(f=>f,StringComparer.Ordinal).FirstOrDefault();if(file is null)return null;var info=new FileInfo(file);if(info.Length>_maximumEntryBytes+65536L)return null;
            using var reader=new BinaryReader(File.OpenRead(file),Encoding.UTF8);if(reader.ReadInt32()!=0x4d584931)return null;
            var expires=new DateTimeOffset(reader.ReadInt64(),TimeSpan.Zero);var lifetime=TimeSpan.FromTicks(reader.ReadInt64());var revalidate=reader.ReadBoolean();var modified=reader.ReadInt64();var etag=String(reader);var length=reader.ReadInt32();if(length<0||length>_maximumEntryBytes)return null;
            cancellationToken.ThrowIfCancellationRequested();var bytes=reader.ReadBytes(length);if(bytes.Length!=length||reader.BaseStream.Position!=reader.BaseStream.Length)return null;
            File.SetLastWriteTimeUtc(file,DateTime.UtcNow);return new(bytes,expires,etag,modified==0?null:new DateTimeOffset(modified,TimeSpan.Zero),lifetime,revalidate);
        }
        catch(IOException){return null;}catch(ArgumentOutOfRangeException){return null;}
        finally{_gate.Release();}
    }
    public async Task StoreAsync(string key,EncodedImageCacheEntry entry,CancellationToken cancellationToken)
    {
        var prefix=FilePath(key);if(entry.Length>_maximumEntryBytes||entry.Length>_maximumBytes)return;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);string? temporary=null;
        try
        {
            Directory.CreateDirectory(_directory);temporary=Path.Combine(_directory,key+"."+Guid.NewGuid().ToString("N")+".tmp");
            using(var writer=new BinaryWriter(File.Create(temporary),Encoding.UTF8))
            {writer.Write(0x4d584931);writer.Write(entry.Expires.UtcDateTime.Ticks);writer.Write(entry.FreshnessLifetime.Ticks);writer.Write(entry.MustRevalidate);writer.Write(entry.LastModified?.UtcDateTime.Ticks??0);String(writer,entry.EntityTag);writer.Write(entry.Length);writer.Write(entry.CopyBytes());}
            cancellationToken.ThrowIfCancellationRequested();if(new FileInfo(temporary).Length>_maximumBytes)return;
            var previous=Directory.GetFiles(_directory,Path.GetFileName(prefix)+"*.mximg");
            foreach(var version in previous){var parts=Path.GetFileName(version).Split('.');if(parts.Length>=3&&long.TryParse(parts[1],out var stamp)&&stamp<DateTime.MaxValue.Ticks)_publication=Math.Max(_publication,stamp);}
            _publication=Math.Max(DateTime.UtcNow.Ticks,_publication+1);var published=prefix+_publication.ToString("D19",System.Globalization.CultureInfo.InvariantCulture)+"."+Guid.NewGuid().ToString("N")+".mximg";
            File.Move(temporary,published);temporary=null; // Atomic publication without replacing ACL/metadata.
            foreach(var old in previous)try{File.Delete(old);}catch(IOException){}catch(UnauthorizedAccessException){}
            var files=new DirectoryInfo(_directory).GetFiles("*.mximg").Where(OwnedFile).OrderBy(f=>f.LastWriteTimeUtc).ToArray();var total=files.Sum(f=>f.Length);var count=files.Length;foreach(var candidate in files){if(total<=_maximumBytes&&count<=1024)break;cancellationToken.ThrowIfCancellationRequested();var length=candidate.Length;candidate.Delete();total-=length;count--;}
        }
        finally{try{if(temporary is not null&&File.Exists(temporary))File.Delete(temporary);}finally{_gate.Release();}}
    }
    public async Task RemoveAsync(string key,CancellationToken cancellationToken)
    {var prefix=FilePath(key);await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);try{if(Directory.Exists(_directory))foreach(var file in Directory.GetFiles(_directory,Path.GetFileName(prefix)+"*.mximg")){cancellationToken.ThrowIfCancellationRequested();File.Delete(file);}}finally{_gate.Release();}}
}
public enum ImageLoadStage { Reading, Decoding, Completed }
public sealed class ImageLoadProgress(ImageLoadStage stage,long bytesRead,long? totalBytes=null,bool fromCache=false)
{
    public ImageLoadStage Stage {get;}=stage;
    public long BytesRead {get;}=bytesRead;
    public long? TotalBytes {get;}=totalBytes;
    public bool FromCache {get;}=fromCache;
}
