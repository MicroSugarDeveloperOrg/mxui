using System.Collections.ObjectModel;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.Imaging;

/// <summary>Immutable request. Revision invalidates a changed file; partition isolates authenticated identities.</summary>
public sealed class ImageRequest : IEquatable<ImageRequest>
{
    public ImageSource Source { get; }
    public int MaximumWidth { get; }
    public int MaximumHeight { get; }
    public bool Animate { get; }
    public string Partition { get; }
    public string Revision { get; }
    public bool UseCache { get; }
    public IReadOnlyDictionary<string,string> Headers { get; }
    public ImageRequest(ImageSource source, int maximumWidth=0, int maximumHeight=0, bool animate=true,
        string partition="", string revision="", IReadOnlyDictionary<string,string>? headers=null,bool useCache=true)
    {
        Source=source??throw new ArgumentNullException(nameof(source));
        if(maximumWidth<0||maximumHeight<0)throw new ArgumentOutOfRangeException(nameof(maximumWidth));
        MaximumWidth=maximumWidth;MaximumHeight=maximumHeight;Animate=animate;UseCache=useCache;
        Partition=partition??throw new ArgumentNullException(nameof(partition));Revision=revision??throw new ArgumentNullException(nameof(revision));
        var copy=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        if(headers is not null)foreach(var pair in headers){if(string.IsNullOrWhiteSpace(pair.Key)||pair.Key.IndexOfAny(new[]{'\r','\n'})>=0||pair.Value.IndexOfAny(new[]{'\r','\n'})>=0)throw new ArgumentException("Invalid image header.");copy.Add(pair.Key,pair.Value);}
        Headers=new ReadOnlyDictionary<string,string>(copy);
    }
    public bool Equals(ImageRequest? other)=>other is not null&&Source.Equals(other.Source)&&MaximumWidth==other.MaximumWidth&&MaximumHeight==other.MaximumHeight&&Animate==other.Animate&&UseCache==other.UseCache&&Partition==other.Partition&&Revision==other.Revision&&Headers.Count==other.Headers.Count&&Headers.All(p=>other.Headers.TryGetValue(p.Key,out var v)&&v==p.Value);
    public override bool Equals(object? obj)=>obj is ImageRequest other&&Equals(other);
    public override int GetHashCode(){unchecked{var h=Source.GetHashCode();h=h*31+MaximumWidth;h=h*31+MaximumHeight;h=h*31+(Animate?1:0);h=h*31+(UseCache?1:0);h=h*31+Partition.GetHashCode();h=h*31+Revision.GetHashCode();foreach(var p in Headers)h^=StringComparer.OrdinalIgnoreCase.GetHashCode(p.Key)*397^p.Value.GetHashCode();return h;}}
}
public sealed class ImageFrame
{
    public DrawingImage Pixels { get; }
    public TimeSpan Duration { get; }
    public ImageFrame(DrawingImage pixels,TimeSpan duration){Pixels=pixels??throw new ArgumentNullException(nameof(pixels));if(duration<=TimeSpan.Zero)throw new ArgumentOutOfRangeException(nameof(duration));Duration=duration;}
}
/// <summary>Composited immutable frames; zero play count means infinite. No native/GPU resources are retained.</summary>
public sealed class ImageSequence
{
    public IReadOnlyList<ImageFrame> Frames { get; }
    public int PlayCount { get; }
    public TimeSpan Duration { get; }
    public long ByteSize { get; }
    public ImageSequence(IEnumerable<ImageFrame> frames,int playCount=1)
    {
        var copy=(frames??throw new ArgumentNullException(nameof(frames))).ToArray();
        if(copy.Length==0||playCount<0)throw new ArgumentOutOfRangeException(nameof(frames));
        var width=copy[0].Pixels.PixelWidth;var height=copy[0].Pixels.PixelHeight;
        if(copy.Any(f=>f.Pixels.PixelWidth!=width||f.Pixels.PixelHeight!=height))throw new ArgumentException("Animation frames must share a canvas.");
        Frames=Array.AsReadOnly(copy);PlayCount=playCount;Duration=TimeSpan.FromTicks(copy.Sum(f=>f.Duration.Ticks));ByteSize=checked((long)width*height*4*copy.Length);
    }
    public int FrameAt(TimeSpan elapsed,bool repeat,out bool completed)
    {
        var ticks=Math.Max(0,elapsed.Ticks);var loops=repeat?PlayCount:1;completed=loops>0&&ticks/Duration.Ticks>=loops;
        if(completed)return Frames.Count-1;
        ticks%=Duration.Ticks;for(var i=0;i<Frames.Count;i++){ticks-=Frames[i].Duration.Ticks;if(ticks<0)return i;}return Frames.Count-1;
    }
}
public sealed class ImageDecodeLimits
{
    public long MaximumSourcePixels { get; }
    public long MaximumFrameBytes { get; }
    public int MaximumFrames { get; }
    public ImageDecodeLimits(long maximumSourcePixels=16777216,long maximumFrameBytes=134217728,int maximumFrames=512)
    {if(maximumSourcePixels<1||maximumFrameBytes<4||maximumFrames<1)throw new ArgumentOutOfRangeException(nameof(maximumSourcePixels));MaximumSourcePixels=maximumSourcePixels;MaximumFrameBytes=maximumFrameBytes;MaximumFrames=maximumFrames;}
    internal void CheckStill(int width,int height)=>Validate(width,height,1);
    public void Validate(int width,int height,int frames)
    {
        if(width<1||height<1||frames<1||frames>MaximumFrames)throw new InvalidDataException("Image exceeds the configured decode budget.");
        long pixels,bytes;try{pixels=checked((long)width*height);bytes=checked(pixels*4*frames);}catch(OverflowException){throw new InvalidDataException("Image size overflows its decode budget.");}
        if(pixels>MaximumSourcePixels||bytes>MaximumFrameBytes)throw new InvalidDataException("Image exceeds the configured decode budget.");
    }
}
public interface IImageSequenceDecoder
{
    ImageSequence Decode(byte[] encoded,ImageRequest request,ImageDecodeLimits limits,CancellationToken cancellationToken);
}

/// <summary>Optional async codec for platform/browser decoders. Pipeline prefers it to the synchronous entry.</summary>
public interface IAsyncImageSequenceDecoder : IImageSequenceDecoder
{
    Task<ImageSequence> DecodeAsync(byte[] encoded,ImageRequest request,ImageDecodeLimits limits,CancellationToken cancellationToken);
}
