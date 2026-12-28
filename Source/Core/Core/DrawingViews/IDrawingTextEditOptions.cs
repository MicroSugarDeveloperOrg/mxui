namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional editing policy; password protection is independent of visual reveal.</summary>
public interface IDrawingTextEditOptions
{
    bool IsPassword { get; set; }
    bool IsPasswordRevealed { get; set; }
    char PasswordChar { get; set; }
    bool UndoGroupingEnabled { get; set; }
    double UndoGroupingInterval { get; set; }
}
