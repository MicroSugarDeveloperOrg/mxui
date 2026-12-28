namespace MicroSugar.Mxui.Data;

/// <summary>
/// 标识依赖属性值的来源。
/// </summary>
public enum ValueSource
{
    /// <summary>属性未被本地设置，使用默认值。</summary>
    Default = 0,
    /// <summary>值由 SetValue 在本地设置。</summary>
    Local = 1,
    /// <summary>值由绑定设置。</summary>
    Binding = 2,
    /// <summary>值从父级继承。</summary>
    Inherited = 3,
    /// <summary>值由样式设置。</summary>
    Style = 4,
    /// <summary>值由控件模板设置。</summary>
    Template = 5,
    /// <summary>值由状态/伪类样式设置。</summary>
    StyleTrigger = 6,
    /// <summary>值由活动动画设置。</summary>
    Animation = 7,
    /// <summary>值由控件默认主题设置。</summary>
    Theme = 8,
    /// <summary>值由控件主题的状态规则设置。</summary>
    ThemeTrigger = 9,
    /// <summary>Framework localized default, lower priority than theme and local values.</summary>
    Localization = 10,
}
