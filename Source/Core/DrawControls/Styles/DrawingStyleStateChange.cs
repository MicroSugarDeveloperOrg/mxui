namespace MicroSugar.Mxui.DrawControls;

/// <summary>A known pseudo-state change; other style inputs use ordinary notifications.</summary>
internal sealed class DrawingStyleStateChange(string[] previous, string[] current) : EventArgs
{
    internal IReadOnlyCollection<string> Previous => previous;
    internal bool Changes(string state) => previous.Contains(state) != current.Contains(state);
}
