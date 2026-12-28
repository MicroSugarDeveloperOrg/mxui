namespace MicroSugar.Mxui;

/// <summary>Optional policy for a native drawing popup with a separate activation window.</summary>
public interface IPopupOwnerFocusPolicy
{
    /// <summary>Whether native focus is temporarily on the placement surface, where normal
    /// pointer and keyboard light dismiss still apply.</summary>
    bool KeepOpenWhileOwnerFocused { get; }
}
