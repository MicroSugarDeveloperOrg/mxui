using System.Windows.Input;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingSoftKeyboard
{
    private DrawingPresenterAttachment? _presenter;
    private void RebuildRows()
    {
        if (ItemsSource is { } custom) _rows = custom.Where(row => row is not null).ToArray();
        else
        {
            var rows = new List<SoftKeyboardRow>();
            void Add(string values) => rows.Add(new(values.Select(c => new SoftKeyboardKey(IsShifted && Mode is SoftKeyboardMode.Latin or SoftKeyboardMode.Pinyin ? c.ToString().ToUpperInvariant() : c.ToString(), c.ToString()))));
            if (Mode == SoftKeyboardMode.Numeric) { Add("789"); Add("456"); Add("123"); rows.Add(new(new[] { new SoftKeyboardKey("."), new SoftKeyboardKey("0"), new SoftKeyboardKey("⌫", kind: SoftKeyboardKeyKind.Backspace) })); }
            else if (Mode == SoftKeyboardMode.Symbols) { Add("!@#$%^&*()"); Add("[]{}<>+-=/"); Add(".,:;?'\"\\_|"); }
            else
            {
                Add("qwertyuiop"); Add("asdfghjkl");
                rows.Add(new(new[] { new SoftKeyboardKey("⇧", kind: SoftKeyboardKeyKind.Shift, weight: 1.5) }
                    .Concat("zxcvbnm".Select(c => new SoftKeyboardKey(IsShifted ? c.ToString().ToUpperInvariant() : c.ToString(), c.ToString())))
                    .Concat(new[] { new SoftKeyboardKey("'"), new SoftKeyboardKey("⌫", kind: SoftKeyboardKeyKind.Backspace, weight: 1.5) })));
            }
            rows.Add(new(new[] {
                new SoftKeyboardKey(Mode == SoftKeyboardMode.Latin ? "123" : Mode == SoftKeyboardMode.Numeric ? "#+=" : Mode == SoftKeyboardMode.Symbols && InputMethod is not null ? "中文" : "ABC", kind: SoftKeyboardKeyKind.Mode, weight: 1.5),
                new SoftKeyboardKey("取消", kind: SoftKeyboardKeyKind.CancelComposition, weight: 1.5),
                new SoftKeyboardKey("原文", kind: SoftKeyboardKeyKind.CommitRaw, weight: 1.5),
                new SoftKeyboardKey("空格", kind: SoftKeyboardKeyKind.Space, weight: 4),
                new SoftKeyboardKey("↵", kind: SoftKeyboardKeyKind.Action, weight: 1.5),
                new SoftKeyboardKey("收起", kind: SoftKeyboardKeyKind.Close, weight: 1.5)
            }));
            _rows = rows.AsReadOnly();
        }
        Notify(SoftKeyboardChange.Layout | SoftKeyboardChange.State);
    }
    private string ActionLabel => ((ResolveTarget() as ITextInputKeyboardOptions)?.ReturnKey ?? TextInputReturnKey.Default) switch
    {
        TextInputReturnKey.Next => "下一项", TextInputReturnKey.Previous => "上一项", TextInputReturnKey.Search => "搜索", TextInputReturnKey.Go => "前往",
        TextInputReturnKey.Send => "发送", TextInputReturnKey.Return => "换行", TextInputReturnKey.Default when ResolveTarget() is DrawingTextBox { AcceptsReturn: true } => "换行", _ => "完成"
    };
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs args)
    {
        base.OnApplyTemplate(args);
        if (args.NameScope.Find<IDrawingSoftKeyboardPresenter>("PART_KeyboardPresenter") is not { } presenter) return;
        var context = new Context(this);
        _presenter = DrawingPresenterAttachment.Attach(this, presenter, context.Dispose, () => presenter.Attach(context));
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs args)
    { var old = _presenter; _presenter = null; try { old?.Dispose(); } finally { base.OnTemplateRemoving(args); } }
    internal sealed class Context : IDrawingSoftKeyboardPresentationContext, IDrawingSoftKeyboardCandidateSelectionContext, IDisposable
    {
        private DrawingSoftKeyboard? _owner;
        public Context(DrawingSoftKeyboard owner) { _owner = owner; owner.PresentationChanged += ChangedCore; }
        internal ITextInputTarget? InputTarget => _owner?.ResolveTarget();
        internal bool IsAutomaticKeyboard => _owner?.IsAutomaticKeyboard == true;
        internal bool DismissEscape(KeyEventArgs args) => _owner?.TryInvokeInputBinding(args, args.Key == Key.Escape, _owner) == true;
        internal bool CanPresent => _owner is { IsDisposed: false, IsOpen: true, IsInputEnabled: true } owner &&
            !owner.IsPresentationSuspended && HasOpenPopupAncestry(owner) && owner.HasInputScope;
        public bool IsActive => _owner is { IsDisposed: false, IsOpen: true };
        public IReadOnlyList<SoftKeyboardRow> Rows => _owner?._rows ?? Array.Empty<SoftKeyboardRow>();
        public IReadOnlyList<SoftKeyboardCandidate> Candidates => _owner?._candidates ?? Array.Empty<SoftKeyboardCandidate>();
        public int SelectedCandidateIndex => _owner?.SelectedCandidateIndex ?? -1;
        public string Preedit => _owner?.Preedit ?? string.Empty;
        public string? Error => _owner?.InputError;
        public bool IsBusy => _owner?.IsBusy == true;
        public bool HasCompositionPanel => _owner is { Mode: SoftKeyboardMode.Pinyin, InputMethod: not null } owner && !owner.Password;
        public string ActionLabel => _owner?.ActionLabel ?? "完成";
        public ICommand PressKeyCommand => _owner!.PressKeyCommand;
        public ICommand SelectCandidateCommand => _owner!.SelectCandidateCommand;
        public ICommand NextCandidatesCommand => _owner!.NextCandidatesCommand;
        public ICommand PreviousCandidatesCommand => _owner!.PreviousCandidatesCommand;
        public event EventHandler<SoftKeyboardChangedEventArgs>? Changed;
        private void ChangedCore(object? sender, SoftKeyboardChangedEventArgs args) => Changed?.Invoke(this, args);
        public void Dispose() { var owner = _owner; _owner = null; if (owner is not null) owner.PresentationChanged -= ChangedCore; Changed = null; }
    }
}
