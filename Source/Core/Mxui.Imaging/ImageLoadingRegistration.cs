using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.Imaging;
public sealed class ImageLoadingConfiguration : IApplicationBuilderExtension
{
    public ImagePipelineOptions Options { get; }=new();
    public Action<ApplicationExtensionContext> Compile()
    {
        var copy=Options.Copy();return context=>
        {
            var pipeline=new ImagePipeline(copy,context.Application);ImageLoading.Register(context.Application,pipeline);
            DrawingImageLoaderRegistration.Register(context.Application,pipeline);
            context.RegisterInitialization(new ApplicationInitialization("mxui.images",(init,_)=>{init.RegisterCleanup(pipeline);return Task.CompletedTask;}));
        };
    }
}
public static class ImageLoading
{
    private static readonly ConditionalWeakTable<IMxuiApplication,ImagePipeline> Pipelines=new();
    internal static void Register(IMxuiApplication app,ImagePipeline pipeline)=>Pipelines.Add(app,pipeline);
    public static ImagePipeline For(IMxuiApplication app)=>Pipelines.TryGetValue(app,out var pipeline)?pipeline:throw new InvalidOperationException("UseImageLoading has not been registered.");
    public static bool TryGet(IMxuiApplication app,out ImagePipeline? pipeline)=>Pipelines.TryGetValue(app,out pipeline);
    public static ApplicationBuilder UseImageLoading(this ApplicationBuilder builder,Action<ImageLoadingConfiguration>? configure=null)=>builder.UseExtension<ImageLoadingConfiguration>(options=>configure?.Invoke(options));
}
