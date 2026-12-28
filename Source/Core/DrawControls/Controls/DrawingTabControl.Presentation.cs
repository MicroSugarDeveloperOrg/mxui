using System.Collections;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTabControl
{
    private DrawingPresenterAttachment? _stripSession;
    private sealed class TabPresentationContext(DrawingTabControl owner) : IDrawingTabPresentationContext, IDisposable
    {
        private DrawingTabControl? _owner = owner;
        private DrawingReadOnlyPresentationItems? _items;
        public bool IsActive => _owner is { IsDisposed: false };
        public IEnumerable Items
        {
            get
            {
                if (!IsActive) return Array.Empty<object?>();
                if (_items?.Wraps(_owner!.IndexedItems) != true)
                { _items?.Dispose(); _items = new DrawingReadOnlyPresentationItems((IList)_owner!.IndexedItems); }
                return _items;
            }
        }
        public int SelectedIndex => IsActive ? _owner!.SelectedIndex : -1;
        public Dock TabStripPlacement => IsActive ? _owner!.TabStripPlacement : Dock.Top;
        public bool IsTabCloseEnabled => IsActive && _owner!.IsTabCloseEnabled;
        public bool IsTabReorderEnabled => IsActive && _owner!.IsTabReorderEnabled;
        public IDrawingDataTemplate? HeaderTemplate => IsActive ? _owner!.HeaderTemplate : null;
        public IDrawingDataTemplate? ItemTemplate => IsActive ? _owner!.ItemTemplate : null;
        public IDrawingSemanticSelectionElement? SelectionOwner => IsActive ? _owner : null;
        public bool Select(int index)
        {
            if (!IsActive || !_owner!.IsInputEnabled || index < 0 || index >= _owner.SemanticItemCount ||
                !_owner.TryGetSemanticVirtualItem(index, out var item) || !item.IsEnabled) return false;
            return _owner.RequestSelection(index, ModifierKeys.None, DrawingSelectionAction.Replace) && IsActive;
        }
        public bool CloseTab(int index) => IsActive && _owner!.IsInputEnabled && _owner.CloseTab(index);
        public bool MoveTab(int fromIndex, int toIndex) => IsActive && _owner!.IsInputEnabled && _owner.MoveTab(fromIndex, toIndex);
        public bool SelectSemanticIndex(int index, bool selected, bool addToSelection) =>
            IsActive && _owner!.SelectSemanticIndex(index, selected, addToSelection);
        public void HandleKey(KeyEventArgs args) { if (IsActive && _owner!.IsInputEnabled) _owner.TryInvokeInputBinding(args, true, _owner); }
        public void Dispose() { _owner = null; var items = _items; _items = null; items?.Dispose(); }
    }
}
