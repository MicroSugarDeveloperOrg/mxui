namespace MicroSugar.Mxui.DrawControls;

/// <summary>Ordered borrowed children with reference-identity membership. Maintain a single parent per relationship,
/// reject cycles and roots, and notify ancestry/invalidation after committing each mutation.
/// Visual removal releases drawing resources; logical-only removal does not. Neither disposes the element.</summary>
public interface IDrawingElementCollection : IList<IDrawingElement> { }
