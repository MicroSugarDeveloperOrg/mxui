using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard AutoCompleteBox / editable ComboBox members: MaxLength reaches the editor part; MinimumPopulateDelay is the
// TimeSpan form of SearchDelay (milliseconds). FilterMode is TextSearchMode (seed rename; same member names).
public partial class DrawingComboBox
{
    public static readonly BindableProperty<DrawingComboBox, int> MaxLengthProperty =
        BindableProperty<DrawingComboBox, int>.Create(nameof(MaxLength), 0, validateValue: static (_, v) => v >= 0,
            propertyChanged: static (box, _, _) => box.ApplyEditorMaxLength());
    /// <summary>Maximum length of typed text in the editable box (0 = unlimited).</summary>
    public int MaxLength { get => GetValue(MaxLengthProperty); set => SetValue(MaxLengthProperty, value); }
    /// <summary>The delay before suggestions refresh while typing (the TimeSpan form of <see cref="SearchDelay"/>).</summary>
    public TimeSpan MinimumPopulateDelay
    {
        get => TimeSpan.FromMilliseconds(SearchDelay);
        set => SearchDelay = (int)Math.Max(0, Math.Min(int.MaxValue, Math.Round(value.TotalMilliseconds)));
    }
    private void ApplyEditorMaxLength() { if (_editor is DrawingTextBox box) box.MaxLength = MaxLength; }
}
