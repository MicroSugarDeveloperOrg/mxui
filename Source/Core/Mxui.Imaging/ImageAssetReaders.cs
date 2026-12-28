using System.Reflection;
namespace MicroSugar.Mxui.Imaging;
/// <summary>Portable embedded resources with an explicit assembly and prefix; no discovery/reflection over types.</summary>
public sealed class EmbeddedImageAssetReader(Assembly assembly,string prefix) : IImageAssetReader
{
    public Task<Stream> OpenAsync(string asset,CancellationToken cancellationToken)
    {cancellationToken.ThrowIfCancellationRequested();return Task.FromResult(assembly.GetManifestResourceStream(prefix+asset.Replace('/','.'))??throw new FileNotFoundException("Embedded image asset not found.",asset));}
}
public sealed class DelegateImageAssetReader(Func<string,CancellationToken,Task<Stream>> open) : IImageAssetReader
{public Task<Stream> OpenAsync(string asset,CancellationToken cancellationToken)=>open(asset,cancellationToken);}
