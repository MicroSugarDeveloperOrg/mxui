namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// A leaf element that hosts inline children within its own bounds (a text block's InlineUIContainer elements). Unlike a
/// panel it is still hit-tested and culled as a leaf: empty space inside it is its own, and its children never draw
/// outside it.
/// </summary>
internal interface IDrawingInlineChildHost : IDrawingContainer { }
