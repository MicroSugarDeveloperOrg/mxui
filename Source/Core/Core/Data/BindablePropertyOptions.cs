namespace MicroSugar.Mxui.Data;

/// <summary>Declarative property behavior used by layout, rendering and inheritance.</summary>
[Flags]
public enum BindablePropertyOptions
{
    None = 0,
    Inherits = 1 << 0,
    AffectsMeasure = 1 << 1,
    AffectsArrange = 1 << 2,
    AffectsRender = 1 << 3,
    AffectsParentMeasure = 1 << 4,
    AffectsParentArrange = 1 << 5,
    /// <summary>Invalidates cached subtree input policy before committed-value notifications.</summary>
    AffectsInputPolicy = 1 << 6,
    /// <summary>Use with AffectsMeasure for text data whose applied drawing template owns its measurement.</summary>
    MeasureInTemplate = 1 << 7,
}

