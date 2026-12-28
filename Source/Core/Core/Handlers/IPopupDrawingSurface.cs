namespace MicroSugar.Mxui;

/// <summary>A popup containing one framework drawing surface. When transparency is enabled,
/// native chrome must not add an opaque background. Native child-control composition is not promised.</summary>
public interface IPopupDrawingSurface : MicroSugar.Mxui.DrawControls.IDrawingNativePopupTransparency { }
