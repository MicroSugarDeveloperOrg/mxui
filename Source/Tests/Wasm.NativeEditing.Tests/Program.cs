using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Wasm;

if (Environment.GetEnvironmentVariable("MXUI_THEME") == "1")
{
    await BrowserTheme.StartAsync();
    return;
}

if (Environment.GetEnvironmentVariable("MXUI_LIFETIME") == "1")
{
    await BrowserLifetime.StartAsync();
    return;
}

if (Environment.GetEnvironmentVariable("MXUI_TEXT_CONTRACT") is { Length: > 0 } backend)
{
    await BrowserTextLayout.RunAsync(backend);
    return;
}

await JSHost.ImportAsync("mxui", "/Mxui.Wasm/mxui.js");
ApplicationBuilder.UseMxuiApp<NativeEditingChecks.TestApplication>().UseWasm().Build();
using var box = new TextBox();
var editor = (JSObject)box.Handler!.PlatformView!.View!;
DomApiInterop.AppendChild(DomApiInterop.Body, editor);
Browser.Focus(editor);
NativeEditingChecks.Run(box, () => Browser.Select(editor, 1, 3, true), Console.WriteLine);
Console.WriteLine("MXUI_EDIT_PASS");

internal static partial class Browser
{
    [JSImport("globalThis.focusEditor")]
    internal static partial void Focus(JSObject editor);
    [JSImport("selectTextRange", "mxui")]
    internal static partial void Select(JSObject editor, int start, int end, bool backward);
}
