namespace MicroSugar.Mxui.DrawControls;

public enum BadgeSize { Default, Small }
public enum BadgeStatus { None, Default, Success, Processing, Error, Warning }
public enum BadgeRibbonPlacement { Start, End }

/// <summary>Skin-independent badge data for templates and custom layout implementations.</summary>
public interface IDrawingBadge : IDrawingContentControl
{
    int? Count { get; set; }
    int OverflowCount { get; set; }
    bool ShowZero { get; set; }
    bool Dot { get; set; }
    BadgeStatus Status { get; set; }
    BadgeSize Size { get; set; }
    string? Text { get; set; }
    Point Offset { get; set; }
    string DisplayCount { get; }
    bool IsIndicatorVisible { get; }
    bool IsDot { get; }
}

/// <summary>Skin-independent ribbon data; logical placement follows the layout's flow direction.</summary>
public interface IDrawingBadgeRibbon : IDrawingContentControl
{
    string? Text { get; set; }
    BadgeRibbonPlacement Placement { get; set; }
}
