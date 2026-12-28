namespace MicroSugar.Mxui.DrawControls;

/// <summary>Apply edits received from a masked accessibility proxy without copying mask characters into the document.</summary>
public interface IDrawingProtectedTextTarget
{
    bool SetMaskedSemanticText(string value, int? caret = null);
}
