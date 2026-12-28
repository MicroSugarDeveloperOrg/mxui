namespace MicroSugar.Mxui.DrawControls;

/// <summary>Which accessibility views include an element (standard AccessibilityView).</summary>
public enum AccessibilityView
{
    /// <summary>The element's normal semantics.</summary>
    Default,
    /// <summary>Raw view only: the element is left out of the accessibility tree; its children take its place.</summary>
    Raw,
    /// <summary>Control view (Mxui's tree is the control view).</summary>
    Control,
    /// <summary>Content view (Mxui's tree is the control view, which contains the content).</summary>
    Content
}

/// <summary>How changes to an element are announced (standard AutomationLiveSetting).</summary>
public enum AutomationLiveSetting
{
    /// <summary>No announcement.</summary>
    Off,
    /// <summary>Name changes are announced when the screen reader is idle.</summary>
    Polite,
    /// <summary>Name changes are announced immediately where the platform distinguishes urgency (polite otherwise).</summary>
    Assertive
}

/// <summary>How the off-screen state of an element is decided (standard IsOffscreenBehavior).</summary>
public enum IsOffscreenBehavior
{
    /// <summary>Off screen when no part of it is visible within its clipped ancestors and the surface.</summary>
    Default,
    /// <summary>Always reported on screen.</summary>
    Onscreen,
    /// <summary>Always reported off screen.</summary>
    Offscreen,
    /// <summary>Off screen when its clipped bounds are empty (the same test as Default in Mxui).</summary>
    FromClip
}

/// <summary>Optional standard AutomationProperties settings of a semantic element.</summary>
public interface IDrawingSemanticAutomation
{
    AccessibilityView AccessibilityView { get; }
    AutomationLiveSetting LiveSetting { get; }
    IsOffscreenBehavior IsOffscreenBehavior { get; }
    /// <summary>The element's standard AutomationProperties, or null when none is set.</summary>
    DrawingSemanticAutomationInfo? AutomationInfo { get; }
}

/// <summary>Control type an element reports to assistive technology (standard AutomationControlType).</summary>
public enum AutomationControlType
{
    None, Button, Calendar, CheckBox, ComboBox, ComboBoxItem, Edit, Hyperlink, Image, ListItem, List, Menu, MenuBar, MenuItem,
    ProgressBar, RadioButton, ScrollBar, Slider, Spinner, StatusBar, Tab, TabItem, Text, ToolBar, ToolTip, Tree, TreeItem, Custom,
    Group, Thumb, DataGrid, DataItem, Document, SplitButton, Window, Pane, Header, HeaderItem, Table, TitleBar, Separator, Expander,
    ScrollViewer
}

/// <summary>Landmark (page region) an element marks (standard AutomationLandmarkType).</summary>
public enum AutomationLandmarkType { Banner, Complementary, ContentInfo, Region, Form, Main, Navigation, Search }

/// <summary>Standard AutomationProperties values of one element, as set (null / default when unset). The semantic bridge
/// applies Name, PositionInSet and SizeOfSet to the node and passes the rest to the platform accessibility trees.</summary>
public sealed record DrawingSemanticAutomationInfo
{
    public string? Name { get; init; }
    public string? HelpText { get; init; }
    public string? AutomationId { get; init; }
    public string? AcceleratorKey { get; init; }
    public string? AccessKey { get; init; }
    public string? ItemStatus { get; init; }
    public string? ItemType { get; init; }
    public string? ClassName { get; init; }
    /// <summary>The labelling element (in the info an element provides).</summary>
    public IDrawingElement? LabeledBy { get; init; }
    /// <summary>The labelling element's semantic node id (in a node's info; 0 when it has none).</summary>
    public int LabeledById { get; init; }
    /// <summary>Heading level 1-9; 0 is not a heading.</summary>
    public int HeadingLevel { get; init; }
    public AutomationLandmarkType? LandmarkType { get; init; }
    public AutomationControlType? ControlType { get; init; }
    public bool? IsControlElement { get; init; }
    public bool IsColumnHeader { get; init; }
    public bool IsRowHeader { get; init; }
    public bool IsRequiredForForm { get; init; }
    public int PositionInSet { get; init; }
    public int SizeOfSet { get; init; }
}
