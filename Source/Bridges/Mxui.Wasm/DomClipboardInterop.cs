using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// 剪切板的 JS 互操作 —— 本桥第一条 Promise → Task 封送通道（其余 DomApiInterop
/// 都是同步 JSImport）。函数实现在 <c>mxui.js</c> 的剪贴板段（PNG 编解码、权限
/// 失败收敛都在 JS 侧完成），这里只声明封送契约。
///
/// <para>
/// <b>读位图为什么返回 JSON 字符串</b>：Promise 封送对单值类型（string/bool/number）
/// 友好，"对象数组"这类组合在 source generator 里不受支持 —— JS 侧把
/// <c>{ w, h, base64像素 }</c> 打成一个 JSON 串回来，C# 侧解开（见
/// <c>GetImageAsync</c> 的 JS 载荷。
/// </para>
/// </summary>
public static partial class DomClipboardInterop
{
    [JSImport("usesNativeTextClipboard", "mxui")]
    internal static partial bool UsesNativeTextClipboard();

    [JSImport("clipboardWriteNativeData", "mxui")]
    internal static partial bool ClipboardWriteNativeData(string[] formats, string[] values);

    [JSImport("clipboardReadNativeData", "mxui")]
    internal static partial string? ClipboardReadNativeData(string[] formats);

    [JSImport("clipboardWriteData", "mxui")]
    [return: JSMarshalAs<JSType.Promise<JSType.Boolean>>]
    public static partial Task<bool> ClipboardWriteData(string[] formats, string[] values);
    [JSImport("clipboardReadData", "mxui")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    public static partial Task<string?> ClipboardReadData(string[] formats);
    [JSImport("clipboardWriteText", "mxui")]
    [return: JSMarshalAs<JSType.Promise<JSType.Boolean>>]
    public static partial Task<bool> ClipboardWriteText(string text);

    [JSImport("clipboardReadText", "mxui")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    public static partial Task<string?> ClipboardReadText();

    [JSImport("clipboardWriteImage", "mxui")]
    [return: JSMarshalAs<JSType.Promise<JSType.Boolean>>]
    public static partial Task<bool> ClipboardWriteImage(int width, int height, byte[] rgba);

    [JSImport("clipboardReadImage", "mxui")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    public static partial Task<string?> ClipboardReadImage();

    [JSImport("clipboardReadSnapshot", "mxui")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> ReadSnapshot(string[] formats);

    [JSImport("clipboardWriteSnapshotStatus", "mxui")]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> WriteSnapshot(string[] formats, string[] values, int width, int height, byte[] rgba);
}
