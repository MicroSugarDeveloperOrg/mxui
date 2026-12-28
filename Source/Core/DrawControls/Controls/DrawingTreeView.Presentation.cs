using System.Collections;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTreeView
{
    private IDrawingTreeViewPresenter? _presenter;
    private TreePresentationContext? _treeContext;
    private DrawingPresenterAttachment? _treePresentation;
    private sealed class TreePresentationContext : IDrawingTreeViewPresentationContext, IDisposable
    {
        private DrawingTreeView? _owner;
        private readonly RowsView _rows;
        public TreePresentationContext(DrawingTreeView owner) { _owner = owner; _rows = new(this); }
        public bool IsActive => _owner is { IsDisposed: false };
        public long Revision => IsActive ? _owner!._semanticItemsVersion : -1;
        public IReadOnlyList<DrawingTreeRow> Rows => _rows;
        public IReadOnlyList<int> SelectedVisibleIndexes
        {
            get
            {
                if (!IsActive) return Array.Empty<int>();
                var selected = new HashSet<object>(_owner!._selectedRows.Where(row => row.Item is not null)
                    .Select(row => row.Item!), ReferenceComparer.Instance);
                var selectsNull = _owner._selectedRows.Any(row => row.Item is null);
                return Array.AsReadOnly(_owner._rows.Where(row => row.Item is { } item ? selected.Contains(item) : selectsNull)
                    .Select(row => row.Index).ToArray());
            }
        }
        public IDrawingElement Scope => _owner ?? throw new ObjectDisposedException(nameof(TreePresentationContext));
        public IDrawingSemanticSelectionElement? SelectionOwner => IsActive ? _owner : null;
        public SelectionMode SelectionMode => IsActive ? _owner!.SelectionMode : SelectionMode.Single;
        public double ItemExtent => IsActive ? _owner!.ItemExtent : 32;
        public double Height => IsActive ? _owner!.Height : 0;
        public bool IsReorderEnabled => IsActive && _owner!.IsInputEnabled && _owner.IsReorderEnabled;
        public event EventHandler? Changed;
        internal void Notify() { if (IsActive) Changed?.Invoke(this, EventArgs.Empty); }
        public bool IsCurrent(DrawingTreeRow row) => row is not null && IsActive && row.Revision == Revision && row.Index >= 0 &&
            row.Index < _owner!._rows.Count && ReferenceEquals(row.Identity, _owner._rows[row.Index]) &&
            ReferenceEquals(row, _owner._rows[row.Index].Presentation);
        public bool IsSelected(DrawingTreeRow row) => IsCurrent(row) && _owner!.IsItemSelected(row.Item);
        public bool IsExpanded(DrawingTreeRow row) => IsCurrent(row) && row.Item is { } item && _owner!.GetIsExpanded(item);
        public bool IsEnabled(DrawingTreeRow row) => IsCurrent(row) && _owner!.IsInputEnabled && _owner.IsSemanticRowEnabled((Row)row.Identity);
        public bool Select(DrawingTreeRow row, bool extend = false, bool toggle = false)
        {
            if (!IsEnabled(row) || !_owner!.IsVisible) return false;
            _owner.SelectItem(row.Item, extend, toggle); return IsCurrent(row);
        }
        public bool SetVisibleSelection(IReadOnlyList<int> indexes, int primaryIndex)
        {
            if (!IsActive || !_owner!.IsInputEnabled || !_owner.IsVisible) return false;
            var revision = Revision;
            var selected = indexes.ToArray();
            if (selected.Distinct().Count() != selected.Length || selected.Any(i => i < 0 || i >= Rows.Count || !IsEnabled(Rows[i])) ||
                primaryIndex < -1 || primaryIndex >= Rows.Count || primaryIndex >= 0 && !selected.Contains(primaryIndex) ||
                (SelectionMode & SelectionMode.Multiple) == 0 && selected.Length > 1) return false;
            // Enumeration may execute user code. Recheck before mutating the owner.
            if (!IsActive || revision != Revision) return false;
            var tree = _owner;
            if ((SelectionMode & SelectionMode.AlwaysSelected) != 0 && selected.Length == 0 &&
                tree._selectedRows.All(row => tree._rows.Any(visible => ReferenceEquals(visible.Item, row.Item)))) return false;
            tree._selectedRows.RemoveAll(row => tree._rows.Any(visible => ReferenceEquals(row.Item, visible.Item)) ||
                (SelectionMode & SelectionMode.Multiple) == 0);
            foreach (var index in selected) if (!tree.IsItemSelected(tree._rows[index].Item)) tree._selectedRows.Add(tree._rows[index]);
            if (primaryIndex >= 0) tree._keyboardRow = tree._rows[primaryIndex];
            tree.PublishSelection(primaryIndex < 0 ? tree._selectedRows.LastOrDefault()?.Item : tree._rows[primaryIndex].Item);
            return IsActive;
        }
        public bool SetExpanded(DrawingTreeRow row, bool expanded)
        {
            if (!IsEnabled(row) || !_owner!.IsVisible || !row.HasChildren || row.Item is not { } item) return false;
            _owner.SetIsExpanded(item, expanded); return IsActive;
        }
        public bool HandleKey(KeyEventArgs key)
        {
            if (!IsActive || !_owner!.IsInputEnabled || !_owner.IsVisible || key.Handled || key.IsComposing) return false;
            _owner.TryInvokeInputBinding(key, true, _owner); return key.Handled;
        }
        public int GetSemanticIndex(DrawingTreeRow row) => IsCurrent(row) ? _owner!.SemanticRows.FindIndex(candidate => SamePath(candidate, (Row)row.Identity)) : -1;
        public DrawingSemanticHierarchyState GetHierarchy(DrawingTreeRow row)
        {
            var index = GetSemanticIndex(row);
            if (index < 0) return default;
            var logical = _owner!.SemanticRows[index];
            return new(logical.Depth + 1, logical.PositionInSet, logical.SetSize, logical.Parent?.Index ?? -1);
        }
        public bool SelectSemantic(DrawingTreeRow row, bool selected, bool addToSelection)
        {
            var index = GetSemanticIndex(row);
            return index >= 0 && _owner!.SelectSemanticVirtualItem(index, selected, addToSelection);
        }
        public bool Drop(DrawingTreeRow row, DrawingRoutedPointerEventArgs args) =>
            IsEnabled(row) && row.Item is not null && _owner!.DropRow((Row)row.Identity, args);
        public void OwnGeneratedElement(IDrawingElement element)
        {
            if (!IsActive) throw new ObjectDisposedException(nameof(TreePresentationContext));
            _owner!.OwnTemplateElement(element);
        }
        public void Dispose() { _owner = null; Changed = null; }
        private sealed class RowsView(TreePresentationContext context) : IReadOnlyList<DrawingTreeRow>, IList
        {
            public int Count => context.IsActive ? context._owner!._rows.Count : 0;
            public DrawingTreeRow this[int index]
            {
                get
                {
                    if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
                    var tree = context._owner!; var row = tree._rows[index];
                    return row.Presentation ??= new(row, context.Revision, index, row.Item, row.Depth, row.HasChildren,
                        row.Item is DrawingTreeViewItem node ? node.Header : row.Item,
                        row.Item is DrawingTreeViewItem explicitNode ? explicitNode.HeaderTemplate : tree.EffectiveItemTemplate,
                        row.Parent, row.Parent?.Index ?? -1, row.PositionInSet, row.SetSize);
                }
            }
            object? IList.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
            public IEnumerator<DrawingTreeRow> GetEnumerator() { for (var i = 0; i < Count; i++) yield return this[i]; }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            public bool IsReadOnly => true;
            public bool IsFixedSize => true;
            public bool IsSynchronized => false;
            public object SyncRoot => this;
            public void CopyTo(Array array, int index) { foreach (var row in this) array.SetValue(row, index++); }
            public int IndexOf(object? value) => value is DrawingTreeRow row && context.IsCurrent(row) ? row.Index : -1;
            public bool Contains(object? value) => IndexOf(value) >= 0;
            public int Add(object? value) => throw new NotSupportedException();
            public void Insert(int index, object? value) => throw new NotSupportedException();
            public void Remove(object? value) => throw new NotSupportedException();
            public void RemoveAt(int index) => throw new NotSupportedException();
            public void Clear() => throw new NotSupportedException();
        }
    }
    private static bool SamePath(Row a, Row b)
    {
        for (Row? left = a, right = b; ; left = left.Parent, right = right.Parent)
        {
            if (left is null || right is null) return left is null && right is null;
            if (!ReferenceEquals(left.Item, right.Item) || left.SourceIndex != right.SourceIndex) return false;
        }
    }
}
