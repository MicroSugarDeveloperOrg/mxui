namespace MicroSugar.Mxui.DrawControls;

/// <summary>How far a border's background extends relative to its stroke (standard BackgroundSizing). Mxui's default
/// is OuterBorderEdge (the background has always filled under the border); InnerBorderEdge stops at the inner edge of
/// the stroke, CenterBorder at its middle.</summary>
public enum BackgroundSizing { InnerBorderEdge, OuterBorderEdge, CenterBorder }
