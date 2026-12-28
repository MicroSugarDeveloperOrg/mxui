namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional sequential keyboard navigation policy. False does not prevent
/// pointer, programmatic or accessibility focus. Unknown implementations remain tab stops.</summary>
public interface IDrawingTabStop
{
    bool IsTabStop { get; }
}

/// <summary>Optional logical tab stops within one focusable element (for example the two endpoints of a range).</summary>
public interface IDrawingSequentialFocusNavigation
{
    bool MoveFocusWithin(bool reverse);
    void EnterSequentialFocus(bool reverse);
}

/// <summary>A composite keyboard scope whose children are traversed with arrows.
/// Tab leaves the whole scope; pointer, explicit and accessibility focus stay independent.</summary>
public interface IDrawingSequentialFocusScope : IDrawingElement
{
    void LeaveSequentialFocusScope();
}
