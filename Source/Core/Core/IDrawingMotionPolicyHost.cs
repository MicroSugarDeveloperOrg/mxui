namespace MicroSugar.Mxui;

/// <summary>Application-wide drawing animation policy. Functional clocks and timers are unaffected.</summary>
public interface IDrawingMotionPolicyHost
{
    bool DrawingAnimationsEnabled { get; set; }
    event EventHandler? DrawingAnimationsEnabledChanged;
}

public sealed class DrawingMotionConfiguration : IApplicationBuilderExtension
{
    public bool Enabled { get; set; } = true;
    public Action<ApplicationExtensionContext> Compile()
    {
        var enabled = Enabled;
        return context => { if (context.Application is IDrawingMotionPolicyHost host) host.DrawingAnimationsEnabled = enabled; };
    }
}
