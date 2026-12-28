namespace MicroSugar.Mxui;

/// <summary>Application-wide optional drawing appearance capabilities. All are enabled by default.</summary>
public interface IDrawingVisualPolicyHost
{
    bool DrawingRoundedCornersEnabled { get; set; }
    bool DrawingEffectsEnabled { get; set; }
    event EventHandler? DrawingVisualPolicyChanged;
}

public sealed class DrawingVisualConfiguration : IApplicationBuilderExtension
{
    public bool RoundedCornersEnabled { get; set; } = true;
    public bool EffectsEnabled { get; set; } = true;
    public Action<ApplicationExtensionContext> Compile()
    {
        var corners = RoundedCornersEnabled;
        var effects = EffectsEnabled;
        return context =>
        {
            if (context.Application is not IDrawingVisualPolicyHost host) return;
            host.DrawingRoundedCornersEnabled = corners;
            host.DrawingEffectsEnabled = effects;
        };
    }
}
