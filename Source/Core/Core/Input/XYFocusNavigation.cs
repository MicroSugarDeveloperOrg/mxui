namespace MicroSugar.Mxui.Input;

/// <summary>Input kinds that move focus directionally (standard XYFocusNavigationModes).</summary>
[Flags]
public enum XYFocusNavigationModes
{
    /// <summary>No directional focus navigation.</summary>
    Disabled = 0,
    /// <summary>Arrow keys.</summary>
    Keyboard = 1,
    /// <summary>Gamepad direction pad (delivered by platforms as arrow keys).</summary>
    Gamepad = 2,
    /// <summary>Remote control direction keys (delivered by platforms as arrow keys).</summary>
    Remote = 4,
    /// <summary>All input kinds.</summary>
    Enabled = Keyboard | Gamepad | Remote
}

/// <summary>How the next element in a direction is chosen (standard XYFocusNavigationStrategy).</summary>
public enum XYFocusNavigationStrategy
{
    /// <summary>Projection, falling back to NavigationDirectionDistance when nothing overlaps.</summary>
    Auto,
    /// <summary>The nearest element whose span across the direction overlaps the focused element.</summary>
    Projection,
    /// <summary>The nearest element along the direction, with distance across it weighted in.</summary>
    NavigationDirectionDistance,
    /// <summary>The element with the smallest rectilinear (Manhattan) distance between the nearest edges.</summary>
    RectilinearDistance
}
