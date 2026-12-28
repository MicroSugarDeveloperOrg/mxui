namespace MicroSugar.Mxui.DrawControls;

/// <summary>How a scroll viewer comes to rest relative to its content's snap points (standard SnapPointsType).</summary>
public enum SnapPointsType
{
    /// <summary>No snapping (default).</summary>
    None,
    /// <summary>Scrolling comes to rest on the snap point nearest to where it would stop.</summary>
    Mandatory,
    /// <summary>Scrolling moves at most one snap point per gesture or wheel step.</summary>
    MandatorySingle,
}

/// <summary>Which edge of an item is a snap point and the matching edge of the viewport (standard SnapPointsAlignment).</summary>
public enum SnapPointsAlignment { Near, Center, Far }

/// <summary>Content that supplies scroll snap points (standard IScrollSnapPointsInfo). Positions are in the
/// implementing element's own coordinates along the axis.</summary>
public interface IDrawingScrollSnapPointsInfo
{
    /// <summary>Snap points are evenly spaced along the horizontal axis (see <see cref="GetRegularSnapPoints"/>).</summary>
    bool AreHorizontalSnapPointsRegular { get; }
    /// <summary>Snap points are evenly spaced along the vertical axis (see <see cref="GetRegularSnapPoints"/>).</summary>
    bool AreVerticalSnapPointsRegular { get; }
    /// <summary>The snap points along <paramref name="orientation"/>, ascending.</summary>
    IReadOnlyList<double> GetIrregularSnapPoints(Orientation orientation, SnapPointsAlignment alignment);
    /// <summary>The spacing of regular snap points; <paramref name="offset"/> is the first point.</summary>
    double GetRegularSnapPoints(Orientation orientation, SnapPointsAlignment alignment, out double offset);
    event EventHandler? HorizontalSnapPointsChanged;
    event EventHandler? VerticalSnapPointsChanged;
}
