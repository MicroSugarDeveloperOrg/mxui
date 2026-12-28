namespace MicroSugar.Mxui.Rendering;
/// <summary>Codec-neutral local source reader. Streams are borrowed; reads are bounded before decode.
/// Platform assets can wrap it in AssetDrawingImageSourceLoader. Network loading belongs to the image pipeline.</summary>
public class DecoderImageSourceLoader : ISizedDrawingImageSourceLoader
{
    private readonly Func<IDrawingImageDecoder> _decoder;private readonly int _maximumEncodedBytes;
    public DecoderImageSourceLoader(IDrawingImageDecoder decoder,int maximumEncodedBytes=33554432):this(()=>decoder??throw new ArgumentNullException(nameof(decoder)),maximumEncodedBytes){if(decoder is null)throw new ArgumentNullException(nameof(decoder));}
    public DecoderImageSourceLoader(Func<IDrawingImageDecoder> decoder,int maximumEncodedBytes=33554432)
    {if(maximumEncodedBytes<1)throw new ArgumentOutOfRangeException(nameof(maximumEncodedBytes));_decoder=decoder??throw new ArgumentNullException(nameof(decoder));_maximumEncodedBytes=maximumEncodedBytes;}
    private void Validate(ImageSource source){if(source is null)throw new ArgumentNullException(nameof(source));if(source.ByteLength>_maximumEncodedBytes)throw new InvalidDataException("Encoded image exceeds budget.");}
    private byte[] Copy(Stream stream)
    {using var bytes=new MemoryStream();var buffer=new byte[16384];int count;while((count=stream.Read(buffer,0,buffer.Length))>0){if(bytes.Length+count>_maximumEncodedBytes)throw new InvalidDataException("Encoded image exceeds budget.");bytes.Write(buffer,0,count);}return bytes.ToArray();}
    private async Task<byte[]> CopyAsync(Stream stream,CancellationToken token)
    {using var bytes=new MemoryStream();var buffer=new byte[16384];int count;while((count=await stream.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))>0){if(bytes.Length+count>_maximumEncodedBytes)throw new InvalidDataException("Encoded image exceeds budget.");bytes.Write(buffer,0,count);}return bytes.ToArray();}
    public DrawingImage Load(ImageSource source)=>Load(source,0,0);
    public DrawingImage Load(ImageSource source,int maxPixelWidth,int maxPixelHeight)
    {
        if(maxPixelWidth<0||maxPixelHeight<0)throw new ArgumentOutOfRangeException(nameof(maxPixelWidth));
        Validate(source);var decoder=_decoder();byte[] bytes;if(source.Bytes is { } encoded)bytes=encoded;else if(source.Stream is { } borrowed)bytes=Copy(borrowed);
        else{using var file=File.OpenRead(source.ToLocalFilePath()??throw new NotSupportedException("This loader needs a local source or explicit asset resolver."));bytes=Copy(file);}
        return decoder.Decode(bytes,maxPixelWidth,maxPixelHeight);
    }
    public Task<DrawingImage> LoadAsync(ImageSource source,CancellationToken cancellationToken)=>LoadAsync(source,0,0,cancellationToken);
    public async Task<DrawingImage> LoadAsync(ImageSource source,int maxPixelWidth,int maxPixelHeight,CancellationToken cancellationToken)
    {
        if(maxPixelWidth<0||maxPixelHeight<0)throw new ArgumentOutOfRangeException(nameof(maxPixelWidth));
        Validate(source);cancellationToken.ThrowIfCancellationRequested();var decoder=_decoder();byte[] bytes;
        if(source.Bytes is { } encoded)bytes=encoded;else if(source.Stream is { } borrowed)bytes=await CopyAsync(borrowed,cancellationToken).ConfigureAwait(false);
        else{using var file=new FileStream(source.ToLocalFilePath()??throw new NotSupportedException("This loader needs a local source or explicit asset resolver."),FileMode.Open,FileAccess.Read,FileShare.Read,16384,true);bytes=await CopyAsync(file,cancellationToken).ConfigureAwait(false);}
        cancellationToken.ThrowIfCancellationRequested();return await Task.Run(()=>decoder.Decode(bytes,maxPixelWidth,maxPixelHeight),cancellationToken).ConfigureAwait(false);
    }
}
