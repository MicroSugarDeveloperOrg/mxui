using System.Windows.Input;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public enum SoftKeyboardMode { Latin, Numeric, Symbols, Pinyin }
public enum SoftKeyboardKeyKind { Text, Backspace, Space, Shift, Mode, Action, Close, CancelComposition, CommitRaw }
public sealed class SoftKeyboardKey
{
    public string Label { get; }
    public string Text { get; }
    public SoftKeyboardKeyKind Kind { get; }
    public double Weight { get; }
    public bool IsEnabled { get; }
    public SoftKeyboardKey(string label, string? text = null, SoftKeyboardKeyKind kind = SoftKeyboardKeyKind.Text, double weight = 1, bool isEnabled = true)
    {
        Label = label ?? throw new ArgumentNullException(nameof(label)); Text = text ?? label; Kind = kind;
        if (double.IsNaN(weight) || double.IsInfinity(weight) || weight <= 0) throw new ArgumentOutOfRangeException(nameof(weight));
        Weight = weight; IsEnabled = isEnabled;
    }
}
public sealed class SoftKeyboardRow
{
    public IReadOnlyList<SoftKeyboardKey> Keys { get; }
    public SoftKeyboardRow(IEnumerable<SoftKeyboardKey> keys)
    { if (keys is null) throw new ArgumentNullException(nameof(keys)); Keys = Array.AsReadOnly(keys.Select(key => key ?? throw new ArgumentException(nameof(keys))).ToArray()); }
}
[Flags]
public enum SoftKeyboardChange { State = 1, Candidates = 2, Layout = 4, Selection = 8, All = 15 }
public sealed class SoftKeyboardChangedEventArgs(SoftKeyboardChange change) : EventArgs { public SoftKeyboardChange Change { get; } = change; }
public interface IDrawingSoftKeyboardPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingSoftKeyboardPresentationContext context);
}
public interface IDrawingSoftKeyboardPresentationContext
{
    bool IsActive { get; }
    IReadOnlyList<SoftKeyboardRow> Rows { get; }
    IReadOnlyList<SoftKeyboardCandidate> Candidates { get; }
    string Preedit { get; }
    string? Error { get; }
    bool IsBusy { get; }
    bool HasCompositionPanel { get; }
    string ActionLabel { get; }
    ICommand PressKeyCommand { get; }
    ICommand SelectCandidateCommand { get; }
    ICommand NextCandidatesCommand { get; }
    ICommand PreviousCandidatesCommand { get; }
    event EventHandler<SoftKeyboardChangedEventArgs>? Changed;
}
/// <summary>Optional candidate cursor for presenters. Existing custom contexts remain valid.</summary>
public interface IDrawingSoftKeyboardCandidateSelectionContext
{
    int SelectedCandidateIndex { get; }
}
