using System.Runtime.InteropServices.JavaScript;

#if MXUI_WEBGL2
namespace MicroSugar.Mxui.Wasm.Rendering.WebGL2;
#elif MXUI_WASM_SKIA
namespace MicroSugar.Mxui.Wasm.Rendering.Skia;
#elif MXUI_WASM_DOM
namespace MicroSugar.Mxui.Wasm.Rendering.Dom;
#else
namespace MicroSugar.Mxui.Wasm.Rendering;
#endif

internal static partial class WasmDrawingInterop
{
    [JSImport("drawExternalImage", Module)]
    internal static partial bool DrawExternalImage(JSObject session, JSObject image, double sx, double sy, double sw, double sh, double x, double y, double width, double height);
    #if MXUI_WEBGL2
    internal const string Module = "mxui-gpu2d";
#elif MXUI_WASM_SKIA
    internal const string Module = "mxui-skia-gpu";
#elif MXUI_WASM_DOM
    internal const string Module = "mxui-dom-drawing";
#else
    internal const string Module = "mxui-drawing";
#endif
    [JSImport("executeCommands", Module)]
    internal static partial void ExecuteCommands(JSObject session, [JSMarshalAs<JSType.MemoryView>] Span<byte> commands);
    [JSImport("executeCommandsWithText", Module)]
    internal static partial void ExecuteCommandsWithText(JSObject session, [JSMarshalAs<JSType.MemoryView>] Span<byte> commands,
        [JSMarshalAs<JSType.Array<JSType.Object>>] JSObject[] layouts);
    [JSImport("strokeDashedPath", Module)]
    internal static partial void StrokeDashedPath(JSObject session, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] data,
        string color, double width, int join, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] dashes, double offset);
    [JSImport("clipPath", Module)]
    internal static partial void ClipPath(JSObject session, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] data, bool evenOdd);
    [JSImport("drawPath", Module)]
    internal static partial void DrawPath(JSObject session, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] data, string color, bool evenOdd, double width, int cap = 0, int join = 0);
    [JSImport("save", Module)]
    internal static partial void Save(JSObject session);
    [JSImport("restore", Module)]
    internal static partial void Restore(JSObject session);
    [JSImport("pushOpacity", Module)]
#if MXUI_WASM_SKIA
    internal static partial void PushOpacity(JSObject session, double opacity);
#else
    internal static partial void PushOpacity(JSObject session);
#endif
    [JSImport("pushTextMask", Module)]
    internal static partial void PushTextMask(JSObject session,double x,double y,double width,double height);
    [JSImport("beginTextMask", Module)]
    internal static partial void BeginTextMask(JSObject session);
    [JSImport("popTextMask", Module)]
    internal static partial void PopTextMask(JSObject session);
    [JSImport("popOpacity", Module)]
    internal static partial void PopOpacity(JSObject session, double opacity);
#if MXUI_WASM_SKIA
    [JSImport("pushGpuRasterEffect", Module)]
    internal static partial void PushGpuRasterEffect(JSObject session, int kind, double sigma, double dx, double dy, string color, bool bounded,
        double x, double y, double width, double height, double budgetBytes);
#endif
#if MXUI_WEBGL2
    [JSImport("prepareShader", Module)]
    internal static partial int PrepareShader(JSObject session, string name, string source);
    [JSImport("pushShader", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] PushShader(JSObject session, bool bounded, double x, double y, double width, double height, double budget);
    [JSImport("setShaderImage", Module)]
    internal static partial void SetShaderImage(JSObject session, JSObject token, [JSMarshalAs<JSType.MemoryView>] Span<byte> pixels, int width, int height);
    [JSImport("setShaderData", Module)]
    internal static partial void SetShaderData(JSObject session, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] values);
    [JSImport("pushColorFilter", Module)]
    internal static partial void PushColorFilter(JSObject session, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] values,
        bool linear, bool bounded, double x, double y, double width, double height, double budgetBytes);
#endif
    [JSImport("pushRasterEffect", Module)]
    internal static partial void PushRasterEffect(JSObject session, string filter, bool bounded,
        double x, double y, double width, double height, double budgetBytes);
#if !MXUI_WASM_DOM
    [JSImport("pushPixelLayer", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] PushPixelLayer(JSObject session, bool bounded, double x, double y, double width, double height, double budget);
    [JSImport("readPixelLayer", Module)]
    internal static partial void ReadPixelLayer(JSObject session, [JSMarshalAs<JSType.MemoryView>] Span<byte> pixels);
    [JSImport("popPixelLayer", Module)]
    internal static partial void PopPixelLayer(JSObject session, [JSMarshalAs<JSType.MemoryView>] Span<byte> pixels);
#endif
    [JSImport("popRasterEffect", Module)]
    internal static partial void PopRasterEffect(JSObject session);
    /// <summary>3D projection layer: the homography (row-vector M11..M33, local → local) and optional source bounds.</summary>
    [JSImport("pushProjection", Module)]
    internal static partial void PushProjection(JSObject session, double[] matrix, bool bounded, double x, double y, double width, double height, double budgetBytes);
    [JSImport("popProjection", Module)]
    internal static partial void PopProjection(JSObject session);
    /// <summary>Blend layer (opacity mask, blend modes): opacity, DrawingBlendMode ordinal and optional source bounds.</summary>
    [JSImport("pushBlendLayer", Module)]
    internal static partial void PushBlendLayer(JSObject session, double opacity, int mode, bool bounded, double x, double y, double width, double height, double budgetBytes);
    [JSImport("popBlendLayer", Module)]
    internal static partial void PopBlendLayer(JSObject session);
    /// <summary>Retained subtree layer (CacheMode): draws the layer of element <paramref name="id"/> when its epoch / slot match.</summary>
    [JSImport("tryDrawCachedLayer", Module)]
    internal static partial bool TryDrawCachedLayer(JSObject session, int id, int epoch, int slot);
    // 0 replayed, 1 missing, 2 epoch, 3 slot, 4 raster scale, 5 host. Opt-in diagnostic path only.
    [JSImport("tryDrawCachedLayerWithReason", Module)]
    internal static partial int TryDrawCachedLayerWithReason(JSObject session, int id, int epoch, int slot);
    [JSImport("pushCachedLayer", Module)]
    internal static partial void PushCachedLayer(JSObject session, int id, int epoch, int slot, double x, double y, double width, double height, double budgetBytes);
    [JSImport("popCachedLayer", Module)]
    internal static partial void PopCachedLayer(JSObject session, bool retain);
    [JSImport("releaseCachedLayer", Module)]
    internal static partial void ReleaseCachedLayer(int id);
    [JSImport("transform", Module)]
    internal static partial void Transform(JSObject session, double a, double b, double c, double d, double e, double f);
    [JSImport("clip", Module)]
    internal static partial void Clip(JSObject session, double x, double y, double width, double height);
    // damage 传空数组表示全帧重绘（可空数组不被 JSImport 源生成器支持）。
    [JSImport("begin", Module)]
    internal static partial JSObject Begin(JSObject canvas, double scaleX, double scaleY, double width, double height,
        [JSMarshalAs<JSType.Array<JSType.Number>>] double[] damage);
    [JSImport("end", Module)]
    internal static partial void End(JSObject session);
    [JSImport("fillRectangle", Module)]
    internal static partial void FillRectangle(JSObject session, double x, double y, double width, double height, string color);
    [JSImport("fillEllipse", Module)]
    internal static partial void FillEllipse(JSObject session, double x, double y, double width, double height, string color);
    [JSImport("drawLine", Module)]
    internal static partial void DrawLine(JSObject session, double x1, double y1, double x2, double y2, string color, double width);
    [JSImport("createImageToken", Module)]
    internal static partial JSObject CreateImageToken();
    // rgba 用 MemoryView 编组：Uint8Array 视图直接架在 wasm 堆上，零拷贝过界。
    // 缓存命中帧传 Memory<byte>.Empty —— JS 侧先查缓存，不会读它。
    [JSImport("drawImage", Module)]
    internal static partial void DrawImage(JSObject session, JSObject token,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> rgba,
        int imageWidth, int imageHeight, double sourceX, double sourceY, double sourceWidth, double sourceHeight,
        double destinationX, double destinationY, double destinationWidth, double destinationHeight, bool smoothing);
    [JSImport("fillImageBrush", Module)]
    internal static partial void FillImageBrush(JSObject session, JSObject token,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> rgba, int imageWidth, int imageHeight,
        [JSMarshalAs<JSType.Array<JSType.Number>>] double[] path, bool hasPath, bool evenOdd,
        double boundsX, double boundsY, double boundsWidth, double boundsHeight,
        [JSMarshalAs<JSType.Array<JSType.Number>>] double[] tiles, bool smoothing);
    [JSImport("drawText", Module)]
    internal static partial void DrawText(JSObject session, string text, double x, double y, string color,
        string? family, double size, int bold, bool italic);
    [JSImport("createTextMeasurementContext", Module)]
    internal static partial JSObject CreateTextMeasurementContext(JSObject target);
    [JSImport("createTextLayout", Module)]
    internal static partial JSObject CreateTextLayout(JSObject session, string text, string? family, double size,
        int bold, bool italic, double maxWidth, double maxHeight, int wrapping, int alignment, int trimming,
        int direction, int maxLines, double lineHeight, string? language, string paragraphBidiJson,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> metrics, string? typography);
    [JSImport("writeTextLayoutMetrics", Module)]
    internal static partial void WriteTextLayoutMetrics(JSObject layout,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> metrics);
    [JSImport("getTextGeometryJson", Module)]
    internal static partial string GetTextGeometryJson(JSObject layout, string lineBidiJson);
    [JSImport("drawTextLayout", Module)]
    internal static partial void DrawTextLayout(JSObject session, JSObject layout, double x, double y, string color);
    [JSImport("strokeTextLayout", Module)]
    internal static partial void StrokeTextLayout(JSObject session,JSObject layout,double x,double y,string color,double width,int cap,int join,double miter,double dashOffset,[JSMarshalAs<JSType.Array<JSType.Number>>] double[] dashes);
    [JSImport("disposeTextLayout", Module)]
    internal static partial void DisposeTextLayout(JSObject layout);
    [JSImport("fillLinearGradientRectangle", Module)]
    internal static partial void FillLinearGradientRectangle(JSObject session, double x, double y, double width, double height,
        double startX, double startY, double endX, double endY, string stops);
    [JSImport("fillLinearGradientPath", Module)]
    internal static partial void FillLinearGradientPath(JSObject session, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] path,
        bool evenOdd, double x, double y, double width, double height, double startX, double startY, double endX, double endY, string stops);
    [JSImport("fillRadialGradientRectangle", Module)]
    internal static partial void FillRadialGradientRectangle(JSObject session, double x, double y, double width, double height,
        double centerX, double centerY, double originX, double originY, double radiusX, double radiusY, string stops);
    [JSImport("fillRadialGradientPath", Module)]
    internal static partial void FillRadialGradientPath(JSObject session, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] path,
        bool evenOdd, double x, double y, double width, double height,
        double centerX, double centerY, double originX, double originY, double radiusX, double radiusY, string stops);
}
