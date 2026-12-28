using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// 全局 WASM 上下文：持有主窗口 DOM 元素和关闭回调。
/// 由 ApplicationLifeCycle.StartApplication 设置。
/// </summary>
public static class WasmContext
{
    /// <summary>主窗口的 DOM 根元素（通常是 document.body 或顶层 div）</summary>
    public static JSObject? MainWindowElement { get; set; }

    /// <summary>关闭回调，由 ApplicationLifeCycle 设置，供 beforeunload 事件触发</summary>
    public static ApplicationShutdownCallbacks? ShutdownCallbacks { get; set; }
}
