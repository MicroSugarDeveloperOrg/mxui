namespace MicroSugar.Mxui.DrawControls;

/// <summary>Opt-in audit contract for style packages whose passive element appearance is
/// fully represented by registered immutable selector/setter IR and resources. Attach must
/// not add hidden per-item behavior. Unmarked packages retain their ordinary factories.</summary>
public interface IDrawingPassiveLayoutStyle : IDrawingStyle { }
