using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
namespace MicroSugar.Mxui.Rendering;

public interface IDrawingImageDecoder
{
    /// <summary>Decodes one image. Report data that cannot be decoded with <see cref="ArgumentException"/>,
    /// <see cref="InvalidDataException"/> or <see cref="NotSupportedException"/>; <c>DrawingImage.TryDecode</c>
    /// answers false for these and lets every other exception through.</summary>
    DrawingImage Decode(byte[] encoded,int maxPixelWidth=0,int maxPixelHeight=0);
}
public interface IDrawingImageEncoder
{
    /// <summary>Does not close or flush the borrowed output stream.</summary>
    void Save(DrawingImage image,Stream destination,DrawingImageEncodeOptions options);
}
/// <summary>Static application-scoped codec registration. No mutable process-global decoder, no platform or renderer selection.</summary>
public sealed class ImageCodecConfiguration : IApplicationBuilderExtension
{
    public IDrawingImageDecoder? Decoder {get;set;}
    public IDrawingImageEncoder? Encoder {get;set;}
    public Action<ApplicationExtensionContext> Compile()
    {
        var decoder=Decoder;var encoder=Encoder;if(decoder is null&&encoder is null)throw new InvalidOperationException("Register at least one image decoder/encoder.");
        return context=>DrawingImageCodecs.Register(context.Application,decoder,encoder);
    }
}
public static class DrawingImageCodecs
{
    private sealed class Codecs(IDrawingImageDecoder? decoder,IDrawingImageEncoder? encoder){public readonly IDrawingImageDecoder? Decoder=decoder;public readonly IDrawingImageEncoder? Encoder=encoder;}
    private static readonly ConditionalWeakTable<IMxuiApplication,Codecs> Applications=new();
    internal static void Register(IMxuiApplication app,IDrawingImageDecoder? decoder,IDrawingImageEncoder? encoder)=>Applications.Add(app,new(decoder,encoder));
    private static IMxuiApplication? Current(IMxuiApplication? app)=>app??(MxuiApplication.IsInitialized?MxuiApplication.SharedApplication:null);
    private static Codecs? Find(IMxuiApplication? app)=>Current(app) is { } current&&Applications.TryGetValue(current,out var codecs)?codecs:null;
    internal static IDrawingImageDecoder? FindDecoder(IMxuiApplication app)=>Find(app)?.Decoder;
    private static PlatformImaging? Platform(IMxuiApplication? app)=>PlatformImaging.For(Current(app));
    private static PlatformImageDecoder? SynchronousPlatform(IMxuiApplication? app)=>Platform(app) is { IsSynchronous: true } platform?platform.Decoder:null;
    public static IDrawingImageDecoder GetDecoder(IMxuiApplication? app=null)=>Find(app)?.Decoder??SynchronousPlatform(app)??throw new NotSupportedException(Platform(app) is not null?PlatformImaging.AsynchronousOnly:"No image decoder is registered for this application. Call UseSimdCodecsImaging() (package Mxui.Imaging.SimdCodecs) or UseImageCodec(...) while building the application, or pass a decoder explicitly. Use DrawingImageCodecs.TryGetDecoder to check without an exception.");
    public static IDrawingImageEncoder GetEncoder(IMxuiApplication? app=null)=>Find(app)?.Encoder??SynchronousPlatform(app)??throw new NotSupportedException("No image encoder is registered for this application. PNG export is built in; for other formats call UseSimdCodecsImaging() (package Mxui.Imaging.SimdCodecs) or UseImageCodec(...) while building the application, or pass an encoder explicitly. Use DrawingImageCodecs.TryGetEncoder to check without an exception.");
    /// <summary>The decoder of the current application, else of the system; false when neither can decode on the calling thread.</summary>
    public static bool TryGetDecoder([NotNullWhen(true)] out IDrawingImageDecoder? decoder)=>TryGetDecoder(null,out decoder);
    /// <summary>The decoder of <paramref name="app"/>, or of the current application when it is null; without a registered one the system's.</summary>
    public static bool TryGetDecoder(IMxuiApplication? app,[NotNullWhen(true)] out IDrawingImageDecoder? decoder)=>(decoder=Find(app)?.Decoder??SynchronousPlatform(app)) is not null;
    /// <summary>The encoder of the current application, else of the system. PNG export needs none.</summary>
    public static bool TryGetEncoder([NotNullWhen(true)] out IDrawingImageEncoder? encoder)=>TryGetEncoder(null,out encoder);
    /// <summary>The encoder of <paramref name="app"/>, or of the current application when it is null; without a registered one the system's.</summary>
    public static bool TryGetEncoder(IMxuiApplication? app,[NotNullWhen(true)] out IDrawingImageEncoder? encoder)=>(encoder=Find(app)?.Encoder??SynchronousPlatform(app)) is not null;
    public static ApplicationBuilder UseImageCodec(this ApplicationBuilder builder,Action<ImageCodecConfiguration> configure)=>builder.UseExtension(configure);
}
