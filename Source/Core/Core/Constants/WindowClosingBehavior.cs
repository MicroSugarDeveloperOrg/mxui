namespace MicroSugar.Mxui;

/// <summary>How closing an owner treats its owned windows (standard WindowClosingBehavior).</summary>
public enum WindowClosingBehavior
{
    /// <summary>Owned windows are asked too (their Closing is raised); any refusal keeps the owner open.</summary>
    OwnerAndChildWindows,
    /// <summary>Only the owner is asked; owned windows then close without raising Closing.</summary>
    OwnerWindowOnly
}
