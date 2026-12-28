namespace MicroSugar.Mxui.DrawControls;

/// <summary>Which dimensions of a query container style queries read (standard ContainerSizing).</summary>
public enum ContainerSizing
{
    /// <summary>Not a query container.</summary>
    Normal,
    /// <summary>Queries read the container width.</summary>
    Width,
    /// <summary>Queries read the container height.</summary>
    Height,
    /// <summary>Queries read both dimensions.</summary>
    WidthAndHeight
}

/// <summary>Comparison of a style query (standard StyleQueryComparisonOperator).</summary>
public enum StyleQueryComparisonOperator
{
    /// <summary>No comparison: the query never matches.</summary>
    None,
    Equals,
    LessThan,
    GreaterThan,
    LessThanOrEquals,
    GreaterThanOrEquals
}
