namespace MicroSugar.Mxui.DrawControls;

/// <summary>The visual root and isolated names of one template instance.</summary>
public sealed class DrawingTemplateAppliedEventArgs : EventArgs
{
    public IDrawingElement Root { get; }
    public DrawingNameScope NameScope { get; }
    public DrawingTemplateAppliedEventArgs(IDrawingElement root, DrawingNameScope nameScope)
    {
        Root = root ?? throw new ArgumentNullException(nameof(root));
        NameScope = nameScope ?? throw new ArgumentNullException(nameof(nameScope));
    }
}
