#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>Prepare the initial document without changing application sources or choosing a renderer.</summary>
public sealed class MxuiPrepareWasmStartup : Microsoft.Build.Utilities.Task
{
    [Required] public ITaskItem[] Sources { get; set; } = Array.Empty<ITaskItem>();
    [Required] public string OutputDirectory { get; set; }
    public string ColorScheme { get; set; } = "light dark";
    public bool EnableLoadingScreen { get; set; } = true;
    public string LoadingText { get; set; } = "Loading application…";
    [Output] public ITaskItem[] Originals { get; set; } = Array.Empty<ITaskItem>();
    [Output] public ITaskItem[] Generated { get; set; } = Array.Empty<ITaskItem>();
    private static readonly Regex Tags = new Regex(@"<!--[\s\S]*?-->|<(?<close>/)?(?<tag>[a-z][a-z0-9:-]*)\b(?<attributes>(?:[^""'>]|""[^""]*""|'[^']*')*)>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Attributes = new Regex(@"(?<name>[^\s=/'"">]+)\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s>]+))", RegexOptions.CultureInvariant);

    public override bool Execute()
    {
        if (ColorScheme != "light" && ColorScheme != "dark" && ColorScheme != "light dark" && ColorScheme != "dark light")
        { Log.LogError("MxuiWasmStartupColorScheme must be light, dark, light dark or dark light."); return false; }
        var originals = new List<ITaskItem>(); var generated = new List<ITaskItem>();
        foreach (var source in Sources)
        {
            var relative = source.GetMetadata("Link");
            if (string.IsNullOrEmpty(relative)) relative = source.ItemSpec;
            if (!string.Equals(relative.Replace('\\', '/'), "wwwroot/index.html", StringComparison.OrdinalIgnoreCase)) continue;
            var path = source.GetMetadata("FullPath");
            try
            {
                var html = File.ReadAllText(path);
                var headEnd = -1; string raw = null;
                foreach (Match tag in Tags.Matches(html))
                {
                    var name = tag.Groups["tag"].Value;
                    var closing = tag.Groups["close"].Success;
                    if (raw != null)
                    { if (closing && name.Equals(raw, StringComparison.OrdinalIgnoreCase)) raw = null; continue; }
                    if (!closing && (name.Equals("script", StringComparison.OrdinalIgnoreCase) || name.Equals("style", StringComparison.OrdinalIgnoreCase)))
                    { raw = name; continue; }
                    if (name.Equals("head", StringComparison.OrdinalIgnoreCase))
                    { if (closing) break; headEnd = tag.Index + tag.Length; }
                    if (headEnd < 0 || closing || !name.Equals("meta", StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (Match attribute in Attributes.Matches(tag.Groups["attributes"].Value))
                        if (attribute.Groups["name"].Value.Equals("name", StringComparison.OrdinalIgnoreCase) &&
                            attribute.Groups["value"].Value.Equals("color-scheme", StringComparison.OrdinalIgnoreCase))
                            headEnd = -2;
                    if (headEnd == -2) break; // Explicit application policy wins, including light-only.
                }
                var newline = html.Contains("\r\n") ? "\r\n" : "\n";
                var originalHtml = html;
                if (headEnd >= 0)
                    html = html.Insert(headEnd, newline + "    <meta name=\"color-scheme\" content=\"" + ColorScheme + "\">");
                if (EnableLoadingScreen) html = AddLoadingScreen(html);
                if (html == originalHtml) continue;
                var root = Path.GetFullPath(Path.Combine(OutputDirectory, "wwwroot"));
                Directory.CreateDirectory(root);
                var output = Path.Combine(root, "index.html");
                if (!File.Exists(output) || File.ReadAllText(output) != html)
                    File.WriteAllText(output, html, new UTF8Encoding(false));
                var item = new TaskItem(source) { ItemSpec = output };
                item.SetMetadata("Link", "wwwroot/index.html");
                item.SetMetadata("TargetPath", "wwwroot/index.html");
                item.SetMetadata("ContentRoot", root + Path.DirectorySeparatorChar);
                originals.Add(source); generated.Add(item);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            { Log.LogErrorFromException(error, true); }
        }
        Originals = originals.ToArray(); Generated = generated.ToArray();
        return !Log.HasLoggedErrors;
    }

    private string AddLoadingScreen(string html)
    {
        var bodyStart = -1; var custom = false; string raw = null;
        foreach (Match tag in Tags.Matches(html))
        {
            var name = tag.Groups["tag"].Value; var closing = tag.Groups["close"].Success;
            if (raw != null) { if (closing && name.Equals(raw, StringComparison.OrdinalIgnoreCase)) raw = null; continue; }
            if (closing) continue;
            if (name.Equals("script", StringComparison.OrdinalIgnoreCase) || name.Equals("style", StringComparison.OrdinalIgnoreCase)) { raw = name; continue; }
            if (name.Equals("body", StringComparison.OrdinalIgnoreCase)) bodyStart = tag.Index + tag.Length;
            foreach (Match attribute in Attributes.Matches(tag.Groups["attributes"].Value))
                if (attribute.Groups["name"].Value.Equals("id", StringComparison.OrdinalIgnoreCase) && attribute.Groups["value"].Value == "mxui-startup-screen") custom = true;
        }
        if (bodyStart < 0 || html.Contains("data-mxui-startup-bootstrap")) return html;
        var markup = custom ? "" :
            "<style>html{background:Canvas;color:CanvasText}#mxui-startup-screen{position:fixed;inset:0;z-index:2147483646;display:flex;align-items:center;justify-content:center;gap:16px;background:var(--mxui-loading-background,Canvas);color:var(--mxui-loading-foreground,CanvasText);font:14px system-ui,sans-serif}#mxui-startup-screen .mxui-loading-spinner{width:24px;height:24px;border:3px solid currentColor;border-right-color:transparent;border-radius:50%;animation:mxui-loading-spin 1s linear infinite;will-change:transform}@keyframes mxui-loading-spin{to{transform:rotate(360deg)}}@media(prefers-reduced-motion:reduce){#mxui-startup-screen .mxui-loading-spinner{animation:none}}</style>" +
            "<div id=\"mxui-startup-screen\" role=\"status\" aria-live=\"polite\"><span class=\"mxui-loading-spinner\" aria-hidden=\"true\"></span><span data-mxui-loading-status>" + System.Net.WebUtility.HtmlEncode(LoadingText) + "</span></div>";
        // Native DOM and every drawing backend report readiness through the same
        // document event. No timeout pretends that application startup succeeded.
        const string bootstrap = @"<script data-mxui-startup-bootstrap>(()=>{
const screen=()=>document.getElementById('mxui-startup-screen');
const fail=event=>{const text=screen()?.querySelector('[data-mxui-loading-status]');if(text)text.textContent='Unable to start application: '+String(event.message||event.reason?.message||event.reason||'resource loading failed').slice(0,400);};
const complete=()=>{screen()?.remove();document.removeEventListener('mxui:first-frame',complete);document.removeEventListener('mxui:application-ready',nativeReady);window.removeEventListener('error',fail);window.removeEventListener('unhandledrejection',fail);performance.mark('mxui:first-frame');};
const nativeReady=()=>{performance.mark('mxui:application-ready');if(!document.querySelector('canvas[data-mxui-render-surface]'))requestAnimationFrame(()=>requestAnimationFrame(complete));};
performance.mark('mxui:startup-document');document.addEventListener('mxui:first-frame',complete);document.addEventListener('mxui:application-ready',nativeReady);window.addEventListener('error',fail);window.addEventListener('unhandledrejection',fail);
})();</script>";
        return html.Insert(bodyStart, markup + bootstrap);
    }
}
