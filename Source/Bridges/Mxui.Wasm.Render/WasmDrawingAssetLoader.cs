using System.Net.Http;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering;

/// <summary>Fetches site-root drawing assets. Browser assets are asynchronous only.</summary>
public static class WasmDrawingAssetLoader
{
    private static readonly HttpClient Client = new();

    public static IAsyncDrawingImageSourceLoader Create(IDrawingImageSourceLoader decoder)
        => new AssetDrawingImageSourceLoader(decoder, null, async (name, cancellationToken) =>
        {
            // HttpClient still needs an absolute URI even for a site-root URL.
            var url = new Uri(new Uri(RenderInterop.GetLocationOrigin()), "/" + name.TrimStart('/'));
            var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);
            try
            {
                response.EnsureSuccessStatusCode();
                var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                return new MemoryStream(bytes, writable: false);
            }
            finally { response.Dispose(); }
        });
}
