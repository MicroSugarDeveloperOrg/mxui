using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Reusable functional keyboard layout. Colors, borders, shadows and motion belong to its theme.</summary>
public class DrawingSoftKeyboardPresenter : DrawingStack, IDrawingSoftKeyboardPresenter
{
    public static readonly BindableProperty<DrawingSoftKeyboardPresenter, double> KeyHeightProperty = BindableProperty<DrawingSoftKeyboardPresenter, double>.Create(nameof(KeyHeight), 44,
        validateValue: static (_, value) => DrawingRangeBase.Finite(value) && value > 0, options: BindablePropertyOptions.AffectsMeasure,
        propertyChanged: static (owner, _, _) => owner.InvalidateRows());
    public static readonly BindableProperty<DrawingSoftKeyboardPresenter, double> KeySpacingProperty = BindableProperty<DrawingSoftKeyboardPresenter, double>.Create(nameof(KeySpacing), 6,
        validateValue: static (_, value) => DrawingRangeBase.Finite(value) && value >= 0, options: BindablePropertyOptions.AffectsMeasure,
        propertyChanged: static (owner, _, _) => owner.InvalidateRows());
    /// <summary>The minimum height reserved for each key row. A row can grow to fit its themed keys.</summary>
    public double KeyHeight { get => GetValue(KeyHeightProperty); set => SetValue(KeyHeightProperty, value); }
    public double KeySpacing { get => GetValue(KeySpacingProperty); set => SetValue(KeySpacingProperty, value); }
    private IDrawingSoftKeyboardPresentationContext? _context;
    private readonly DrawingTextBlock _preedit = new() { Height = 24 };
    private readonly DrawingUniformGrid _candidates = new() { Columns = 4, Rows = 2, MinHeight = 80, MaxHeight = 80 };
    private readonly DrawingStack _candidateNavigation = new() { Orientation = Orientation.Horizontal, MinHeight = 32, Spacing = 6 };
    private readonly DrawingStack _rows = new() { Spacing = 6 };
    private readonly List<(DrawingButton Button, SoftKeyboardKey Key)> _keys = new();
    private readonly List<(CandidateButton Button, DrawingTextBlock Text)> _candidateSlots = new();
    private void InvalidateRows() { foreach (var row in _rows.Children) row.InvalidateMeasure(); }
    public DrawingSoftKeyboardPresenter() { Spacing = 6; Children.Add(_preedit); Children.Add(_candidateNavigation); Children.Add(_candidates); Children.Add(_rows); }
    public IDisposable Attach(IDrawingSoftKeyboardPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (_context is not null) throw new InvalidOperationException("Keyboard presenter is already attached.");
        _context = context; context.Changed += Changed;
        try { Refresh(SoftKeyboardChange.All); return new Lease(this, context); }
        catch { Detach(context); throw; }
    }
    private sealed class Lease(DrawingSoftKeyboardPresenter owner, IDrawingSoftKeyboardPresentationContext context) : IDisposable { public void Dispose() => owner.Detach(context); }
    private void Detach(IDrawingSoftKeyboardPresentationContext context)
    { context.Changed -= Changed; if (!ReferenceEquals(_context, context)) return; _context = null; Clear(_rows); Clear(_candidates); Clear(_candidateNavigation); _candidateSlots.Clear(); _keys.Clear(); _preedit.Text = string.Empty; }
    private static void Clear(DrawingPanel panel)
    { var old = panel.Children.ToArray(); panel.Children.Clear(); foreach (var child in old) child.Dispose(); }
    private void Changed(object? sender, SoftKeyboardChangedEventArgs args) => Refresh(args.Change);
    private void Refresh(SoftKeyboardChange change)
    {
        if (IsDisposed || _context is not { } context) return;
        using var update = DrawingUpdates.Begin(this); using var styles = DrawingStyles.BeginUpdate();
        if ((change & SoftKeyboardChange.Layout) != 0)
        {
            Clear(_rows); _keys.Clear();
            foreach (var row in context.Rows)
            {
                var panel = new KeyRow(this, row); _rows.Children.Add(panel);
                foreach (var key in row.Keys)
                {
                    DrawingButton button = key.Kind == SoftKeyboardKeyKind.Backspace ? new BackspaceButton(context) : new DrawingButton();
                    SetLabel(button, key.Label);
                    if (key.Kind is SoftKeyboardKeyKind.Backspace or SoftKeyboardKeyKind.Shift)
                        DrawingControlText.SetAutomationNameKey(button, key.Kind == SoftKeyboardKeyKind.Backspace ? "SoftKeyboard.Backspace" : "SoftKeyboard.Shift");
                    else button.AutomationName = key.Label;
                    button.Focusable = false; button.Command = context.PressKeyCommand; button.CommandParameter = key;
                    button.StyleClasses.Add("soft-keyboard-key");
                    panel.Children.Add(button); _keys.Add((button, key));
                }
            }
        }
        if ((change & SoftKeyboardChange.Candidates) != 0)
        {
            if (_candidateNavigation.Children.Count == 0)
            {
                void AddPage(string key, System.Windows.Input.ICommand command)
                {
                    var button = new DrawingButton { Focusable = false, Command = command };
                    DrawingControlText.SetContentKey(button, key);
                    DrawingControlText.SetAutomationNameKey(button, key);
                    _candidateNavigation.Children.Add(button);
                }
                AddPage("SoftKeyboard.PreviousPage", context.PreviousCandidatesCommand);
                AddPage("SoftKeyboard.NextPage", context.NextCandidatesCommand);
            }
            while (_candidateSlots.Count < 8)
            {
                var label = new DrawingTextBlock { Wrapping = MicroSugar.Mxui.Rendering.TextLayoutWrapping.Wrap, ClipToBounds = true };
                var button = new CandidateButton(_candidateSlots.Count + 1) { Content = label, Height = 40, Focusable = false, Command = context.SelectCandidateCommand };
                button.StyleClasses.Add("soft-keyboard-candidate");
                _candidates.Children.Add(button); _candidateSlots.Add((button, label));
            }
            for (var i = 0; i < _candidateSlots.Count; i++)
            {
                var candidate = i < context.Candidates.Count ? context.Candidates[i] : null;
                var (button, label) = _candidateSlots[i]; label.Text = candidate?.Text ?? string.Empty; button.SetCandidate(candidate?.Text); button.CommandParameter = candidate; button.IsVisible = candidate is not null;
            }
        }
        for (var index = 0; index < _candidateSlots.Count; index++)
            if (_candidateSlots[index].Button is DrawingToggleButton button)
                button.IsChecked = context is IDrawingSoftKeyboardCandidateSelectionContext selection && selection.SelectedCandidateIndex == index;
        _preedit.Text = context.Error ?? (context.IsBusy ? context.Preedit + " …" : context.Preedit);
        _preedit.IsVisible = _candidates.IsVisible = _candidateNavigation.IsVisible = context.HasCompositionPanel;
        foreach (var (button, key) in _keys)
        {
            if (key.Kind != SoftKeyboardKeyKind.Action) continue;
            var label = context.ActionLabel;
            button.AutomationName = label;
            SetLabel(button, label);
        }
    }
    private static void SetLabel(DrawingButton button, string label)
    {
        button.Content = label;
        const string longLabel = "soft-keyboard-long-label";
        if (label.Length <= 2) button.StyleClasses.Remove(longLabel);
        else if (!button.StyleClasses.Contains(longLabel)) button.StyleClasses.Add(longLabel);
    }
    private sealed class CandidateButton : DrawingToggleButton
    {
        private readonly int _index;
        private string? _text;
        internal CandidateButton(int index)
        {
            _index = index;
            RegisterControlTextRefresh(RefreshName);
        }
        internal void SetCandidate(string? text)
        {
            _text = text;
            RefreshName();
        }
        private void RefreshName() => AutomationName = _text is null ? null :
            DrawingControlText.Get(this, "SoftKeyboard.Candidate",
                new Dictionary<string, object?> { ["index"] = _index, ["text"] = _text });
        public override Type StyleKey => typeof(DrawingToggleButton);
        protected override void Toggle() { } // Selection belongs to the composition session.
    }
    private sealed class BackspaceButton(IDrawingSoftKeyboardPresentationContext context) : DrawingRepeatButton
    {
        public override Type StyleKey => typeof(DrawingRepeatButton);
        private WeakReference<Input.ITextInputTarget>? _target;
        public override void OnPointerPressed(Input.PointerEventArgs? e = null)
        { _target = context is DrawingSoftKeyboard.Context { InputTarget: { } target } ? new(target) : null; base.OnPointerPressed(e); }
        protected override DrawingFrameOptions RepeatFrameOptions => DrawingFrameOptions.CancelWhenHidden;
        protected override bool CanContinueRepeat => context.IsActive &&
            (VisualRoot is not DrawingScene { Window: not null, IsWindowActive: false }) &&
            (context is not DrawingSoftKeyboard.Context keyboard || _target is not null && _target.TryGetTarget(out var target) && ReferenceEquals(target, keyboard.InputTarget));
    }
    private sealed class KeyRow(DrawingSoftKeyboardPresenter owner, SoftKeyboardRow row) : DrawingPanel
    {
        protected override Size MeasureOverride(Size constraint)
        {
            var width = DrawingRangeBase.Finite(constraint.Width) ? constraint.Width : 640;
            var space = Math.Max(0, width - Math.Max(0, row.Keys.Count - 1) * owner.KeySpacing); var weight = row.Keys.Sum(key => key.Weight);
            var height = owner.KeyHeight;
            for (var i = 0; i < Children.Count; i++)
            {
                var key = Children[i];
                var keyWidth = weight == 0 ? 0 : space * row.Keys[i].Weight / weight;
                key.Measure(keyWidth, double.PositiveInfinity);
                height = Math.Max(height, key.DesiredSize.Height);
            }
            return new(width, height);
        }
        protected override void ArrangeOverride(Size size)
        {
            var space = Math.Max(0, size.Width - Math.Max(0, row.Keys.Count - 1) * owner.KeySpacing); var weight = row.Keys.Sum(key => key.Weight); var x = 0d;
            for (var i = 0; i < Children.Count; i++) { var width = weight == 0 ? 0 : space * row.Keys[i].Weight / weight; Children[i].Arrange(new Rect(x, 0, width, size.Height)); x += width + owner.KeySpacing; }
        }
    }
    protected override void OnDispose() { if (_context is { } context) Detach(context); base.OnDispose(); }
}
