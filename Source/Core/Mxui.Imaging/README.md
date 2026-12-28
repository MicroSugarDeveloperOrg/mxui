# Mxui.Imaging

Asynchronous image loading for Mxui drawing elements: bounded concurrent loads, in-flight deduplication, cancellation, a size-limited memory cache, an optional encoded cache and animated sequences.

```csharp
using MicroSugar.Mxui.Imaging;

protected override void OnConfigureApplication(ApplicationBuilder builder)
{
    builder.UseImageLoading();
}
```

Pictures are decoded by the operating system, or by the browser. GIF and animated WebP files show the same frames everywhere. A format the system does not know is reported with its name. For the same decoder on every platform, or to decode synchronously in a browser, add the `Mxui.Imaging.SimdCodecs` package and call `UseSimdCodecsImaging()` instead.

Files (not in the browser), packaged assets, bytes, streams and HTTP(S) addresses load without further setup. For assets embedded in an assembly, set an asset reader, for example `UseImageLoading(c => c.Options.Assets = new EmbeddedImageAssetReader(typeof(App).Assembly, "MyApp.Assets."))`.

Call `UseImageLoading(options => ...)` to change limits, asset readers, caching or the HTTP client, or to supply your own `IImageSequenceDecoder`.

Depends on `Mxui.Render`.
