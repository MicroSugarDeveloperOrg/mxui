using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard AutomationProperties settings for drawing elements (AccessibilityView, LiveSetting,
/// IsOffscreenBehavior). The semantic bridge applies them on every platform's accessibility tree.</summary>
public static class DrawingAutomation
{
    public static readonly BindableProperty<DrawingElement, AccessibilityView> AccessibilityViewProperty =
        BindableProperty<DrawingElement, AccessibilityView>.CreateAttached(typeof(DrawingAutomation), "AccessibilityView", AccessibilityView.Default,
            validateValue: static (_, value) => value is >= AccessibilityView.Default and <= AccessibilityView.Content,
            propertyChanged: static (element, _, _) => element.InvalidateVisual());
    public static AccessibilityView GetAccessibilityView(DrawingElement element) => element.GetValue(AccessibilityViewProperty);
    public static void SetAccessibilityView(DrawingElement element, AccessibilityView value) => element.SetValue(AccessibilityViewProperty, value);

    public static readonly BindableProperty<DrawingElement, AutomationLiveSetting> LiveSettingProperty =
        BindableProperty<DrawingElement, AutomationLiveSetting>.CreateAttached(typeof(DrawingAutomation), "LiveSetting", AutomationLiveSetting.Off,
            validateValue: static (_, value) => value is >= AutomationLiveSetting.Off and <= AutomationLiveSetting.Assertive,
            propertyChanged: static (element, _, _) => element.InvalidateVisual());
    public static AutomationLiveSetting GetLiveSetting(DrawingElement element) => element.GetValue(LiveSettingProperty);
    public static void SetLiveSetting(DrawingElement element, AutomationLiveSetting value) => element.SetValue(LiveSettingProperty, value);

    public static readonly BindableProperty<DrawingElement, IsOffscreenBehavior> IsOffscreenBehaviorProperty =
        BindableProperty<DrawingElement, IsOffscreenBehavior>.CreateAttached(typeof(DrawingAutomation), "IsOffscreenBehavior", IsOffscreenBehavior.Default,
            validateValue: static (_, value) => value is >= IsOffscreenBehavior.Default and <= IsOffscreenBehavior.FromClip,
            propertyChanged: static (element, _, _) => element.InvalidateVisual());
    public static IsOffscreenBehavior GetIsOffscreenBehavior(DrawingElement element) => element.GetValue(IsOffscreenBehaviorProperty);
    public static void SetIsOffscreenBehavior(DrawingElement element, IsOffscreenBehavior value) => element.SetValue(IsOffscreenBehaviorProperty, value);

    // Standard AutomationProperties (names, descriptions, relations, structure). Unset values leave the control's own semantics.
    public static readonly BindableProperty<DrawingElement, string?> NameProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(DrawingAutomation), "AutomationName", null,
            propertyChanged: static (element, _, _) => Changed(element));
    public static string? GetName(DrawingElement element) => element.GetValue(NameProperty);
    public static void SetName(DrawingElement element, string? value) => element.SetValue(NameProperty, value);
    public static readonly BindableProperty<DrawingElement, string?> HelpTextProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(DrawingAutomation), "AutomationHelpText", null,
            propertyChanged: static (element, _, _) => Changed(element));
    public static string? GetHelpText(DrawingElement element) => element.GetValue(HelpTextProperty);
    public static void SetHelpText(DrawingElement element, string? value) => element.SetValue(HelpTextProperty, value);
    public static readonly BindableProperty<DrawingElement, string?> AutomationIdProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(DrawingAutomation), "AutomationAutomationId", null,
            propertyChanged: static (element, _, _) => Changed(element));
    public static string? GetAutomationId(DrawingElement element) => element.GetValue(AutomationIdProperty);
    public static void SetAutomationId(DrawingElement element, string? value) => element.SetValue(AutomationIdProperty, value);
    public static readonly BindableProperty<DrawingElement, string?> AcceleratorKeyProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(DrawingAutomation), "AutomationAcceleratorKey", null,
            propertyChanged: static (element, _, _) => Changed(element));
    public static string? GetAcceleratorKey(DrawingElement element) => element.GetValue(AcceleratorKeyProperty);
    public static void SetAcceleratorKey(DrawingElement element, string? value) => element.SetValue(AcceleratorKeyProperty, value);
    public static readonly BindableProperty<DrawingElement, string?> AccessKeyProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(DrawingAutomation), "AutomationAccessKey", null,
            propertyChanged: static (element, _, _) => Changed(element));
    public static string? GetAccessKey(DrawingElement element) => element.GetValue(AccessKeyProperty);
    public static void SetAccessKey(DrawingElement element, string? value) => element.SetValue(AccessKeyProperty, value);
    public static readonly BindableProperty<DrawingElement, string?> ItemStatusProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(DrawingAutomation), "AutomationItemStatus", null,
            propertyChanged: static (element, _, _) => Changed(element));
    public static string? GetItemStatus(DrawingElement element) => element.GetValue(ItemStatusProperty);
    public static void SetItemStatus(DrawingElement element, string? value) => element.SetValue(ItemStatusProperty, value);
    public static readonly BindableProperty<DrawingElement, string?> ItemTypeProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(DrawingAutomation), "AutomationItemType", null,
            propertyChanged: static (element, _, _) => Changed(element));
    public static string? GetItemType(DrawingElement element) => element.GetValue(ItemTypeProperty);
    public static void SetItemType(DrawingElement element, string? value) => element.SetValue(ItemTypeProperty, value);
    public static readonly BindableProperty<DrawingElement, string?> ClassNameOverrideProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(DrawingAutomation), "AutomationClassNameOverride", null,
            propertyChanged: static (element, _, _) => Changed(element));
    public static string? GetClassNameOverride(DrawingElement element) => element.GetValue(ClassNameOverrideProperty);
    public static void SetClassNameOverride(DrawingElement element, string? value) => element.SetValue(ClassNameOverrideProperty, value);
    public static readonly BindableProperty<DrawingElement, IDrawingElement?> LabeledByProperty =
        BindableProperty<DrawingElement, IDrawingElement?>.CreateAttached(typeof(DrawingAutomation), "AutomationLabeledBy", null,
            propertyChanged: static (element, _, _) => Changed(element));
    public static IDrawingElement? GetLabeledBy(DrawingElement element) => element.GetValue(LabeledByProperty);
    public static void SetLabeledBy(DrawingElement element, IDrawingElement? value) => element.SetValue(LabeledByProperty, value);
    public static readonly BindableProperty<DrawingElement, int> HeadingLevelProperty =
        BindableProperty<DrawingElement, int>.CreateAttached(typeof(DrawingAutomation), "AutomationHeadingLevel", 0, validateValue: static (_, value) => value is >= 0 and <= 9,
            propertyChanged: static (element, _, _) => Changed(element));
    public static int GetHeadingLevel(DrawingElement element) => element.GetValue(HeadingLevelProperty);
    public static void SetHeadingLevel(DrawingElement element, int value) => element.SetValue(HeadingLevelProperty, value);
    public static readonly BindableProperty<DrawingElement, AutomationLandmarkType?> LandmarkTypeProperty =
        BindableProperty<DrawingElement, AutomationLandmarkType?>.CreateAttached(typeof(DrawingAutomation), "AutomationLandmarkType", null, validateValue: static (_, value) => value is null or (>= AutomationLandmarkType.Banner and <= AutomationLandmarkType.Search),
            propertyChanged: static (element, _, _) => Changed(element));
    public static AutomationLandmarkType? GetLandmarkType(DrawingElement element) => element.GetValue(LandmarkTypeProperty);
    public static void SetLandmarkType(DrawingElement element, AutomationLandmarkType? value) => element.SetValue(LandmarkTypeProperty, value);
    public static readonly BindableProperty<DrawingElement, AutomationControlType?> ControlTypeOverrideProperty =
        BindableProperty<DrawingElement, AutomationControlType?>.CreateAttached(typeof(DrawingAutomation), "AutomationControlTypeOverride", null, validateValue: static (_, value) => value is null or (>= AutomationControlType.None and <= AutomationControlType.ScrollViewer),
            propertyChanged: static (element, _, _) => Changed(element));
    public static AutomationControlType? GetControlTypeOverride(DrawingElement element) => element.GetValue(ControlTypeOverrideProperty);
    public static void SetControlTypeOverride(DrawingElement element, AutomationControlType? value) => element.SetValue(ControlTypeOverrideProperty, value);
    public static readonly BindableProperty<DrawingElement, bool?> IsControlElementOverrideProperty =
        BindableProperty<DrawingElement, bool?>.CreateAttached(typeof(DrawingAutomation), "AutomationIsControlElementOverride", null,
            propertyChanged: static (element, _, _) => Changed(element));
    public static bool? GetIsControlElementOverride(DrawingElement element) => element.GetValue(IsControlElementOverrideProperty);
    public static void SetIsControlElementOverride(DrawingElement element, bool? value) => element.SetValue(IsControlElementOverrideProperty, value);
    public static readonly BindableProperty<DrawingElement, bool> IsColumnHeaderProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingAutomation), "AutomationIsColumnHeader", false,
            propertyChanged: static (element, _, _) => Changed(element));
    public static bool GetIsColumnHeader(DrawingElement element) => element.GetValue(IsColumnHeaderProperty);
    public static void SetIsColumnHeader(DrawingElement element, bool value) => element.SetValue(IsColumnHeaderProperty, value);
    public static readonly BindableProperty<DrawingElement, bool> IsRowHeaderProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingAutomation), "AutomationIsRowHeader", false,
            propertyChanged: static (element, _, _) => Changed(element));
    public static bool GetIsRowHeader(DrawingElement element) => element.GetValue(IsRowHeaderProperty);
    public static void SetIsRowHeader(DrawingElement element, bool value) => element.SetValue(IsRowHeaderProperty, value);
    public static readonly BindableProperty<DrawingElement, bool> IsRequiredForFormProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingAutomation), "AutomationIsRequiredForForm", false,
            propertyChanged: static (element, _, _) => Changed(element));
    public static bool GetIsRequiredForForm(DrawingElement element) => element.GetValue(IsRequiredForFormProperty);
    public static void SetIsRequiredForForm(DrawingElement element, bool value) => element.SetValue(IsRequiredForFormProperty, value);
    public static readonly BindableProperty<DrawingElement, int> PositionInSetProperty =
        BindableProperty<DrawingElement, int>.CreateAttached(typeof(DrawingAutomation), "AutomationPositionInSet", 0, validateValue: static (_, value) => value >= 0,
            propertyChanged: static (element, _, _) => Changed(element));
    public static int GetPositionInSet(DrawingElement element) => element.GetValue(PositionInSetProperty);
    public static void SetPositionInSet(DrawingElement element, int value) => element.SetValue(PositionInSetProperty, value);
    public static readonly BindableProperty<DrawingElement, int> SizeOfSetProperty =
        BindableProperty<DrawingElement, int>.CreateAttached(typeof(DrawingAutomation), "AutomationSizeOfSet", 0, validateValue: static (_, value) => value >= 0,
            propertyChanged: static (element, _, _) => Changed(element));
    public static int GetSizeOfSet(DrawingElement element) => element.GetValue(SizeOfSetProperty);
    public static void SetSizeOfSet(DrawingElement element, int value) => element.SetValue(SizeOfSetProperty, value);

    private static void Changed(DrawingElement element) { element.HasAutomationInfo = true; element.InvalidateVisual(); }
    internal static DrawingSemanticAutomationInfo? Info(DrawingElement element) => !element.HasAutomationInfo ? null : new()
    {
        Name = element.GetValue(NameProperty), HelpText = element.GetValue(HelpTextProperty), AutomationId = element.GetValue(AutomationIdProperty),
        AcceleratorKey = element.GetValue(AcceleratorKeyProperty), AccessKey = element.GetValue(AccessKeyProperty),
        ItemStatus = element.GetValue(ItemStatusProperty), ItemType = element.GetValue(ItemTypeProperty), ClassName = element.GetValue(ClassNameOverrideProperty),
        LabeledBy = element.GetValue(LabeledByProperty), HeadingLevel = element.GetValue(HeadingLevelProperty), LandmarkType = element.GetValue(LandmarkTypeProperty),
        ControlType = element.GetValue(ControlTypeOverrideProperty), IsControlElement = element.GetValue(IsControlElementOverrideProperty),
        IsColumnHeader = element.GetValue(IsColumnHeaderProperty), IsRowHeader = element.GetValue(IsRowHeaderProperty),
        IsRequiredForForm = element.GetValue(IsRequiredForFormProperty), PositionInSet = element.GetValue(PositionInSetProperty), SizeOfSet = element.GetValue(SizeOfSetProperty)
    };
}

public abstract partial class DrawingElement : IDrawingSemanticAutomation
{
    AccessibilityView IDrawingSemanticAutomation.AccessibilityView => GetValue(DrawingAutomation.AccessibilityViewProperty);
    AutomationLiveSetting IDrawingSemanticAutomation.LiveSetting => GetValue(DrawingAutomation.LiveSettingProperty);
    IsOffscreenBehavior IDrawingSemanticAutomation.IsOffscreenBehavior => GetValue(DrawingAutomation.IsOffscreenBehaviorProperty);
    DrawingSemanticAutomationInfo? IDrawingSemanticAutomation.AutomationInfo => DrawingAutomation.Info(this);
    // Set once any standard AutomationProperties value is written, so ordinary elements skip the reads.
    internal bool HasAutomationInfo;
}
