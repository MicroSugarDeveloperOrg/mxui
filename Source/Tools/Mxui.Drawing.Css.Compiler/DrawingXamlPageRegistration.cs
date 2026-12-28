namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Typed page entry points. Runtime development APIs are excluded without their opt-in symbol.</summary>
internal static class DrawingXamlPageRegistration
{
    internal static string FactoryMembers(string ns, string name, string root) => $$"""
        public static {{root}} Create() => CreateCore(null);
        public static {{root}} CreateInitialized(global::System.Action<{{root}}> initialize) => CreateCore(initialize);
        public static {{root}} CreateWithContext<TViewModel>(TViewModel viewModel,
            global::System.Action<{{root}}, TViewModel>? initialize = null) =>
            CreateCore(page => { page.DataContext = viewModel; initialize?.Invoke(page, viewModel); });
    #if MXUI_HOT_RELOAD
        public static global::System.IDisposable RegisterHotReload(
            global::MicroSugar.Mxui.HotReload.HotReloadService reload,
            global::MicroSugar.Mxui.DrawControls.DrawingDecorator host,
            global::System.Action<{{root}}>? initialize = null, string? key = null) =>
            reload.RegisterView(key ?? {{DrawingCssCompiler.Quote(ns + "." + name)}}, host, () => CreateCore(initialize));
        public static global::System.IDisposable RegisterHotReload<TViewModel>(
            global::MicroSugar.Mxui.HotReload.HotReloadService reload,
            global::MicroSugar.Mxui.DrawControls.DrawingDecorator host, TViewModel viewModel,
            global::System.Action<{{root}}, TViewModel>? initialize = null, string? key = null) =>
            reload.RegisterView(key ?? {{DrawingCssCompiler.Quote(ns + "." + name)}}, host, () => CreateWithContext(viewModel, initialize));
    #endif

    """;

    // Existing code-behind pages can have required constructor arguments. Do not assume a default constructor.
    internal static string CodeBehindMembers(string ns, string name) => $$"""
    #if MXUI_HOT_RELOAD
        public static global::System.IDisposable RegisterHotReload(
            global::MicroSugar.Mxui.HotReload.HotReloadService reload,
            global::MicroSugar.Mxui.DrawControls.DrawingDecorator host,
            global::System.Func<{{name}}> create, string? key = null) =>
            reload.RegisterView(key ?? {{DrawingCssCompiler.Quote(ns + "." + name)}}, host, create);
    #endif

    """;
}
