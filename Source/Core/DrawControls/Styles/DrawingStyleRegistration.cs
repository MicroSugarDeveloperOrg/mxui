using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Named, statically registered application styles. A repeated key replaces its factory.</summary>
public sealed class DrawingStyleConfiguration : IApplicationBuilderExtension
{
    private readonly Dictionary<string, Func<IMxuiApplication, IDrawingStyle>> _styles = new(StringComparer.Ordinal);
    public void Register(string key, Func<IMxuiApplication, IDrawingStyle> factory)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A style key is required.", nameof(key));
        _styles[key] = factory ?? throw new ArgumentNullException(nameof(factory));
    }
    public Action<ApplicationExtensionContext> Compile()
    {
        var factories = _styles.ToArray();
        return context =>
        {
            var styles = new Dictionary<string, IDrawingStyle>(StringComparer.Ordinal);
            foreach (var item in factories)
            {
                using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Factory.Create", item.Key);
                var style = item.Value(context.Application) ?? throw new InvalidOperationException("Style factory returned null.");
                styles.Add(item.Key, style); context.Application.Styles.Add(style);
            }
            DrawingStyleRegistration.Register(context.Application, styles);
        };
    }
}

public static class DrawingStyleRegistration
{
    private static readonly ConditionalWeakTable<IMxuiApplication, Dictionary<string, IDrawingStyle>> Styles = new();
    internal static void Register(IMxuiApplication app, Dictionary<string, IDrawingStyle> styles) => Styles.Add(app, styles);
    public static ApplicationBuilder UseDrawingStyles(this ApplicationBuilder builder, Action<DrawingStyleConfiguration> configure)
        => (builder ?? throw new ArgumentNullException(nameof(builder))).UseExtension(configure);
    public static TStyle GetDrawingStyle<TStyle>(this IMxuiApplication app, string key) where TStyle : class, IDrawingStyle
        => Styles.TryGetValue(app, out var styles) && styles.TryGetValue(key, out var style) && style is TStyle typed
            ? typed : throw new InvalidOperationException($"Drawing style '{key}' is not registered with the requested type.");
}
