using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingListBox
{
    private DrawingPresenterAttachment? _presentation;
    private sealed class PresentationContext(DrawingListBox owner) : IDrawingListBoxPresentationContext, IDisposable
    {
        private DrawingListBox? _owner = owner;
        private DrawingReadOnlyPresentationItems? _items;
        public bool IsActive => _owner is { IsDisposed: false };
        public IEnumerable Items
        {
            get
            {
                if (!IsActive) return Array.Empty<object?>();
                if (_items?.Wraps(_owner!._items) != true)
                { _items?.Dispose(); _items = new DrawingReadOnlyPresentationItems(_owner!._items); }
                return _items;
            }
        }
        public IDrawingElement Scope => _owner ?? throw new ObjectDisposedException(nameof(PresentationContext));
        public IDrawingDataTemplate? ItemTemplate => IsActive ? _owner!.EffectiveItemTemplate : null;
        public IDrawingItemsPanelTemplate? ItemsPanel => IsActive ? _owner!.ItemsPanel : null;
        public double ItemExtent => IsActive ? _owner!.ItemExtent : 32;
        public double Height => IsActive ? _owner!.Height : 0;
        public IDrawingSemanticSelectionElement? SelectionOwner => IsActive ? _owner : null;
        public bool IsSemanticVisible => IsActive && _owner!.IsSemanticVisible;
        public bool IsSelected(int index) => IsActive && _owner!.IsIndexSelected(index);
        public bool Select(int index, bool extend = false, bool toggle = false)
        {
            if (!IsActive || !_owner!.IsInputEnabled || index < 0 || index >= _owner._items.Count) return false;
            _owner.Select(index, extend, toggle); return IsActive;
        }
        public bool SelectSemantic(int index, bool selected, bool addToSelection) =>
            IsActive && _owner!.SelectSemanticIndex(index, selected, addToSelection);
        public void SetSelected(int index, bool selected) { if (IsActive) _owner!.SetItemSelected(index, selected); }
        public void OwnGeneratedElement(IDrawingElement element)
        {
            if (!IsActive) throw new ObjectDisposedException(nameof(PresentationContext));
            _owner!.OwnTemplateElement(element);
        }
        public void Dispose() { _owner = null; var items = _items; _items = null; items?.Dispose(); }
    }
}
