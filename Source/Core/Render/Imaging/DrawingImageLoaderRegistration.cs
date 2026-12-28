using System.Runtime.CompilerServices;
namespace MicroSugar.Mxui.Rendering;
/// <summary>The loader of an application's scenes: the one registered during Build, else one that uses the system's codec.
/// Scenes may override it without altering other scenes.</summary>
public static class DrawingImageLoaderRegistration
{
    private static readonly ConditionalWeakTable<IMxuiApplication,IDrawingImageSourceLoader> Loaders=new();
    public static void Register(IMxuiApplication application,IDrawingImageSourceLoader loader)=>Loaders.Add(application??throw new ArgumentNullException(nameof(application)),loader??throw new ArgumentNullException(nameof(loader)));
    public static IDrawingImageSourceLoader? Get(IMxuiApplication? application)=>application is null?null:Loaders.TryGetValue(application,out var loader)?loader:PlatformImaging.For(application)?.Loader;
}
