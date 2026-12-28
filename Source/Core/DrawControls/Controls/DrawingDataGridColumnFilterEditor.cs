using System.Globalization;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// The column filter editor a column header opens from its PART_FilterButton. Filtering logic, validation and
/// localization live here; the theme supplies the look through optional parts: PART_Title, PART_Operation (operator
/// list), PART_Value, PART_UpperValue (shown for Between), PART_Error, PART_Apply, PART_Clear, PART_Cancel.
/// A theme may omit parts it does not want (e.g. no Cancel button); the editor works with what is present.
/// </summary>
[DrawingTemplatePart("PART_Title", typeof(DrawingTextBlock), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Operation", typeof(DrawingComboBox), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Value", typeof(DrawingTextBox), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_UpperValue", typeof(DrawingTextBox), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Error", typeof(DrawingTextBlock), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Apply", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Clear", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Cancel", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
public sealed class DrawingDataGridColumnFilterEditor : DrawingTemplatedControl
{
    private static readonly string[] OperationKeys =
        ["Contains", "StartsWith", "EndsWith", "Equals", "NotEquals", "LessThan", "LessOrEqual", "GreaterThan", "GreaterOrEqual", "Between", "IsNull", "IsNotNull"];
    private DrawingDataGrid? _grid;
    private DrawingDataGridColumn? _column;
    private IDrawingDataGridValueAccessor? _binding;
    private DrawingDataGridColumnFilter? _original;
    private object? _source;
    private DrawingTextBlock? _title, _error;
    private DrawingComboBox? _operation;
    private DrawingTextBox? _value, _upper;
    private DrawingButton? _apply, _clear, _cancel;
    private int _operator;
    private bool _changingLabels, _invalidValue;

    /// <summary>Raised when the editor is done (applied, cleared or canceled); the owner closes and disposes it.</summary>
    public event EventHandler? Completed;
    /// <summary>The grid and column being edited; set by the column header that opens the editor.</summary>
    public DrawingDataGrid? Grid => _grid;
    public DrawingDataGridColumn? Column => _column;

    public DrawingDataGridColumnFilterEditor() => RegisterControlTextRefresh(RefreshText);

    internal void Edit(DrawingDataGrid grid, DrawingDataGridColumn column, IDrawingDataGridValueAccessor binding)
    {
        _grid = grid; _column = column; _binding = binding; _source = grid.ItemsSource;
        _original = grid.ColumnFilters.FirstOrDefault(rule => ReferenceEquals(rule.Column, column));
        _operator = _original is { IsCustom: false } ? (int)_original.Operator : 0;
        if (_value is not null) _value.Text = _original?.Value?.ToString() ?? "";
        if (_upper is not null) _upper.Text = _original?.UpperValue?.ToString() ?? "";
        RefreshText();
    }

    /// <summary>Whether the filter state the editor was opened for is still current (same source, column and rule).</summary>
    internal bool IsCurrent => _grid is not null && _column is not null && !_grid.IsDisposed && ReferenceEquals(_grid.ItemsSource, _source) && ReferenceEquals(_column.Binding, _binding) &&
        _grid.Columns.Contains(_column) && ReferenceEquals(_grid.ColumnFilters.FirstOrDefault(rule => ReferenceEquals(rule.Column, _column)), _original);

    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _title = e.NameScope.Find<DrawingTextBlock>("PART_Title");
        _error = e.NameScope.Find<DrawingTextBlock>("PART_Error");
        _operation = e.NameScope.Find<DrawingComboBox>("PART_Operation");
        _value = e.NameScope.Find<DrawingTextBox>("PART_Value");
        _upper = e.NameScope.Find<DrawingTextBox>("PART_UpperValue");
        _apply = e.NameScope.Find<DrawingButton>("PART_Apply");
        _clear = e.NameScope.Find<DrawingButton>("PART_Clear");
        _cancel = e.NameScope.Find<DrawingButton>("PART_Cancel");
        if (_value is not null)
        {
            _value.Text = _original?.Value?.ToString() ?? "";
            DrawingControlText.SetPlaceholderKey(_value, "Grid.Filter.Value"); DrawingControlText.SetAutomationNameKey(_value, "Grid.Filter.Value");
        }
        if (_upper is not null)
        {
            _upper.Text = _original?.UpperValue?.ToString() ?? "";
            DrawingControlText.SetPlaceholderKey(_upper, "Grid.Filter.Upper"); DrawingControlText.SetAutomationNameKey(_upper, "Grid.Filter.Upper");
        }
        if (_operation is not null)
        {
            DrawingControlText.SetAutomationNameKey(_operation, "Grid.Filter.Operation");
            _operation.SelectionChanged += OperationChanged;
        }
        if (_apply is not null) { LabelIfEmpty(_apply, "Grid.Filter.Apply"); _apply.Click += ApplyClicked; }
        if (_clear is not null) { LabelIfEmpty(_clear, "Grid.Filter.Clear"); _clear.Click += ClearClicked; }
        if (_cancel is not null) { LabelIfEmpty(_cancel, "Common.Cancel", automation: false); _cancel.Click += CancelClicked; }
        RefreshText();
    }

    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        if (_operation is not null) _operation.SelectionChanged -= OperationChanged;
        if (_apply is not null) _apply.Click -= ApplyClicked;
        if (_clear is not null) _clear.Click -= ClearClicked;
        if (_cancel is not null) _cancel.Click -= CancelClicked;
        _title = _error = null; _operation = null; _value = _upper = null; _apply = _clear = _cancel = null;
        base.OnTemplateRemoving(e);
    }

    private static void LabelIfEmpty(DrawingButton button, string key, bool automation = true)
    {
        if (button.Content is null) DrawingControlText.SetContentKey(button, key);
        if (automation) DrawingControlText.SetAutomationNameKey(button, key);
    }

    /// <summary>Focuses the first value input (the owner calls this after showing the editor).</summary>
    public void FocusInput() { if (_value is { IsVisible: true } value) value.Focus(); else _operation?.Focus(); }

    private void RefreshText()
    {
        if (_title is not null) _title.Text = DrawingControlText.Get(this, "Grid.Filter.Title", new Dictionary<string, object?> { { "column", _column?.Header } });
        if (_operation is not null)
        {
            _changingLabels = true;
            try { _operation.ItemsSource = OperationKeys.Select(key => DrawingControlText.Get(this, "Grid.Filter." + key)).ToArray(); _operation.SelectedIndex = _operator; }
            finally { _changingLabels = false; }
        }
        if (_invalidValue && _error is not null) _error.Text = DrawingControlText.Get(this, "Grid.Filter.Invalid");
        UpdateFields();
    }

    private void OperationChanged(object? sender, EventArgs e)
    {
        if (_changingLabels || _operation is null) return;
        _operator = Math.Max(0, _operation.SelectedIndex);
        UpdateFields();
    }

    private void UpdateFields()
    {
        if (_value is not null) _value.IsVisible = _operator < (int)DrawingDataGridFilterOperator.IsNull;
        if (_upper is not null) _upper.IsVisible = _operator == (int)DrawingDataGridFilterOperator.Between;
    }

    private bool Parse(string text, out object? value)
    {
        if (_binding is IDrawingDataGridFilterValueParser parser &&
            parser.TryParseFilter(text, DrawingControlText.SourceFor(this)?.FormattingCulture ?? CultureInfo.CurrentCulture, out value, out _)) return true;
        value = null; _invalidValue = true;
        if (_error is not null) _error.Text = DrawingControlText.Get(this, "Grid.Filter.Invalid");
        return false;
    }

    /// <summary>Applies the edited rule; stays open and shows the error when the value does not parse.</summary>
    public void Apply()
    {
        if (!IsCurrent) { Complete(); return; }
        var op = (DrawingDataGridFilterOperator)_operator; object? value = null, upper = null;
        if (op <= DrawingDataGridFilterOperator.EndsWith) value = _value?.Text ?? "";
        else if (op < DrawingDataGridFilterOperator.IsNull && !Parse(_value?.Text ?? "", out value)) return;
        if (op == DrawingDataGridFilterOperator.Between && !Parse(_upper?.Text ?? "", out upper)) return;
        try { _grid!.SetColumnFilter(_column!, new(_column!, op, value, upper)); Complete(); }
        catch (Exception failure) when (failure is ArgumentException or InvalidOperationException or FormatException)
        { if (_error is not null) _error.Text = failure.Message; }
    }
    /// <summary>Removes the column's filter.</summary>
    public void Clear() { if (IsCurrent) _grid!.SetColumnFilter(_column!, null); Complete(); }
    public void Cancel() => Complete();

    private void ApplyClicked(object? sender, EventArgs e) => Apply();
    private void ClearClicked(object? sender, EventArgs e) => Clear();
    private void CancelClicked(object? sender, EventArgs e) => Cancel();
    private void Complete() { if (!IsDisposed) Completed?.Invoke(this, EventArgs.Empty); }
    protected override void OnDispose() { Completed = null; base.OnDispose(); }
}
