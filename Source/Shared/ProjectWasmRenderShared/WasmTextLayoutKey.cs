#if MXUI_WEBGL2
namespace MicroSugar.Mxui.Wasm.Rendering.WebGL2;
#elif MXUI_WASM_SKIA
namespace MicroSugar.Mxui.Wasm.Rendering.Skia;
#elif MXUI_WASM_DOM
namespace MicroSugar.Mxui.Wasm.Rendering.Dom;
#else
namespace MicroSugar.Mxui.Wasm.Rendering;
#endif

// A long ValueTuple hashes only its final eight fields, omitting text, font and
// width here. A flat value key includes every shaping input without nested-tuple
// boxing. Each bridge still owns its independent host cache and native leases.
internal readonly record struct WasmTextLayoutKey(string Text, string? Family, double Size,
    int Weight, bool Italic, double Width, double Height, int Wrapping, int Alignment,
    int Trimming, int Direction, int MaxLines, double LineHeight, string? Language, string? Typography = null);
