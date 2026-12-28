using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Cancelable clipboard operation (set <see cref="Handled"/> to skip the default copy / cut / paste).</summary>
public sealed class TextBoxClipboardEventArgs : EventArgs { public bool Handled { get; set; } }
/// <summary>Raised before <see cref="DrawingTextBox.TextChanged"/> for every text change.</summary>
public sealed class TextChangingEventArgs : EventArgs { }

// Standard XAML TextBox members that Mxui did not have under another name. Mxui keeps its own defaults where its
// behavior already differs and is relied on (documented on each property); the page converter writes Avalonia values
// explicitly when a page sets them.
public partial class DrawingTextBox
{
    public static readonly BindableProperty<DrawingTextBox, bool> AcceptsTabProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(AcceptsTab), false);
    public static readonly BindableProperty<DrawingTextBox, int> MaxLengthProperty =
        BindableProperty<DrawingTextBox, int>.Create(nameof(MaxLength), 0, validateValue: static (_, v) => v >= 0,
            propertyChanged: static (box, _, value) => box._edit.MaxLength = value);
    public static readonly BindableProperty<DrawingTextBox, int> MinLinesProperty =
        BindableProperty<DrawingTextBox, int>.Create(nameof(MinLines), 0, validateValue: static (_, v) => v >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, int> MaxLinesProperty =
        BindableProperty<DrawingTextBox, int>.Create(nameof(MaxLines), 0, validateValue: static (_, v) => v >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, string> NewLineProperty =
        BindableProperty<DrawingTextBox, string>.Create(nameof(NewLine), "\n", validateValue: static (_, v) => v is "\n" or "\r\n" or "\r");
    public static readonly BindableProperty<DrawingTextBox, bool> ClearSelectionOnLostFocusProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(ClearSelectionOnLostFocus), false);
    public static readonly BindableProperty<DrawingTextBox, bool> IsInactiveSelectionHighlightEnabledProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(IsInactiveSelectionHighlightEnabled), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBox, TimeSpan> CaretBlinkIntervalProperty =
        BindableProperty<DrawingTextBox, TimeSpan>.Create(nameof(CaretBlinkInterval), TimeSpan.Zero, validateValue: static (_, v) => v >= TimeSpan.Zero,
            propertyChanged: static (box, _, _) => box.RestartBlink());
    public static readonly BindableProperty<DrawingTextBox, bool> IsUndoEnabledProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(IsUndoEnabled), true, propertyChanged: static (box, _, value) => box._history.IsEnabled = value);
    public static readonly BindableProperty<DrawingTextBox, int> UndoLimitProperty =
        BindableProperty<DrawingTextBox, int>.Create(nameof(UndoLimit), 100, validateValue: static (_, v) => v >= 0,
            propertyChanged: static (box, _, value) => box._history.Limit = value);
    public static readonly BindableProperty<DrawingTextBox, bool> UseFloatingPlaceholderProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(UseFloatingPlaceholder), false);

    /// <summary>Tab inserts a tab character instead of moving focus.</summary>
    public bool AcceptsTab { get => GetValue(AcceptsTabProperty); set => SetValue(AcceptsTabProperty, value); }
    /// <summary>Maximum length for typed / pasted text (0 = unlimited). Unlike <see cref="CountLimit"/> (a soft counter), input is cut.</summary>
    public int MaxLength { get => GetValue(MaxLengthProperty); set => SetValue(MaxLengthProperty, value); }
    /// <summary>Minimum height in lines (0 = none).</summary>
    public int MinLines { get => GetValue(MinLinesProperty); set => SetValue(MinLinesProperty, value); }
    /// <summary>Maximum height in lines (0 = none); longer text scrolls.</summary>
    public int MaxLines { get => GetValue(MaxLinesProperty); set => SetValue(MaxLinesProperty, value); }
    /// <summary>The text Return inserts when <see cref="AcceptsReturn"/> is set ("\n" by default, Mxui's text line break).</summary>
    public string NewLine { get => GetValue(NewLineProperty); set => SetValue(NewLineProperty, value); }
    /// <summary>Collapse the selection when focus leaves (Mxui keeps it by default).</summary>
    public bool ClearSelectionOnLostFocus { get => GetValue(ClearSelectionOnLostFocusProperty); set => SetValue(ClearSelectionOnLostFocusProperty, value); }
    /// <summary>Keep drawing the selection while unfocused (Mxui hides it by default).</summary>
    public bool IsInactiveSelectionHighlightEnabled { get => GetValue(IsInactiveSelectionHighlightEnabledProperty); set => SetValue(IsInactiveSelectionHighlightEnabledProperty, value); }
    /// <summary>Caret blink half-period; zero (Mxui's default) keeps a steady caret and needs no frames while idle.</summary>
    public TimeSpan CaretBlinkInterval { get => GetValue(CaretBlinkIntervalProperty); set => SetValue(CaretBlinkIntervalProperty, value); }
    public bool IsUndoEnabled { get => GetValue(IsUndoEnabledProperty); set => SetValue(IsUndoEnabledProperty, value); }
    /// <summary>Maximum undo steps (Mxui keeps 100 by default).</summary>
    public int UndoLimit { get => GetValue(UndoLimitProperty); set => SetValue(UndoLimitProperty, value); }
    public static readonly BindableProperty<DrawingTextBox, MicroSugar.Mxui.Media.Brush?> SelectionForegroundBrushProperty =
        BindableProperty<DrawingTextBox, MicroSugar.Mxui.Media.Brush?>.Create(nameof(SelectionForegroundBrush), null, options: BindablePropertyOptions.AffectsRender);
    /// <summary>Brush of the selected text; null keeps the text foreground.</summary>
    public MicroSugar.Mxui.Media.Brush? SelectionForegroundBrush { get => GetValue(SelectionForegroundBrushProperty); set => SetValue(SelectionForegroundBrushProperty, value); }
    /// <summary>For templates that float the placeholder above the text (the Ant theme does not).</summary>
    public bool UseFloatingPlaceholder { get => GetValue(UseFloatingPlaceholderProperty); set => SetValue(UseFloatingPlaceholderProperty, value); }

    /// <summary>The caret position (collapses the selection when set).</summary>
    public int CaretIndex { get => _edit.Caret; set => Selection = new TextSelection(Clamp(value), 0); }
    public int SelectionStart
    {
        get => Selection.Start;
        set { ResolvePendingInput(); var start = Clamp(value); Selection = new TextSelection(start, Math.Max(0, Math.Max(start, Selection.End) - start)); }
    }
    public int SelectionEnd
    {
        get => Selection.End;
        set { ResolvePendingInput(); var end = Clamp(value); var start = Math.Min(Selection.Start, end); Selection = new TextSelection(start, end - start); }
    }
    public string SelectedText => Selection.Length == 0 ? string.Empty : Text.Substring(Selection.Start, Selection.Length);
    public bool CanCopy => !IsPassword && Selection.Length != 0;
    public bool CanCut => CanCopy && !IsReadOnly;
    public bool CanPaste => !IsReadOnly && IsInputEnabled;

    public event EventHandler<TextBoxClipboardEventArgs>? CopyingToClipboard;
    public event EventHandler<TextBoxClipboardEventArgs>? CuttingToClipboard;
    public event EventHandler<TextBoxClipboardEventArgs>? PastingFromClipboard;
    public event EventHandler<TextChangingEventArgs>? TextChanging;

    private int Clamp(int index) => Math.Max(0, Math.Min(index, Text.Length));

    /// <summary>False when a handler took over the clipboard operation.</summary>
    private bool RaiseClipboard(EventHandler<TextBoxClipboardEventArgs>? handlers)
    {
        if (handlers is null) return true;
        var args = new TextBoxClipboardEventArgs();
        handlers(this, args);
        return !args.Handled;
    }
    private void RaiseTextChanging() => TextChanging?.Invoke(this, new TextChangingEventArgs());

    /// <summary>The line-count limits applied to a desired height (line height: LineHeight, else 1.2 × font size).</summary>
    private double ApplyLineLimits(double height)
    {
        if (MinLines == 0 && MaxLines == 0) return height;
        var line = LineHeight is { } explicitHeight && explicitHeight > 0 ? explicitHeight : TextStyle.FontSize * 1.2;
        var chrome = ContentInset.Top + ContentInset.Bottom;
        if (MinLines > 0) height = Math.Max(height, MinLines * line + chrome);
        if (MaxLines > 0) height = Math.Min(height, MaxLines * line + chrome);
        return height;
    }

    // Caret blinking (only when CaretBlinkInterval > 0).
    private IDisposable? _blink;
    private bool _caretHidden;
    internal bool PaintsNoCaret => _caretHidden;
    private void RestartBlink()
    {
        _blink?.Dispose(); _blink = null;
        if (_caretHidden) { _caretHidden = false; InvalidateVisual(); }
        var interval = CaretBlinkInterval;
        if (interval <= TimeSpan.Zero || !IsFocused || IsDisposed || VisualRoot is not IDrawingFrameClock clock) return;
        var elapsed = TimeSpan.Zero; var version = _editingVersion;
        _blink = clock.SubscribeFrames(this, delta =>
        {
            if (!IsFocused) { _caretHidden = false; return false; }
            if (_editingVersion != version) { version = _editingVersion; elapsed = TimeSpan.Zero; if (_caretHidden) { _caretHidden = false; InvalidateVisual(); } return true; }
            elapsed += delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
            if (elapsed < interval) return true;
            elapsed = TimeSpan.Zero; _caretHidden = !_caretHidden; InvalidateVisual();
            return true;
        }, () => _blink = null);
    }
}
