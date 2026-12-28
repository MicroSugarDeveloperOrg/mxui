using System.Globalization;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Input affordances any theme can present: content beside the text (standard InnerLeftContent / InnerRightContent),
/// a clear button, a password visibility toggle and a character count. The behavior and the derived state live here;
/// a template only places and styles the parts, binding to the read-only results (IsClearButtonVisible, CountText…)
/// and to the existing ClearCommand / TogglePasswordVisibilityCommand.
/// </summary>
public partial class DrawingTextBox
{
    public static readonly BindableProperty<DrawingTextBox, object?> InnerLeftContentProperty =
        BindableProperty<DrawingTextBox, object?>.Create(nameof(InnerLeftContent), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, object?> InnerRightContentProperty =
        BindableProperty<DrawingTextBox, object?>.Create(nameof(InnerRightContent), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, bool> AllowClearProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(AllowClear), false, propertyChanged: static (box, _, _) => box.RefreshInputAffordances());
    public static readonly BindableProperty<DrawingTextBox, bool> ShowPasswordToggleProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(ShowPasswordToggle), true, propertyChanged: static (box, _, _) => box.RefreshInputAffordances());
    public static readonly BindableProperty<DrawingTextBox, bool> ShowCountProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(ShowCount), false, propertyChanged: static (box, _, _) => box.RefreshInputAffordances());
    public static readonly BindableProperty<DrawingTextBox, int?> CountLimitProperty =
        BindableProperty<DrawingTextBox, int?>.Create(nameof(CountLimit), null, validateValue: static (_, value) => value is null or >= 0,
            propertyChanged: static (box, _, _) => box.RefreshInputAffordances());

    private static readonly BindablePropertyKey<DrawingTextBox, bool> IsClearButtonVisibleKey =
        BindableProperty<DrawingTextBox, bool>.CreateReadOnly(nameof(IsClearButtonVisible), false);
    private static readonly BindablePropertyKey<DrawingTextBox, bool> IsPasswordToggleVisibleKey =
        BindableProperty<DrawingTextBox, bool>.CreateReadOnly(nameof(IsPasswordToggleVisible), false);
    private static readonly BindablePropertyKey<DrawingTextBox, int> TextElementCountKey =
        BindableProperty<DrawingTextBox, int>.CreateReadOnly(nameof(TextElementCount), 0);
    private static readonly BindablePropertyKey<DrawingTextBox, string> CountTextKey =
        BindableProperty<DrawingTextBox, string>.CreateReadOnly(nameof(CountText), "0");
    private static readonly BindablePropertyKey<DrawingTextBox, bool> IsCountLimitExceededKey =
        BindableProperty<DrawingTextBox, bool>.CreateReadOnly(nameof(IsCountLimitExceeded), false);
    public static readonly BindableProperty<DrawingTextBox, bool> IsClearButtonVisibleProperty = IsClearButtonVisibleKey.BindableProperty;
    public static readonly BindableProperty<DrawingTextBox, bool> IsPasswordToggleVisibleProperty = IsPasswordToggleVisibleKey.BindableProperty;
    public static readonly BindableProperty<DrawingTextBox, int> TextElementCountProperty = TextElementCountKey.BindableProperty;
    public static readonly BindableProperty<DrawingTextBox, string> CountTextProperty = CountTextKey.BindableProperty;
    public static readonly BindableProperty<DrawingTextBox, bool> IsCountLimitExceededProperty = IsCountLimitExceededKey.BindableProperty;

    /// <summary>Content before the text (a prefix label or icon).</summary>
    public object? InnerLeftContent { get => GetValue(InnerLeftContentProperty); set => SetValue(InnerLeftContentProperty, value); }
    /// <summary>Content after the text (a suffix label or icon).</summary>
    public object? InnerRightContent { get => GetValue(InnerRightContentProperty); set => SetValue(InnerRightContentProperty, value); }
    /// <summary>Offer a clear button while there is text to clear (see <see cref="IsClearButtonVisible"/>).</summary>
    public bool AllowClear { get => GetValue(AllowClearProperty); set => SetValue(AllowClearProperty, value); }
    /// <summary>Offer a visibility toggle for password text (default true; see <see cref="IsPasswordToggleVisible"/>).</summary>
    public bool ShowPasswordToggle { get => GetValue(ShowPasswordToggleProperty); set => SetValue(ShowPasswordToggleProperty, value); }
    /// <summary>Show the character count (<see cref="CountText"/>).</summary>
    public bool ShowCount { get => GetValue(ShowCountProperty); set => SetValue(ShowCountProperty, value); }
    /// <summary>Count threshold shown as "n / limit"; a hint, not an input limit (<see cref="IsCountLimitExceeded"/>).</summary>
    public int? CountLimit { get => GetValue(CountLimitProperty); set => SetValue(CountLimitProperty, value); }

    /// <summary>AllowClear and there is something the user may clear (CanClear).</summary>
    public bool IsClearButtonVisible => GetValue(IsClearButtonVisibleProperty);
    /// <summary>Password text with ShowPasswordToggle.</summary>
    public bool IsPasswordToggleVisible => GetValue(IsPasswordToggleVisibleProperty);
    /// <summary>Text length in user-perceived characters (text elements).</summary>
    public int TextElementCount => GetValue(TextElementCountProperty);
    /// <summary>"n" or "n / limit".</summary>
    public string CountText => GetValue(CountTextProperty);
    /// <summary>The count is above CountLimit.</summary>
    public bool IsCountLimitExceeded => GetValue(IsCountLimitExceededProperty);

    private string? _countedText;
    private void RefreshInputAffordances()
    {
        if (IsDisposed) return;
        Update(IsClearButtonVisibleKey, IsClearButtonVisible, AllowClear && CanClear);
        Update(IsPasswordToggleVisibleKey, IsPasswordToggleVisible, IsPassword && ShowPasswordToggle);
        var text = Text;
        if (!ReferenceEquals(text, _countedText)) { _countedText = text; Update(TextElementCountKey, TextElementCount, StringInfo.ParseCombiningCharacters(text).Length); }
        var count = TextElementCount;
        var countText = CountLimit is int limit ? count.ToString(CultureInfo.InvariantCulture) + " / " + limit.ToString(CultureInfo.InvariantCulture)
            : count.ToString(CultureInfo.InvariantCulture);
        if (countText != CountText) SetValue(CountTextKey, countText);
        Update(IsCountLimitExceededKey, IsCountLimitExceeded, CountLimit is int max && count > max);
    }
    private void Update<T>(BindablePropertyKey<DrawingTextBox, T> key, T current, T next)
    { if (!EqualityComparer<T>.Default.Equals(current, next)) SetValue(key, next); }
}
