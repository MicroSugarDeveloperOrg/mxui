namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingToolBar
{
    /// <summary>One template's functional collaboration, not a second item/data owner.</summary>
    private sealed class PresentationContext : IDrawingToolBarPresentationContext, IDisposable
    {
        private DrawingToolBar? _owner;
        private IDrawingToolBarPresenter? _strip;
        private IDrawingBorrowedItemsPresenter? _overflow;
        private IDisposable? _lease;
        private IReadOnlyList<IDrawingElement> _items = Array.Empty<IDrawingElement>();
        private IReadOnlyList<IDrawingElement> _inline = Array.Empty<IDrawingElement>();
        private IReadOnlyList<IDrawingElement> _overflowItems = Array.Empty<IDrawingElement>();
        private readonly Dictionary<IDrawingElement, bool> _visibility = new(DrawingElementIdentityComparer.Instance);
        private bool _active = true, _publishing, _notifying, _pending, _disposed;
        public bool IsActive => _active && _owner is { IsDisposed: false } && _strip is { IsDisposed: false };
        public long Revision { get; private set; } = 1;
        public IReadOnlyList<IDrawingElement> Items => _items;
        public IReadOnlyList<IDrawingElement> InlineItems => _inline;
        public IReadOnlyList<IDrawingElement> OverflowItems => _overflowItems;
        public Orientation Orientation => _owner?.Orientation ?? Orientation.Horizontal;
        public double Spacing => _owner?.Spacing ?? 0;
        public bool CanOverflow => IsActive && _owner!.CanOverflow;
        public double OverflowButtonExtent => _owner?.OverflowButtonExtent ?? 0;
        public bool IsOverflowOpen => IsActive && _owner!.IsOverflowOpen;
        public IDrawingElement? OverflowButton => IsActive ? _owner!._overflowButton : null;
        public event EventHandler? Changed;

        internal PresentationContext(DrawingToolBar owner, IDrawingToolBarPresenter strip,
            IDrawingBorrowedItemsPresenter? overflow)
        {
            _owner = owner; _strip = strip; _overflow = overflow;
            try { owner.Items.ContentsChanged += MembershipChanged; SnapshotMembers(); }
            catch (Exception error)
            {
                var cleanup = new DrawingNotificationBatch();
                cleanup.Run(() => throw error); cleanup.Run(Dispose); cleanup.ThrowIfAny();
            }
        }
        internal void Attach()
        {
            var lease = _strip!.Attach(this) ?? throw new InvalidOperationException("Presenter Attach must return a lease.");
            if (!IsActive) { lease.Dispose(); return; }
            _lease = lease;
        }
        private void SnapshotMembers()
        {
            foreach (var item in _items) item.Invalidated -= ItemInvalidated;
            _items = Array.AsReadOnly(_owner!.Items.ToArray());
            _visibility.Clear();
            foreach (var item in _items) { _visibility[item] = item.IsVisible; item.Invalidated += ItemInvalidated; }
        }
        private void MembershipChanged(object? sender, EventArgs args)
        {
            if (!IsActive) return;
            SnapshotMembers();
            // Removed items must leave both hosts even before the next bounded measure.
            var members = new HashSet<IDrawingElement>(_items, DrawingElementIdentityComparer.Instance);
            _inline = Array.AsReadOnly(_inline.Where(members.Contains).ToArray());
            _overflowItems = Array.AsReadOnly(_overflowItems.Where(members.Contains).ToArray());
            _owner!._inlineItems = _inline;
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => WithdrawMissing(_strip, members));
            cleanup.Run(() => WithdrawMissing(_overflow, members));
            cleanup.Run(() => { if (IsActive) _owner!.SetOverflowItems(_overflowItems); });
            cleanup.Run(Invalidate); cleanup.ThrowIfAny();
        }
        private static void WithdrawMissing(IDrawingBorrowedItemsPresenter? host, HashSet<IDrawingElement> members)
        {
            if (host is null) return;
            // Let the host also retire its bookkeeping, not just its Children entry.
            var next = host.Children.Where(child => host.IsBorrowedChild(child) && members.Contains(child)).ToArray();
            host.PresentItems(next);
        }
        private void ItemInvalidated(object? sender, EventArgs args)
        {
            if (!IsActive || _publishing || sender is not IDrawingElement item) return;
            if (_visibility.TryGetValue(item, out var visible) && visible != item.IsVisible)
            { _visibility[item] = item.IsVisible; Invalidate(); return; }
            // Inline measure invalidation already bubbles through the visual tree.
            // Track unpresented overflow; render-only changes do not repartition.
            if (!ReferenceEquals(item.VisualParent, _strip) && (item is not DrawingElement element || !element.IsMeasureValid)) Invalidate();
        }
        internal void Invalidate()
        {
            if (!IsActive) return;
            Revision++;
            Notify();
        }
        private void Notify()
        {
            if (!IsActive) return;
            if (_notifying) { _pending = true; return; }
            _notifying = true;
            var errors = new DrawingNotificationBatch();
            try
            {
                // Bounded reentry; a nonconverging subscriber requests a later layout.
                for (var attempt = 0; attempt < 3 && IsActive; attempt++)
                {
                    _pending = false;
                    if (Changed is { } changed)
                        foreach (EventHandler handler in changed.GetInvocationList())
                        { if (!IsActive) break; errors.Run(() => handler(this, EventArgs.Empty)); }
                    if (!_pending) break;
                }
                if (_pending && IsActive) errors.Run(_strip!.InvalidateMeasure);
            }
            finally { _notifying = false; }
            errors.ThrowIfAny();
        }
        public DrawingToolBarOverflowMode GetOverflowMode(IDrawingElement item)
        {
            if (item is null) throw new ArgumentNullException(nameof(item));
            return item is DrawingElement element ? DrawingToolBar.GetOverflowMode(element) : DrawingToolBarOverflowMode.Auto;
        }
        private bool Current(long revision) => IsActive && revision == Revision;
        private static bool Same(IReadOnlyList<IDrawingElement> first, IReadOnlyList<IDrawingElement> second)
        {
            if (first.Count != second.Count) return false;
            for (var index = 0; index < first.Count; index++) if (!ReferenceEquals(first[index], second[index])) return false;
            return true;
        }
        public bool PublishPartition(long revision, IReadOnlyList<IDrawingElement> inlineItems, IReadOnlyList<IDrawingElement> overflowItems)
        {
            if (!Current(revision)) return false;
            if (inlineItems is null) throw new ArgumentNullException(nameof(inlineItems));
            if (overflowItems is null) throw new ArgumentNullException(nameof(overflowItems));
            if (_publishing) throw new InvalidOperationException("A ToolBar partition cannot publish recursively.");
            var inline = inlineItems.ToArray(); var overflow = overflowItems.ToArray();
            Validate(inline, overflow);
            if (!Current(revision)) return false;
            var inlineChanged = !Same(_inline, inline);
            var overflowChanged = !Same(_overflowItems, overflow);
            var scene = inlineChanged || overflowChanged ? DrawingTree.GetVisualRoot(_owner!) as IDrawingScene : null;
            var focused = scene?.FocusedElement;
            var focusedItem = FindFocusedItem(focused);
            var movesBetweenHosts = focusedItem is not null && _inline.Contains(focusedItem) != inline.Contains(focusedItem);
            var triggerDisappears = focused is not null && ReferenceEquals(focused, _owner!._overflowButton) && overflow.Length == 0;
            using var update = _owner!.BeginItemsUpdate();
            _publishing = true;
            try
            {
                if (inlineChanged) _inline = Array.AsReadOnly(inline);
                if (overflowChanged) _overflowItems = Array.AsReadOnly(overflow);
                _owner._inlineItems = _inline;
                Present(revision);
                if (!Current(revision)) return false;
                _owner.SetOverflowItems(_overflowItems);
                if (Current(revision) && scene is not null && focused is not null &&
                    (movesBetweenHosts || triggerDisappears) &&
                    (scene.FocusedElement is null || ReferenceEquals(scene.FocusedElement, focused)))
                    RestorePartitionFocus(scene, focused);
                return Current(revision);
            }
            catch (Exception error)
            {
                var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
                cleanup.Run(ClearVisuals);
                if (IsActive) cleanup.Run(_strip!.InvalidateMeasure);
                cleanup.ThrowIfAny(); throw;
            }
            finally { _publishing = false; }
        }
        private IDrawingElement? FindFocusedItem(IDrawingElement? focused)
        {
            for (var item = focused; item is not null; item = item.VisualParent)
                if (ReferenceEquals(item.LogicalParent, _owner)) return item;
            return null;
        }

        private void RestorePartitionFocus(IDrawingScene scene, IDrawingElement focused)
        {
            // Partitioning runs during layout. Revealing focus here can force a parent
            // scroll viewer to lay out the toolbar before the partition has finished.
            bool Transfer(IDrawingElement target) => scene is DrawingScene drawing
                ? drawing.RestoreLogicalFocus(target)
                : ReferenceEquals(DrawingTree.GetVisualRoot(target), scene) && target.Focus() &&
                    ReferenceEquals(scene.FocusedElement, target);

            if (Transfer(focused)) return;
            if (_owner!._overflowButton is { IsVisible: true, IsInputEnabled: true } button && Transfer(button)) return;
            for (var i = _inline.Count - 1; i >= 0; i--)
                if (_inline[i] is { Focusable: true, IsVisible: true, IsInputEnabled: true } item && Transfer(item)) return;
        }

        private void Validate(IDrawingElement[] inline, IDrawingElement[] overflow)
        {
            var visible = _items.Where(item => !item.IsDisposed && item.IsVisible && ReferenceEquals(item.LogicalParent, _owner)).ToArray();
            var indices = new Dictionary<IDrawingElement, int>(DrawingElementIdentityComparer.Instance);
            for (var index = 0; index < visible.Length; index++) indices.Add(visible[index], index);
            var accepted = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
            var canOverflow = CanOverflow;
            if (!canOverflow && overflow.Length != 0) throw new ArgumentException("This template has no complete overflow presentation.");
            for (var groupIndex = 0; groupIndex < 2; groupIndex++)
            {
                var group = groupIndex == 0 ? inline : overflow;
                var previous = -1;
                foreach (var item in group)
                {
                    if (item is null || !indices.TryGetValue(item, out var index) || index <= previous || !accepted.Add(item))
                        throw new ArgumentException("Partitions must contain each current visible item once, in source order.");
                    previous = index;
                    var mode = GetOverflowMode(item);
                    if (mode == DrawingToolBarOverflowMode.Never && groupIndex != 0 ||
                        canOverflow && mode == DrawingToolBarOverflowMode.Always && groupIndex != 1)
                        throw new ArgumentException("Partition violates the item's overflow policy.");
                    var parent = item.VisualParent;
                    if (parent is not null && !(ReferenceEquals(parent, _strip) && _strip!.IsBorrowedChild(item)) &&
                        !(ReferenceEquals(parent, _overflow) && _overflow!.IsBorrowedChild(item)))
                        throw new InvalidOperationException("ToolBar item has an unrelated visual parent.");
                }
            }
            if (accepted.Count != visible.Length) throw new ArgumentException("Partitions must cover all current visible items.");
        }
        private void WithdrawOutgoing(IDrawingBorrowedItemsPresenter? host, IReadOnlyList<IDrawingElement> next, long revision)
        {
            if (host is null) return;
            var wanted = new HashSet<IDrawingElement>(next, DrawingElementIdentityComparer.Instance);
            foreach (var child in host.Children.ToArray())
            {
                if (!Current(revision)) return;
                if (host.IsBorrowedChild(child) && !wanted.Contains(child)) host.Children.Remove(child);
            }
        }
        private void Present(long revision)
        {
            if (!Current(revision)) return;
            var overflow = IsOverflowOpen && CanOverflow ? _overflowItems : Array.Empty<IDrawingElement>();
            // Withdraw both outgoing groups before presenting either. Foreign hosts need
            // no knowledge of another control/presenter and cannot steal its children.
            WithdrawOutgoing(_strip, _inline, revision); WithdrawOutgoing(_overflow, overflow, revision);
            if (!Current(revision)) return;
            _strip!.PresentItems(_inline);
            if (Current(revision) && _overflow is { IsDisposed: false }) _overflow.PresentItems(overflow);
        }
        internal void SynchronizeOverflow()
        {
            if (!IsActive) return;
            // Open/close is not a new member revision and can occur during publication
            // through the owner's HasOverflowItems notification.
            using var update = _owner!.BeginItemsUpdate();
            Present(Revision);
            Notify();
        }
        internal void Revoke() { _active = false; Revision++; }
        private void ClearVisuals()
        {
            var cleanup = new DrawingNotificationBatch();
            foreach (var host in new IDrawingBorrowedItemsPresenter?[] { _strip, _overflow })
            {
                if (host is null) continue;
                cleanup.Run(() => host.PresentItems(Array.Empty<IDrawingElement>()));
                // Even a foreign lease/PresentItems failure cannot leave declared borrowed
                // nodes in a retiring generated tree. Never touch undeclared chrome.
                cleanup.Run(() =>
                {
                    var removals = new DrawingNotificationBatch();
                    foreach (var child in host.Children.ToArray())
                        removals.Run(() => { if (host.IsBorrowedChild(child)) host.Children.Remove(child); });
                    removals.ThrowIfAny();
                });
            }
            cleanup.ThrowIfAny();
        }
        public void Dispose()
        {
            var owner = _owner; if (_disposed || owner is null) return;
            _disposed = true;
            Revoke();
            owner.Items.ContentsChanged -= MembershipChanged;
            var lease = _lease; _lease = null;
            var cleanup = new DrawingNotificationBatch();
            foreach (var item in _items) cleanup.Run(() => item.Invalidated -= ItemInvalidated);
            if (lease is not null) cleanup.Run(lease.Dispose);
            cleanup.Run(ClearVisuals);
            _items = _inline = _overflowItems = Array.Empty<IDrawingElement>();
            _visibility.Clear();
            _owner = null; _strip = null; _overflow = null; Changed = null;
            cleanup.ThrowIfAny();
        }
    }
}
