using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

public static class DomRenderRegistration
{
    /// <summary>Explicit retained DOM backend with real native containers for compatible
    /// DrawingButton controls and native plain-text editors. Existing Drawing templates,
    /// styles, bindings and layout remain authoritative; unsupported controls keep their
    /// DOM drawing presentation. Custom Drawing elements participate in scene clipping,
    /// hit testing and z-order through their ordinary drawing and input contracts.
    /// DOM backend registration retains the application's selected render mode.</summary>
    public static ApplicationBuilder UseDomRender(this ApplicationBuilder builder,
        string moduleUrl = "/Mxui.Wasm.Render.Dom/dom.js",
        string surfaceModuleUrl = "/Mxui.Wasm.Render/render.js")
        => builder.UseDomRender(true, moduleUrl, surfaceModuleUrl);

    /// <summary>Select ordinary Drawing factories or eligible passive CSS data-template
    /// layouts for this DOM backend. Native button/editor presentation is unchanged.</summary>
    public static ApplicationBuilder UseDomRender(this ApplicationBuilder builder, bool enableDataTemplateLayout,
        string moduleUrl = "/Mxui.Wasm.Render.Dom/dom.js",
        string surfaceModuleUrl = "/Mxui.Wasm.Render/render.js")
        => builder.UseDomRender(enableDataTemplateLayout, true, moduleUrl, surfaceModuleUrl);

    /// <summary>Independently negotiate data/control-template layouts; unsupported templates retain their factories.</summary>
    public static ApplicationBuilder UseDomRender(this ApplicationBuilder builder, bool enableDataTemplateLayout, bool enableControlTemplateLayout,
        string moduleUrl = "/Mxui.Wasm.Render.Dom/dom.js",
        string surfaceModuleUrl = "/Mxui.Wasm.Render/render.js")
        => builder.UseDomRender(enableDataTemplateLayout, enableControlTemplateLayout, true, moduleUrl, surfaceModuleUrl);

    /// <summary>Independently select vertical native scroll viewports. Input routing and Drawing virtualization remain shared.</summary>
    public static ApplicationBuilder UseDomRender(this ApplicationBuilder builder, bool enableDataTemplateLayout, bool enableControlTemplateLayout,
        bool enableNativeScroll, string moduleUrl = "/Mxui.Wasm.Render.Dom/dom.js",
        string surfaceModuleUrl = "/Mxui.Wasm.Render/render.js")
        => builder.UseWasmRenderModule(surfaceModuleUrl).UseRender(options =>
        {
            options.Dom = true;
            options.Register(new RenderBackendRegistration("Wasm:Dom:" + moduleUrl + (enableDataTemplateLayout ? "" : ":FactoryLayout") + (enableControlTemplateLayout ? "" : ":ControlFactoryLayout") + (enableNativeScroll ? "" : ":DrawingScroll"), RenderDrawingMode.Dom,
                _ => new WasmRenderSurfaceHost(new DomPresentation(enableDataTemplateLayout, enableControlTemplateLayout, enableNativeScroll)), null,
                new ApplicationInitialization("Mxui.Wasm.Dom",
                    async (_, token) => { await JSHost.ImportAsync(WasmDrawingInterop.Module, moduleUrl, token); },
                    configurationKey: moduleUrl, dependencies: [WasmRenderRegistration.SurfaceInitializationKey]))
                { SupportsDataTemplateLayout = enableDataTemplateLayout, SupportsControlTemplateLayout = enableControlTemplateLayout });
        });
}
