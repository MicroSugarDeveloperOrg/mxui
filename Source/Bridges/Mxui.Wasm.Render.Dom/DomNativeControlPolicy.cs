using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

// HTML button's content model forbids interactive descendants. Keep custom button
// subclasses on their existing presentation until they explicitly support native input.
internal static partial class DomNativeControlPolicy
{
    private sealed class ComboIdentity(IDrawingElement owner, int id)
    {
        internal readonly WeakReference<IDrawingElement> Owner = new(owner);
        internal readonly int Id = id;
    }
    private static int _nextComboId;
    private static readonly ConditionalWeakTable<IDrawingElement, ComboIdentity> ComboIds = new();
    private static readonly ConditionalWeakTable<DrawingListBox, ComboIdentity> ComboLists = new();
    private static ComboIdentity ComboId(IDrawingElement combo) => ComboIds.GetValue(combo, static owner =>
    {
        var identity = new ComboIdentity(owner, Interlocked.Increment(ref _nextComboId));
        var list = owner switch { DrawingMultiSelect multi => multi.DropDownList, DrawingComboBox combo => combo.DropDownList, _ => null };
        if (list is not null) ComboLists.Add(list, identity);
        return identity;
    });
    private static IDrawingElement? PopupCombo(IDrawingElement element)
        => element is DrawingListBox list &&
           ComboLists.TryGetValue(list, out var identity) && identity.Owner.TryGetTarget(out var owner) &&
           !owner.IsDisposed && (owner is DrawingComboBox combo && (list.GetType() == typeof(DrawingListBox) || combo is DrawingAutoCompleteBox) && combo.IsDropDownOpen &&
               combo.DropDownPopup.IsOpen && ReferenceEquals(combo.DropDownList, list) ||
               owner is DrawingMultiSelect multi && multi.IsDropDownOpen && multi.DropDownPopup.IsOpen && ReferenceEquals(multi.DropDownList, list)) ? owner : null;
    internal static DrawingPopup? NativePickerListPopup(DrawingListBox list)
        => PopupCombo(list) switch
        {
            DrawingComboBox combo when IsSupported(combo) => combo.DropDownPopup,
            DrawingMultiSelect multi when IsSupported(multi) => multi.DropDownPopup,
            _ => NativeCascaderLevelOwner(list)?.DropDownPopup
        };

    internal static int ComboPopupId(IDrawingElement element) => element is DrawingPickerBase picker ? PickerId(picker).Id :
        element is DrawingListBox column && (NativeTimeColumnOwner(column) is not null || NativeColorPaletteOwner(column) is not null) ? TimeColumnId(column) :
        element is DrawingComboBox or DrawingMultiSelect or DrawingToolBar || element is DrawingListBox level && NativeCascaderLevelOwner(level) is not null ? ComboId(element).Id :
        PopupCombo(element) is { } owner ? ComboId(owner).Id : 0;

    internal static DrawingMultiSelect? NativeMultiOptionOwner(DrawingListBoxItem row)
    {
        if (row.GetType() != typeof(DrawingListBoxItem) || row.IsDisposed || !row.IsVisible ||
            row.SemanticSelectionOwner is not DrawingListBox list || PopupCombo(list) is not DrawingMultiSelect owner ||
            row.SemanticItemIndex < 0 || row.SemanticItemIndex >= owner.Candidates.Count ||
            !ReferenceEquals(row.Item, owner.Candidates[row.SemanticItemIndex])) return null;
        // Inspect the current row lease only; policy queries must never reveal
        // virtual rows or initiate layout while a frame is being presented.
        for (var ancestor = row.VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
            if (ancestor is DrawingListBox parent) return ReferenceEquals(parent, list) ? owner : null;
        return null;
    }
    internal static DrawingAutoCompleteBox? NativeAutoCompleteOptionOwner(DrawingListBoxItem row)
    {
        if (row.GetType() != typeof(DrawingListBoxItem) || row.IsDisposed || !row.IsVisible ||
            row.SemanticSelectionOwner is not DrawingListBox list || PopupCombo(list) is not DrawingAutoCompleteBox owner ||
            row.SemanticItemIndex < 0 || row.SemanticItemIndex >= owner.Suggestions.Count ||
            !ReferenceEquals(row.Item, owner.Suggestions[row.SemanticItemIndex])) return null;
        for (var ancestor = row.VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
            if (ancestor is DrawingListBox parent) return ReferenceEquals(parent, list) ? owner : null;
        return null;
    }
    private static bool DefaultOptionLabel(IDrawingElement element, DrawingComboBox owner, object? item)
        => element is DrawingTextBlock { IsSelectable: false, IsSemanticVisible: false, Focusable: false } && owner.OwnsDefaultOptionLabel(element, item);
    private static bool ComboOptionChildren(IDrawingElement element, DrawingComboBox owner, object? item)
    {
        if (element is not IDrawingContainer container) return true;
        foreach (var child in container.Children)
            if (!child.IsDisposed && child.IsVisible && ReferenceEquals(child.VisualParent, element) &&
                (child.Focusable || !PassiveSemantics(child) && !DefaultOptionLabel(child, owner, item) || !ComboOptionChildren(child, owner, item))) return false;
        return true;
    }
    private static DrawingListBox? ListRowOwner(DrawingListBoxItem row)
    {
        if (row.IsDisposed || !row.IsVisible || !row.IsSemanticVisible ||
            row.SemanticSelectionOwner is not DrawingListBox list || row.SemanticItemIndex < 0 ||
            row.SemanticItemIndex >= list.SemanticItemCount) return null;
        var tab = list.GetType() == typeof(DrawingTabStrip);
        if (row.GetType() != (tab ? typeof(DrawingTabStripItem) : typeof(DrawingListBoxItem))) return null;
        for (var ancestor = row.VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
            if (ancestor is DrawingListBox parent) return ReferenceEquals(parent, list) ? list : null;
        return null;
    }

    private static bool NativeListRow(DrawingListBoxItem row)
    {
        if (ListRowOwner(row) is not { } list) return false;
        if (PopupCombo(list) is { } popup)
            return popup is DrawingComboBox combo && combo.GetType() == typeof(DrawingComboBox) &&
                IsSupported(combo) && ComboOptionChildren(row, combo, row.Item);
        return IsNativeList(list) && (PassiveChildren(row) ||
            list.GetType() == typeof(DrawingListBox) && PopupTreeSelect(list) is null && InteractiveRowContent(row) is not null);
    }

    internal static DrawingControl? NativeStandaloneSelectionRow(IDrawingElement element, out bool interactive)
    {
        interactive = false;
        if (!HitTestPath(element)) return null;
        if (element is DrawingTreeViewRow treeRow && NativeTreeRowOwner(treeRow) is { } tree &&
            PopupTreeSelect(tree) is null)
        {
            if (RowChromeIsPassive(treeRow, treeRow)) return tree;
            interactive = InteractiveRowContent(treeRow) is not null;
            return interactive ? tree : null;
        }
        if (element is DrawingListBoxItem row && ListRowOwner(row) is { } list &&
            list.GetType() == typeof(DrawingListBox) && PopupCombo(list) is null && PopupTreeSelect(list) is null && IsNativeList(list))
        {
            if (PassiveChildren(row)) return list;
            interactive = InteractiveRowContent(row) is not null;
            return interactive ? list : null;
        }
        return null;
    }

    internal static IDrawingElement? InteractiveRowContent(DrawingContentControl row)
    {
        if (row.TemplateNameScope?.Find<DrawingContentPresenter>("PART_ContentPresenter") is not { } presenter ||
            !ReferenceEquals(DrawingTree.ResolveSource(presenter, DrawingSourceReference.TemplatedParent), row) ||
            presenter.Children.Count != 1 || presenter.Children[0] is not { IsDisposed: false, IsVisible: true } content ||
            !ReferenceEquals(content.VisualParent, presenter) ||
            !InteractiveTemplateBranch(content, out var interactive) || !interactive ||
            !RowChromeIsPassive(row, row as DrawingTreeViewRow, presenter)) return null;
        return content;
    }

    private static bool RowChromeIsPassive(IDrawingElement element, DrawingTreeViewRow? treeRow,
        DrawingContentPresenter? interactiveContent = null)
    {
        if (ReferenceEquals(element, interactiveContent) || element is not IDrawingContainer container) return true;
        foreach (var child in container.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, element)) continue;
            if (treeRow is not null && IsTreeExpandPart(child, treeRow)) continue;
            if (child.Focusable || !PassiveSemantics(child) || !RowChromeIsPassive(child, treeRow, interactiveContent)) return false;
        }
        return true;
    }

    internal static bool InteractiveTemplateBranch(IDrawingElement element, out bool interactive)
    {
        interactive = false;
        var type = element.GetType();
        if (type == typeof(DrawingTextBox) && element is DrawingTextBox editor && InteractiveTemplateEditor(editor))
        {
            // Tentatively allow a clipped editor to join a realized row. The
            // editor itself still needs valid native geometry when it is painted.
            interactive = true;
            return true;
        }
        if (element is (DrawingButton or DrawingComboBox or DrawingMultiSelect or DrawingNumericUpDown or DrawingToolBar) &&
            IsSupported(element))
        {
            interactive = true;
            return true;
        }
        if (element is DrawingTextBlock { IsSelectable: false, Focusable: false } &&
            (type == typeof(DrawingTextBlock) || type == typeof(DrawingAccessText))) return true;
        if (!IsInteractiveTemplateContainer(type) || element is not IDrawingContainer container || element.Focusable) return false;
        foreach (var child in container.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, element)) continue;
            if (!InteractiveTemplateBranch(child, out var childInteractive)) return false;
            interactive |= childInteractive;
        }
        return true;
    }

    internal static bool IsInteractiveTemplateContainer(Type type) =>
        type == typeof(DrawingStack) || type == typeof(DrawingGrid) || type == typeof(DrawingBorder) || type == typeof(DrawingWrapPanel);

    private static bool InteractiveTemplateEditor(DrawingTextBox editor)
    {
        if (editor.ScrollViewer is { } scroll)
            return scroll.Content is DrawingTextBoxPresenter presenter && TryGetScrollingEditorInsets(editor, presenter, out _);
        return editor.RichText is null ? HasNativeEditorBrushes(editor) : SupportsRichEditor(editor);
    }

    private static bool IsNativeList(DrawingListBox list)
        => (list.GetType() == typeof(DrawingListBox) || list.GetType() == typeof(DrawingTabStrip)) &&
           !list.IsDisposed && list.IsVisible && list.IsSemanticVisible && HitTestPath(list) &&
           !ComboLists.TryGetValue(list, out _) &&
           list.Scroll is DrawingScrollViewer { IsDisposed: false } viewport && StandardListViewport(viewport, list);

    private static bool IsNativePagination(DrawingPagination owner) =>
        owner.GetType() == typeof(DrawingPagination) && !owner.IsDisposed && owner.IsVisible &&
        owner.TemplateNameScope is not null && HitTestPath(owner);

    internal static DrawingMultiSelect? MultiTagOwner(DrawingTag tag)
        => tag.GetType() == typeof(DrawingTag) && !tag.IsCheckable && !tag.IsDisposed && tag.IsVisible &&
           DrawingTree.ResolveSource(tag, DrawingSourceReference.TemplatedParent) is DrawingMultiSelect owner &&
           owner.GetType() == typeof(DrawingMultiSelect) && !owner.IsDisposed &&
           owner.TemplateNameScope?.Find<IDrawingMultiSelectPresenter>("PART_SelectionPresenter") is DrawingMultiSelectPresenter presenter &&
           presenter.Tags.Any(item => ReferenceEquals(item, tag)) ? owner : null;

    // The owner's semantic identity is presented at the actual header strip,
    // never around its page content. Unknown parts keep their Drawing path.
    internal static DrawingTabControl? NativeTabStripOwner(IDrawingElement? element)
        => element?.GetType() == typeof(DrawingTabStripPresenter) && element is DrawingTabStripPresenter strip &&
           DrawingTree.ResolveSource(strip, DrawingSourceReference.TemplatedParent) is DrawingTabControl owner &&
           owner.GetType() == typeof(DrawingTabControl) && !owner.IsDisposed && owner.IsVisible && owner.IsSemanticVisible &&
           !strip.IsDisposed && strip.IsVisible && HitTestPath(strip) && ReferenceEquals(owner.TemplateNameScope?.Find<IDrawingTabStripPresenter>("PART_TabStrip"), strip)
           ? owner : null;
    internal static DrawingTabControl? NativeTabPanelOwner(IDrawingElement element)
        => element.GetType() == typeof(DrawingContentPresenter) && !element.IsDisposed && element.IsVisible &&
           DrawingTree.ResolveSource(element, DrawingSourceReference.TemplatedParent) is DrawingTabControl owner &&
           ReferenceEquals(owner.TemplateNameScope?.Find<DrawingContentPresenter>("PART_SelectedContentHost"), element) &&
           NativeTabStripOwner(owner.TemplateNameScope?.Find<IDrawingTabStripPresenter>("PART_TabStrip")) is { } live ? live : null;
    private static DrawingTabControl? TabHeaderOwner(DrawingTabHeader header)
        => NativeTabStripOwner(header.VisualParent) is { } owner && ReferenceEquals(header.SemanticSelectionOwner, owner) &&
           ReferenceEquals(owner.GetSemanticItem(header.SemanticItemIndex), header) ? owner : null;
    internal static DrawingToolBar? NativeToolBarTriggerOwner(IDrawingElement element)
        => element is DrawingButton { IsDisposed: false, IsVisible: true, IsSemanticVisible: true } button &&
           button.GetType() == typeof(DrawingButton) &&
           DrawingTree.ResolveSource(button, DrawingSourceReference.TemplatedParent) is DrawingToolBar owner &&
           IsNativeToolBar(owner) && owner.CanOverflow && ReferenceEquals(owner.OverflowButton, button) &&
           HitTestPath(button) && PassiveChildren(button) ? owner : null;

    internal static DrawingToolBar? NativeToolBarPopupOwner(DrawingFlyout popup)
        => popup.GetType() == typeof(DrawingFlyout) && popup is { IsOpen: true, PlacementTarget: { } trigger } &&
           NativeToolBarTriggerOwner(trigger) is { } owner && ReferenceEquals(owner.OverflowPopup, popup) ? owner : null;

    private static bool IsNativeToolBar(DrawingToolBar owner) =>
        (owner.GetType() == typeof(DrawingToolBar) || owner.GetType() == typeof(DrawingCommandBar)) &&
        !owner.IsDisposed && owner.IsVisible &&
        owner.TemplateNameScope?.Find<IDrawingToolBarPresenter>("PART_ItemsPresenter") is { IsDisposed: false } &&
        HitTestPath(owner);

    internal static DrawingSegmented? NativeSegmentedOwner(IDrawingElement? element)
        => element is DrawingSegmentedPresenter presenter && presenter.GetType() == typeof(DrawingSegmentedPresenter) &&
           DrawingTree.ResolveSource(presenter, DrawingSourceReference.TemplatedParent) is DrawingSegmented owner &&
           owner.GetType() == typeof(DrawingSegmented) && !owner.IsDisposed && owner.IsVisible && owner.IsSemanticVisible &&
           !presenter.IsDisposed && presenter.IsVisible && HitTestPath(presenter) &&
           ReferenceEquals(owner.TemplateNameScope?.Find<IDrawingSegmentedPresenter>("PART_ItemsPresenter"), presenter) ? owner : null;

    private static bool HitTestPath(IDrawingElement element)
    {
        for (IDrawingElement? ancestor = element; ancestor is not null; ancestor = ancestor.VisualParent)
            if (!ancestor.IsHitTestVisible) return false;
        return true;
    }

    internal static DrawingExpander? NativeExpanderHeaderOwner(IDrawingElement element)
        => element.GetType() == typeof(DrawingBorder) && !element.IsDisposed && element.IsVisible &&
           DrawingTree.ResolveSource(element, DrawingSourceReference.TemplatedParent) is DrawingExpander owner &&
           owner.GetType() == typeof(DrawingExpander) && !owner.IsDisposed && owner.IsVisible && HitTestPath(element) &&
           owner.Trigger is DisclosureTrigger.Header or DisclosureTrigger.Disabled &&
           ReferenceEquals(owner.TemplateNameScope?.Find<IDrawingElement>("PART_Header"), element) &&
           owner.TemplateNameScope?.Find<DrawingContentPresenter>("PART_ContentPresenter") is { } body &&
           body.GetType() == typeof(DrawingContentPresenter) && !body.IsDisposed &&
           ReferenceEquals(DrawingTree.ResolveSource(body, DrawingSourceReference.TemplatedParent), owner) &&
           PassiveChildren(element) ? owner : null;
    internal static DrawingExpander? NativeExpanderPanelOwner(IDrawingElement element)
        => element.GetType() == typeof(DrawingContentPresenter) && !element.IsDisposed && element.IsVisible &&
           DrawingTree.ResolveSource(element, DrawingSourceReference.TemplatedParent) is DrawingExpander { IsExpanded: true } owner &&
           ReferenceEquals(owner.TemplateNameScope?.Find<DrawingContentPresenter>("PART_ContentPresenter"), element) &&
           owner.TemplateNameScope?.Find<IDrawingElement>("PART_Header") is { } header &&
           NativeExpanderHeaderOwner(header) is { } live ? live : null;

    internal static DrawingTreeSelect? NativeTreeSelectTriggerOwner(IDrawingElement element)
        => element is DrawingButton button && button.GetType() == typeof(DrawingButton) &&
           DrawingTree.ResolveSource(button, DrawingSourceReference.TemplatedParent) is DrawingTreeSelect owner &&
           (owner.GetType() == typeof(DrawingTreeSelect) || owner.GetType() == typeof(DrawingCascader)) &&
           ReferenceEquals(owner.DropDownButton, button) &&
           button is { IsDisposed: false, IsVisible: true, IsSemanticVisible: false, Focusable: false } &&
           button.Command is null && button.Flyout is null && button.IsInputEnabled == owner.IsInputEnabled &&
           !owner.IsDisposed && owner.IsVisible && HitTestPath(button) && PassiveChildren(button) ? owner : null;

    internal static DrawingTreeSelect? NativeTreeSelectPopupOwner(DrawingPopup popup)
        => popup is { IsOpen: true, PlacementTarget: DrawingTreeSelect owner } &&
           ReferenceEquals(owner.DropDownPopup, popup) && owner.DropDownButton is { } button
           ? NativeTreeSelectTriggerOwner(button) : null;

    internal static int TreeSelectPopupId(DrawingTreeSelect owner) => ComboId(owner).Id;

    internal static DrawingTreeSelect? PopupTreeSelect(IDrawingElement element)
    {
        for (var ancestor = element.VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
            if (ancestor is DrawingPopup popup) return NativeTreeSelectPopupOwner(popup);
        return null;
    }

    internal static DrawingCascader? NativeCascaderLevelOwner(DrawingListBox list)
        => !list.IsDisposed && list.IsVisible && list.IsSemanticVisible && HitTestPath(list) &&
           PopupTreeSelect(list) is DrawingCascader owner && owner.OwnsPopupLevel(list) &&
           list.Scroll is DrawingScrollViewer viewport && StandardListViewport(viewport, list) ? owner : null;

    internal static bool IsNativeCascaderOption(DrawingListBoxItem row)
    {
        if (row.GetType() != typeof(DrawingListBoxItem) || row.IsDisposed || !row.IsVisible ||
            row.SemanticSelectionOwner is not DrawingListBox list || row.SemanticItemIndex < 0 ||
            row.SemanticItemIndex >= list.SemanticItemCount || NativeCascaderLevelOwner(list) is null) return false;
        for (var ancestor = row.VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
            if (ancestor is DrawingListBox parent) return ReferenceEquals(parent, list);
        return false;
    }

    internal static DrawingTreeViewPresenter? NativeTreePresenter(DrawingTreeView tree)
        => (tree.GetType() == typeof(DrawingTreeView) || PopupTreeSelect(tree)?.OwnsPopupTree(tree) == true) && !tree.IsDisposed && tree.IsVisible && HitTestPath(tree) &&
           tree.TemplateNameScope?.Find<IDrawingTreeViewPresenter>("PART_ItemsPresenter") is DrawingTreeViewPresenter part &&
           part.GetType() == typeof(DrawingTreeViewPresenter) && !part.IsDisposed && part.IsVisible &&
           ReferenceEquals(DrawingTree.ResolveSource(part, DrawingSourceReference.TemplatedParent), tree) ? part : null;
    internal static DrawingTreeView? NativeTreeOwner(DrawingListBox list)
        => DrawingTree.ResolveSource(list, DrawingSourceReference.TemplatedParent) is DrawingTreeView tree &&
           ReferenceEquals(NativeTreePresenter(tree), list) ? tree : null;
    internal static DrawingTreeView? NativeTreeScrollOwner(DrawingScrollViewer viewport)
        => DrawingTree.ResolveSource(viewport, DrawingSourceReference.TemplatedParent) is DrawingListBox list &&
           ReferenceEquals(list.Scroll, viewport) && StandardListViewport(viewport, list) ? NativeTreeOwner(list) : null;
    internal static DrawingTreeView? NativeTreeRowOwner(DrawingTreeViewRow row)
    {
        if (row.GetType() != typeof(DrawingTreeViewRow) || row.IsDisposed || !row.IsVisible ||
            row.SemanticSelectionOwner is not DrawingTreeView tree || row.Row is null ||
            row.Row.Revision != tree.SemanticItemsVersion || row.SemanticItemIndex < 0) return null;
        for (var ancestor = row.VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
            if (ancestor is DrawingListBox list) return ReferenceEquals(NativeTreePresenter(tree), list) ? tree : null;
        return null;
    }
    private static bool StandardListViewport(DrawingScrollViewer viewport, DrawingListBox list)
        => viewport.GetType() == typeof(DrawingListBoxPresenter) && viewport.Items is DrawingListBoxItems ||
           viewport.GetType() == typeof(DrawingScrollViewer) && viewport.Items is DrawingItemsPresenter rows &&
           rows.GetType() == typeof(DrawingItemsPresenter) && ReferenceEquals(rows.ScrollOwner, viewport) &&
           ReferenceEquals(DrawingTree.ResolveSource(rows, DrawingSourceReference.TemplatedParent), list);
    // Values hold no element references or subscriptions. Unknown/custom policy
    // and dynamic read metadata retain the original scans.
    private static readonly ConditionalWeakTable<IDrawingElement, ScrollPolicy> ScrollPolicies = new();
    private sealed class ScrollPolicy
    {
        internal long EditorRevision = -1, InputRevision = -1;
        internal bool Editor, Passive, Complete, NestedViewport;
    }
    internal const double MaximumNativeScrollExtent = 1_000_000;

    // A rectangular vertical viewport. Browser offsets feed the existing guarded
    // semantic offset and virtualization model; input ownership is checked below.
    internal static DrawingScrollViewer? NativeScrollOwner(IDrawingElement element)
    {
        if (element.GetType() != typeof(DrawingScrollContentPresenter) ||
            element is not DrawingScrollContentPresenter { ScrollOwner: { } owner } presenter ||
            (owner.GetType() != typeof(DrawingScrollViewer) && NativeListBoxOwner(owner) is null && NativeTreeScrollOwner(owner) is null) ||
            owner.IsDisposed || !owner.IsVisible || !owner.IsInputEnabled ||
            owner.Content is IDrawingSpatialViewport ||
            owner.HorizontalOffset != 0 || owner.ScrollableWidth > .001 ||
            owner.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled || owner.ScrollableExtent <= 0 ||
            // Stay below browser-specific CSS scroll-range limits.
            !double.IsFinite(owner.ExtentHeight) || owner.ExtentHeight > MaximumNativeScrollExtent || !double.IsFinite(owner.VerticalOffset) ||
            owner.VerticalOffset < 0 || owner.VerticalOffset > owner.ScrollableExtent + .001 ||
            !CanPresentNativeScroll(presenter, owner)) return null;
        return owner;
    }

    internal static DrawingScrollViewer? NativeAxisScrollOwner(DrawingScrollContentPresenter presenter)
    {
        if (presenter.ScrollOwner is not { Content: not IDrawingSpatialViewport } owner ||
            !presenter.CanHorizontallyScroll || owner.ScrollableWidth <= .001 ||
            !CanPresentAxisContent(presenter, owner)) return null;

        var complete = true;
        return !NativeScrollCanOwnGestures(owner) || PassiveScrollInput(presenter, ref complete, out var nested) && !nested
            ? owner : null;
    }

    internal static DrawingSpatialItemsControl? NativeSpatialScrollItems(DrawingScrollContentPresenter presenter)
    {
        if (presenter.ScrollOwner is not { Content: DrawingSpatialItemsControl items } owner ||
            items.GetType() != typeof(DrawingSpatialItemsControl) || items.ItemsPanelRoot is not null ||
            DrawingFlowLayout.IsRightToLeft(items) != DrawingFlowLayout.IsRightToLeft(presenter) ||
            !(presenter.CanHorizontallyScroll && owner.ScrollableWidth > .001 ||
              presenter.CanVerticallyScroll && owner.ScrollableExtent > .001) ||
            !CanPresentAxisContent(presenter, owner)) return null;

        var complete = false;
        return PassiveScrollInput(presenter, ref complete, out var nested) && !nested ? items : null;
    }

    private static bool CanPresentAxisContent(DrawingScrollContentPresenter presenter, DrawingScrollViewer owner) =>
        presenter.GetType() == typeof(DrawingScrollContentPresenter) && owner.GetType() == typeof(DrawingScrollViewer) &&
        !owner.IsDisposed && owner.IsVisible && owner.IsInputEnabled && owner.Items is null &&
        owner.Content is { IsDisposed: false, IsVisible: true } content && ReferenceEquals(content.VisualParent, presenter) &&
        ReferenceEquals(owner.TemplateNameScope?.Find<DrawingScrollContentPresenter>("PART_ContentPresenter"), presenter) &&
        DrawingFlowLayout.IsRightToLeft(presenter) == DrawingFlowLayout.IsRightToLeft(owner) &&
        CanPresentNativeScroll(presenter, owner);

    internal static DrawingVirtualizingItemsControl? NativeStackScrollItems(DrawingScrollContentPresenter presenter,
        out DrawingListBox? list, out DrawingTreeView? tree)
    {
        list = null;
        tree = null;
        if (presenter.GetType() != typeof(DrawingScrollContentPresenter) ||
            presenter.ScrollOwner is not { IsDisposed: false, IsVisible: true, IsInputEnabled: true,
                Items: { IsDisposed: false, IsVisible: true } items } owner) return null;
        var panel = items.ItemsPanelRoot;
        if (panel is not null && panel.GetType() != typeof(DrawingVirtualizingStackPanel) &&
            panel.GetType() != typeof(DrawingVirtualizingWrapPanel)) return null;

        // Short vertical stacks already have a native single-axis viewport.
        if (items.IsHorizontal
            ? !presenter.CanHorizontallyScroll || owner.ScrollableWidth <= .001 || owner.ScrollableExtent > .001
            : !presenter.CanVerticallyScroll || owner.ExtentHeight <= MaximumNativeScrollExtent ||
                owner.ScrollableExtent <= .001 || owner.ScrollableWidth > .001 || owner.HorizontalOffset != 0)
            return null;
        if (!ReferenceEquals(items.VisualParent, presenter) || panel is not null && !ReferenceEquals(panel.VisualParent, items) ||
            !ReferenceEquals(owner.TemplateNameScope?.Find<DrawingScrollContentPresenter>("PART_ContentPresenter"), presenter) ||
            !CanPresentNativeScroll(presenter, owner)) return null;

        var rtl = DrawingFlowLayout.IsRightToLeft(owner);
        if (DrawingFlowLayout.IsRightToLeft(presenter) != rtl || DrawingFlowLayout.IsRightToLeft(items) != rtl ||
            panel is not null && DrawingFlowLayout.IsRightToLeft(panel) != rtl) return null;

        var complete = false;
        if (!items.IsHorizontal && NativeTreeScrollOwner(owner) is { } candidate)
        {
            if (panel is null || candidate.IsReorderEnabled || NativeTreePresenter(candidate) is not { } treeList) return null;
            tree = candidate;
            list = treeList;
        }
        else
        {
            list = NativeListBoxOwner(owner);
            if (list is null)
                return panel is not null && owner.GetType() == typeof(DrawingScrollViewer) && items.GetType() == typeof(DrawingVirtualizingItemsControl) &&
                    PassiveScrollInput(presenter, ref complete, out var nested) && !nested ? items : null;

            var combo = PopupCombo(list);
            if (panel is null && combo is null) return null;
            if (combo is not null || list.GetType() != typeof(DrawingListBox))
            {
                if (items.IsHorizontal || NativePickerListPopup(list) is null) return null;
            }
        }

        var cacheable = false;
        var nestedViewport = false;
        return PassiveScrollInputCore(presenter, ref complete, ref cacheable, ref nestedViewport, list) &&
            !nestedViewport ? items : null;
    }

    private static bool CanPresentNativeScroll(DrawingScrollContentPresenter presenter, DrawingScrollViewer owner)
    {
        if (!presenter.ClipToBounds || !presenter.CornerRadius.IsZero || presenter.Clip is not null ||
            owner.IsIndependentScrollActive ||
            presenter.LayoutRect is not { Width: > 0, Height: > 0 } rect ||
            !double.IsFinite(rect.Width) || !double.IsFinite(rect.Height) || HasEditor(presenter)) return false;
        for (IDrawingElement? node = presenter; node is not null; node = node.VisualParent)
            if (node is IDrawingTextBox || !node.IsHitTestVisible || !DrawingPresentation.GetTransform(node).IsIdentity ||
                node is DrawingElement drawing && (drawing.Effects.Count != 0 || drawing.OpacityMask is not null)) return false;
        return true;
    }

    // The template's actual Scroll contract, not its name or appearance, ties
    // the viewport to the live selector. Derived selectors/presenters retain
    // their own input contracts. Support both standard ListBox template shapes.
    internal static DrawingListBox? NativeListBoxOwner(DrawingScrollViewer viewport)
    {
        if (DrawingTree.ResolveSource(viewport, DrawingSourceReference.TemplatedParent) is not DrawingListBox list ||
            list.GetType() != typeof(DrawingListBox) && PopupCombo(list) is not (DrawingMultiSelect or DrawingAutoCompleteBox) &&
            NativeCascaderLevelOwner(list) is null ||
            list.IsDisposed || !list.IsVisible || !list.IsInputEnabled || !list.IsSemanticVisible ||
            !ReferenceEquals(list.Scroll, viewport)) return null;
        if (viewport.GetType() == typeof(DrawingListBoxPresenter) && viewport.Items is DrawingListBoxItems) return list;
        return viewport.GetType() == typeof(DrawingScrollViewer) &&
            viewport.Items is DrawingItemsPresenter rows && rows.GetType() == typeof(DrawingItemsPresenter) &&
            ReferenceEquals(rows.ScrollOwner, viewport) &&
            ReferenceEquals(DrawingTree.ResolveSource(rows, DrawingSourceReference.TemplatedParent), list) ? list : null;
    }
    internal static bool NativeScrollCanOwnGestures(DrawingScrollViewer owner) =>
        owner.HorizontalSnapPointsType == SnapPointsType.None && owner.VerticalSnapPointsType == SnapPointsType.None &&
        owner.SnapInterval.X == 0 && owner.SnapInterval.Y == 0;

    internal static bool NativeScrollOwnsInput(IDrawingElement element)
        => NativeScrollOwnsInput(element, out _);

    internal static bool NativeScrollOwnsInput(IDrawingElement element, out bool completeContent)
    {
        completeContent = true;
        if (element is not DrawingScrollContentPresenter { ScrollOwner: { } owner } presenter ||
            !NativeScrollCanOwnGestures(owner)) return false;
        if (presenter.ScrollOwner is { } treeViewport && NativeTreeScrollOwner(treeViewport) is { } tree)
        {
            completeContent = false;
            if (NativeScrollOwner(element) is null || tree.IsReorderEnabled) return false;
            var cacheable = false;
            var nested = false;
            return PassiveScrollInputCore(element, ref completeContent, ref cacheable, ref nested, NativeTreePresenter(tree));
        }
        if (presenter.ScrollOwner is { } viewport && NativeListBoxOwner(viewport) is { } list)
        {
            // Selection stays in the shared model. Only realized passive rows
            // participate; virtual content must never claim full paint coverage.
            // This viewport contains browser overscroll, and its boundary wheel
            // explicitly flushes into Drawing, including a Drawing-owned parent.
            completeContent = false;
            if (NativeScrollOwner(element) is null) return false;
            var cacheable = false; // Row/context leases are revalidated, not memoized.
            using var timing = RenderPerformanceDiagnostics.Begin("Wasm.Dom.ScrollPolicy.Input.Scan", nameof(DomNativeControlPolicy));
            var nested = false;
            return PassiveScrollInputCore(element, ref completeContent, ref cacheable, ref nested, list);
        }
        // Mixed native/Drawing scroll ancestry cannot hand a gesture between
        // two owners. Keep those trees, custom controls and value/selection
        // interactions on the existing input route in this first mapping.
        for (IDrawingElement? node = element; node is not null; node = node.VisualParent)
            if (node is DrawingScrollContentPresenter &&
                (NativeScrollOwner(node) is not { } nodeOwner || !NativeScrollCanOwnGestures(nodeOwner) ||
                 !PassiveScrollInput(node, ref completeContent, out _))) return false;
        return true;
    }
    private static bool PassiveScrollInput(IDrawingElement element, ref bool completeContent, out bool nestedViewport)
    {
        var revision = DrawingInputPolicyRevision.Current;
        var policy = ScrollPolicies.GetOrCreateValue(element);
        if (policy.InputRevision == revision)
        {
            RenderPerformanceDiagnostics.Count("Wasm.Dom.ScrollPolicy.Input.Hit", nameof(DomNativeControlPolicy));
            completeContent &= policy.Complete;
            nestedViewport = policy.NestedViewport;
            return policy.Passive;
        }
        using var timing = RenderPerformanceDiagnostics.Begin("Wasm.Dom.ScrollPolicy.Input.Scan", nameof(DomNativeControlPolicy));
        var complete = true;
        var cacheable = true;
        nestedViewport = false;
        var passive = PassiveScrollInputCore(element, ref complete, ref cacheable, ref nestedViewport);
        if (cacheable && revision == DrawingInputPolicyRevision.Current)
        {
            policy.Passive = passive; policy.Complete = complete; policy.NestedViewport = nestedViewport;
            policy.InputRevision = revision;
        }
        completeContent &= complete;
        return passive;
    }
    private static bool PassiveScrollInputCore(IDrawingElement element, ref bool completeContent, ref bool cacheable, ref bool nestedViewport, DrawingListBox? selectionOwner = null)
    {
        if (cacheable && !TracksPolicy(element, input: true)) cacheable = false;
        // Paint traversal cannot invent unrealized rows or enlarge another
        // viewport. Classify completeness in the same input-policy walk.
        if (element is IDrawingVirtualizingItemsControl or IDrawingVirtualizingPanel or IDrawingSpatialViewport ||
            element is DrawingScrollContentPresenter { ScrollOwner.Items: not null }) completeContent = false;
        // Theme parts follow the known control's input contract, just as native
        // buttons already retain their passive template ink. Unknown user content
        // and custom control subclasses keep Drawing input.
        if (element.GetType().Assembly != typeof(DrawingElement).Assembly && !KnownTemplatePart(element)) return false;
        if (selectionOwner is DrawingTreeViewPresenter treeList && element is DrawingTreeViewRow treeRow)
            return NativeTreeRowOwner(treeRow) is { } tree && ReferenceEquals(NativeTreePresenter(tree), treeList) && RowChromeIsPassive(treeRow, treeRow);
        if (selectionOwner is not null && element is DrawingListBoxItem row)
        {
            if (row.GetType() != typeof(DrawingListBoxItem) || !ReferenceEquals(row.SemanticSelectionOwner, selectionOwner) ||
                // The semantic range includes ItemsSource; Items is the separate declarative collection.
                row.ItemIndex < 0 || row.ItemIndex >= selectionOwner.SemanticItemCount) return false;
            if (PopupCombo(selectionOwner) is not null)
                return IsSupported(row) && HasKnownPickerHitTargets(row,
                    row.TemplateNameScope?.Find<DrawingContentPresenter>("PART_ContentPresenter"));
        }
        else if (element is DrawingButton button)
        {
            if ((element.GetType() != typeof(DrawingButton) && element.GetType() != typeof(DrawingMenuItem)) ||
                button.ClickMode != ClickMode.Release) return false;
        }
        else if (element is DrawingMenu menu && (menu.GetType() != typeof(DrawingMenu) || menu.Mode != DrawingMenuMode.Inline)) return false;
        else if (element is not DrawingScrollViewer && !PassiveSemantics(element)) return false;
        if (element is IDrawingContainer container)
            foreach (var child in container.Children)
            {
                // Hidden foreign children may change visibility without a tracked
                // write, so establish tracking before deciding to skip them.
                if (cacheable && !TracksPolicy(child, input: true)) cacheable = false;
                if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, element)) continue;
                nestedViewport |= child is DrawingScrollContentPresenter;
                if (!PassiveScrollInputCore(child, ref completeContent, ref cacheable, ref nestedViewport, selectionOwner)) return false;
            }
        return true;
    }
    private static bool HasKnownPickerHitTargets(IDrawingElement element, DrawingContentPresenter? rowPresenter)
    {
        if (element is not IDrawingContainer container) return true;
        foreach (var child in container.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !child.IsHitTestVisible || !ReferenceEquals(child.VisualParent, element)) continue;
            if (child.GetType().Assembly != typeof(DrawingElement).Assembly &&
                (!ReferenceEquals(child, rowPresenter) || child is IDrawingPointerInputOwner)) return false;
            if (!HasKnownPickerHitTargets(child, rowPresenter)) return false;
        }
        return true;
    }

    private static bool KnownTemplatePart(IDrawingElement element)
    {
        for (IDrawingElement? part = element; part is not null; part = part.VisualParent)
            if (part.TemplatedParent is { } owner)
                return owner.GetType() == typeof(DrawingButton) || owner.GetType() == typeof(DrawingMenu) ||
                    owner.GetType() == typeof(DrawingMenuItem);
        return false;
    }
    private static bool HasEditor(IDrawingElement element)
    {
        var revision = DrawingInputPolicyRevision.Current;
        var policy = ScrollPolicies.GetOrCreateValue(element);
        if (policy.EditorRevision == revision)
        {
            RenderPerformanceDiagnostics.Count("Wasm.Dom.ScrollPolicy.Editor.Hit", nameof(DomNativeControlPolicy));
            return policy.Editor;
        }
        using var timing = RenderPerformanceDiagnostics.Begin("Wasm.Dom.ScrollPolicy.Editor.Scan", nameof(DomNativeControlPolicy));
        var cacheable = true;
        var editor = HasEditorCore(element, ref cacheable);
        if (cacheable && revision == DrawingInputPolicyRevision.Current)
        {
            policy.Editor = editor;
            policy.EditorRevision = revision;
        }
        return editor;
    }
    private static bool HasEditorCore(IDrawingElement element, ref bool cacheable)
    {
        if (cacheable && !TracksPolicy(element, input: false)) cacheable = false;
        // Native editors are fixed peers outside the ink subtree. Do not let a
        // browser reveal move their surrounding ink ahead of their peer geometry.
        if (element is IDrawingTextBox) return true;
        if (element is IDrawingContainer container)
            foreach (var child in container.Children)
            {
                if (cacheable && !TracksPolicy(child, input: false)) cacheable = false;
                if (!child.IsDisposed && child.IsVisible && ReferenceEquals(child.VisualParent, element) &&
                    HasEditorCore(child, ref cacheable)) return true;
            }
        return false;
    }

    private static bool TracksPolicy(IDrawingElement element, bool input)
    {
        var type = element.GetType();
        if (element is not DrawingElement ||
            (type.Assembly != typeof(DrawingElement).Assembly &&
             (element is not IDrawingInputPolicyTracking tracked || tracked.InputPolicyStateOwner != type)) ||
            DrawingElement.IsVisibleProperty.HasDynamicReadPolicy(type)) return false;
        if (!input) return true;
        return !(element is DrawingButton && DrawingButton.ClickModeProperty.HasDynamicReadPolicy(type)) &&
            !(element is DrawingMenu && DrawingMenu.ModeProperty.HasDynamicReadPolicy(type)) &&
            !(element is DrawingTextBlock && DrawingTextBlock.IsSelectableProperty.HasDynamicReadPolicy(type));
    }

    internal static bool IsNativeCarousel(DrawingCarousel carousel)
        => carousel.GetType() == typeof(DrawingCarousel) && !carousel.IsDisposed && carousel.IsVisible &&
           carousel.IsSemanticVisible && HitTestPath(carousel) &&
           carousel.TemplateNameScope?.Find<DrawingCarouselPresenter>("PART_ItemsPresenter") is { IsDisposed: false };

    private static bool NativeCarouselButton(IDrawingElement button)
        => button is DrawingButton { IsDisposed: false, IsVisible: true, IsSemanticVisible: true } &&
           button.VisualParent is DrawingCarouselNavigation navigation &&
           DrawingTree.ResolveSource(navigation, DrawingSourceReference.TemplatedParent) is DrawingCarousel carousel &&
           IsNativeCarousel(carousel) && ReferenceEquals(carousel.TemplateNameScope?.Find<DrawingCarouselNavigation>("PART_Navigation"), navigation) &&
           HitTestPath(button) && PassiveChildren(button);

    internal static bool IsStandaloneTag(DrawingTag tag)
        => tag.GetType() == typeof(DrawingTag) && !tag.IsDisposed && !tag.IsClosed && tag.IsVisible && tag.IsSemanticVisible &&
           MultiTagOwner(tag) is null && HitTestPath(tag) &&
           tag.TemplateNameScope?.Find<DrawingContentPresenter>("PART_ContentPresenter") is not null && MultiTagChildren(tag, tag);

    internal static bool HasTagPrimaryAction(DrawingTag tag) => tag.IsCheckable || tag.Command is not null;

    internal static bool IsSupported(IDrawingElement element)
    {
        var type = element.GetType();
        if (element is IDrawingSemanticTableElement table) return NativeTable(table);
        if (element is IDrawingSemanticTablePartElement tablePart && tablePart.SemanticRole is DrawingSemanticRole.Row or DrawingSemanticRole.Cell or DrawingSemanticRole.ColumnHeader)
            return NativeTablePart(tablePart);
        if (type == typeof(DrawingColorSpectrum) || type == typeof(DrawingColorSlider) || type == typeof(DrawingColorGradientBar))
        {
            if (element.IsDisposed || !element.IsVisible || element is IDrawingSemanticVisibility { IsSemanticVisible: false } ||
                !HitTestPath(element) || !PassiveChildren(element)) return false;
            // Use the actual registered input geometry; unknown subclasses and
            // interactive templates keep Drawing presentation/input ownership.
            return element switch
            {
                DrawingColorSpectrum spectrum => spectrum.TemplateNameScope?.Find<DrawingColorSpectrumPresenter>("PART_Spectrum") is { IsDisposed: false, IsVisible: true } part &&
                    ReferenceEquals(DrawingTree.ResolveSource(part, DrawingSourceReference.TemplatedParent), spectrum),
                DrawingColorSlider slider => slider.TemplateNameScope?.Find<DrawingRangePresenter>("PART_Track") is { IsDisposed: false, IsVisible: true } part &&
                    ReferenceEquals(DrawingTree.ResolveSource(part, DrawingSourceReference.TemplatedParent), slider),
                DrawingColorGradientBar gradient => gradient.TemplateNameScope is not null,
                _ => false
            };
        }
        if (element is DrawingColorPicker color) return IsStandardPicker(color) && !color.IsDisposed && color.IsVisible &&
            color is not IDrawingSemanticVisibility { IsSemanticVisible: false } && HitTestPath(color) && color.EditorPart is null && ColorTrigger(color) is not null &&
            PickerChildren(color, color) && RegisterPicker(color);
        if (element is DrawingPickerBase picker) return IsStandardPicker(picker) && !picker.IsDisposed && picker.IsVisible && picker is not IDrawingSemanticVisibility { IsSemanticVisible: false } &&
            HitTestPath(picker) && picker.EditorPart is DrawingTextBox pickerEditor && pickerEditor.GetType() == typeof(DrawingTextBox) &&
            CanPresentTextEditor(pickerEditor) && (picker is not DrawingDateRangePicker range ||
                range.EndEditorPart is DrawingTextBox endEditor && endEditor.GetType() == typeof(DrawingTextBox) && CanPresentTextEditor(endEditor)) &&
            PickerChildren(picker, picker) && RegisterPicker(picker);
        if (element is DrawingCalendarDayButton or DrawingCalendarPeriodButton)
            return (NativeCalendarCellOwner(element) is not null || IsStandaloneCalendarButton(element)) &&
                HitTestPath(element) && PassiveChildren(element);
        if (element is DrawingListBox timeColumn && NativeTimeColumnOwner(timeColumn) is not null) return true;
        if (element is DrawingListBox palette && NativeColorPaletteOwner(palette) is not null) return true;
        if (element is DrawingListBox level && NativeCascaderLevelOwner(level) is not null) return true;
        if (element is DrawingTreeView tree) return NativeTreePresenter(tree) is not null;
        if (element is DrawingTreeViewRow treeRow) return NativeTreeRowOwner(treeRow) is { } treeOwner && HitTestPath(treeRow) &&
            (RowChromeIsPassive(treeRow, treeRow) || PopupTreeSelect(treeOwner) is null && InteractiveRowContent(treeRow) is not null);
        if (element is DrawingToolBar toolbar) return IsNativeToolBar(toolbar);
        if (element is DrawingCarousel carousel) return IsNativeCarousel(carousel);
        if (type == typeof(DrawingCarouselArrow) || type == typeof(DrawingCarouselDot)) return NativeCarouselButton(element);
        if (element is DrawingGridSplitter splitter)
            return type == typeof(DrawingGridSplitter) && !splitter.IsDisposed && splitter.IsVisible &&
                   splitter.VisualParent is DrawingGrid && HitTestPath(splitter) && PassiveChildren(splitter);
        if (element is DrawingBreadcrumb breadcrumb)
            return breadcrumb.GetType() == typeof(DrawingBreadcrumb) && !breadcrumb.IsDisposed && breadcrumb.IsVisible && HitTestPath(breadcrumb);
        if (element is DrawingSteps steps)
            return steps.GetType() == typeof(DrawingSteps) && !steps.IsDisposed && steps.IsVisible && HitTestPath(steps) &&
                steps.TemplateNameScope?.Find<DrawingStepsPresenter>("PART_ItemsPresenter") is { IsDisposed: false };
        if (element is DrawingStepsItem step)
            return step.GetType() == typeof(DrawingStepsItem) && !step.IsDisposed && step.IsVisible &&
                step.SemanticSelectionOwner is DrawingSteps stepsOwner && IsSupported(stepsOwner) &&
                ReferenceEquals(stepsOwner.GetSemanticItem(step.ItemIndex), step) && HitTestPath(step) && PassiveChildren(step);
        if (element is DrawingPagination pagination) return IsNativePagination(pagination);
        if (element is DrawingPaginationPageButton page)
            return type == typeof(DrawingPaginationPageButton) && !page.IsDisposed && page.IsVisible && page.IsSemanticVisible &&
                DrawingTree.ResolveSource(page, DrawingSourceReference.TemplatedParent) is DrawingPagination owner &&
                IsNativePagination(owner) && owner.OwnsPageButton(page) && HitTestPath(page) && PassiveChildren(page);
        if (element is DrawingSegmentedItem segment)
            return type == typeof(DrawingSegmentedItem) && !segment.IsDisposed && segment.IsVisible && segment.IsSemanticVisible &&
                NativeSegmentedOwner(segment.VisualParent) is { } segmented && ReferenceEquals(segment.SemanticSelectionOwner, segmented) &&
                ReferenceEquals(segmented.GetSemanticItem(segment.SemanticItemIndex), segment) && HitTestPath(segment) && PassiveChildren(segment);
        if (element is DrawingRadioGroup group) return NativeRadioPresenter(group) is not null;
        if (element is DrawingRadioGroupItem radio)
            return type == typeof(DrawingRadioGroupItem) && !radio.IsDisposed && radio.IsVisible && radio.IsSemanticVisible &&
                radio.SemanticSelectionOwner is DrawingRadioGroup radioGroup && NativeRadioPresenter(radioGroup) is { } presenter &&
                ReferenceEquals(radio.VisualParent, presenter) && ReferenceEquals(presenter.GetSemanticItem(radio.ItemIndex), radio) &&
                radio.IsHitTestVisible && PassiveChildren(radio);
        if (element is DrawingListBoxItem option) return HitTestPath(option) &&
            (NativeMultiOptionOwner(option) is { } multiOwner && IsSupported(multiOwner) && PassiveChildren(option) ||
             NativeAutoCompleteOptionOwner(option) is { } autoOwner && IsSupported(autoOwner) && ComboOptionChildren(option, autoOwner, option.Item) ||
             NativeListRow(option) ||
             (NativeTimeOptionOwner(option) is not null || NativeColorOptionOwner(option) is not null || IsNativeCascaderOption(option)) && PassiveChildren(option));
        if (element is DrawingTag tag)
            return MultiTagOwner(tag) is { } tagOwner ? IsSupported(tagOwner) && MultiTagChildren(tag, tag) :
                IsStandaloneTag(tag) && !HasTagPrimaryAction(tag);
        if (type == typeof(DrawingProgressBar))
            return !element.IsDisposed && element.IsVisible && PassiveChildren(element);
        if (type == typeof(DrawingMenuItem) && element is DrawingMenuItem menuItem)
            return !menuItem.IsDisposed && menuItem.IsVisible && menuItem.IsSemanticVisible && !menuItem.IsGroupHeader &&
                DrawingMenuNavigation.Root(menuItem) is not null && HitTestPath(menuItem) && PassiveChildren(menuItem);
        var popupCombo = PopupCombo(element);
        if (popupCombo is null && element is DrawingListBox standalone && IsNativeList(standalone)) return true;
        if (type != typeof(DrawingButton) && type != typeof(DrawingHyperlinkButton) && type != typeof(DrawingToggleButton) &&
            type != typeof(DrawingRepeatButton) && type != typeof(DrawingSwitch) &&
            type != typeof(DrawingCommandBarButton) && type != typeof(DrawingCommandBarToggleButton) &&
            type != typeof(DrawingCheckBox) && type != typeof(DrawingRadioButton) &&
            type != typeof(DrawingSlider) && type != typeof(DrawingNumericUpDown) && type != typeof(DrawingComboBox) && type != typeof(DrawingAutoCompleteBox) && type != typeof(DrawingMultiSelect) && popupCombo is null &&
            !(type == typeof(DrawingTabHeader) && element is DrawingTabHeader header && TabHeaderOwner(header) is not null)) return false;
        if (element.IsDisposed || !element.IsVisible || element is IDrawingSemanticVisibility { IsSemanticVisible: false }) return false;
        for (IDrawingElement? ancestor = element; ancestor is not null; ancestor = ancestor.VisualParent)
            if (!ancestor.IsHitTestVisible) return false;
        if (popupCombo is not null) return IsSupported(popupCombo);
        if (element is DrawingTabHeader tab) return TabChildren(tab, tab);
        if (element is DrawingMultiSelect multi)
        {
            if (multi.IsSearchEnabled && (multi.EditorPart is not DrawingTextBox multiEditor || multiEditor.GetType() != typeof(DrawingTextBox) || !CanPresentTextEditor(multiEditor))) return false;
            if (multi.TemplateNameScope?.Find<IDrawingMultiSelectPresenter>("PART_SelectionPresenter") is not DrawingMultiSelectPresenter || !MultiChildren(multi, multi)) return false;
            _ = ComboId(multi); return true;
        }
        if (element is DrawingComboBox select)
        {
            if (select is DrawingAutoCompleteBox && !select.IsEditable) return false;
            if (select.IsEditable && (select.EditorPart is not DrawingTextBox selectEditor || selectEditor.GetType() != typeof(DrawingTextBox) ||
                !CanPresentTextEditor(selectEditor))) return false;
            if (!ComboChildren(select, select)) return false;
            _ = ComboId(select); return true;
        }
        return element is DrawingNumericUpDown number
            ? number.EditorPart is DrawingTextBox editor && editor.GetType() == typeof(DrawingTextBox) &&
              CanPresentTextEditor(editor) && NumericChildren(number, number, editor)
            : PassiveChildren(element);
    }

    private static bool TabChildren(IDrawingElement element, DrawingTabHeader owner)
    {
        if (element is not IDrawingContainer container) return true;
        foreach (var child in container.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, element)) continue;
            if (child.GetType() == typeof(DrawingButton) && ReferenceEquals(owner.TemplateNameScope?.Find<DrawingButton>("PART_CloseButton"), child) &&
                ReferenceEquals(DrawingTree.ResolveSource(child, DrawingSourceReference.TemplatedParent), owner) && PassiveChildren(child)) continue;
            if (child.Focusable || !PassiveSemantics(child) || !TabChildren(child, owner)) return false;
        }
        return true;
    }

    private static bool IsTreeExpandPart(IDrawingElement child, DrawingTreeViewRow owner) =>
        child.GetType() == typeof(DrawingToggleButton) &&
        child is DrawingToggleButton { IsSemanticVisible: false, IsTabStop: false } &&
        ReferenceEquals(owner.TemplateNameScope?.Find<DrawingToggleButton>("PART_Expand"), child) &&
        ReferenceEquals(DrawingTree.ResolveSource(child, DrawingSourceReference.TemplatedParent), owner) && PassiveChildren(child);

    private static bool ComboChildren(IDrawingElement element, DrawingComboBox owner)
    {
        if (element is not IDrawingContainer container) return true;
        foreach (var child in container.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, element)) continue;
            if (owner.IsEditable && ReferenceEquals(child, owner.EditorPart)) continue;
            if (child.GetType() == typeof(DrawingButton) && child is DrawingButton { Focusable: false } button &&
                ReferenceEquals(DrawingTree.ResolveSource(child, DrawingSourceReference.TemplatedParent), owner) &&
                ReferenceEquals(button.Command, owner.ClearCommand) && PassiveChildren(button)) continue;
            if (child.Focusable || !PassiveSemantics(child) || !ComboChildren(child, owner)) return false;
        }
        return true;
    }

    private static bool MultiTagChildren(IDrawingElement element, DrawingTag owner)
    {
        if (element is not IDrawingContainer container) return true;
        foreach (var child in container.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, element)) continue;
            if (child.GetType() == typeof(DrawingButton) && child is DrawingButton { Focusable: false } button &&
                ReferenceEquals(owner.TemplateNameScope?.Find<DrawingButton>("PART_CloseButton"), button) &&
                ReferenceEquals(DrawingTree.ResolveSource(button, DrawingSourceReference.TemplatedParent), owner) &&
                ReferenceEquals(button.Command, owner.CloseAction) && PassiveChildren(button)) continue;
            if (child.Focusable || !PassiveSemantics(child) || !MultiTagChildren(child, owner)) return false;
        }
        return true;
    }
    private static bool MultiChildren(IDrawingElement element, DrawingMultiSelect owner)
    {
        if (element is not IDrawingContainer container) return true;
        foreach (var child in container.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, element)) continue;
            if (owner.IsSearchEnabled && ReferenceEquals(child, owner.EditorPart)) continue;
            if (child is DrawingTag tag && ReferenceEquals(MultiTagOwner(tag), owner) && MultiTagChildren(tag, tag)) continue;
            if (child.GetType() == typeof(DrawingButton) && child is DrawingButton { Focusable: false } button &&
                ReferenceEquals(DrawingTree.ResolveSource(button, DrawingSourceReference.TemplatedParent), owner) &&
                (ReferenceEquals(owner.TemplateNameScope?.Find<DrawingButton>("PART_ClearButton"), button) && ReferenceEquals(button.Command, owner.ClearCommand) ||
                 ReferenceEquals(owner.TemplateNameScope?.Find<DrawingButton>("PART_DropDownButton"), button) && ReferenceEquals(button.Command, owner.ToggleDropDownCommand)) && PassiveChildren(button)) continue;
            if (child.Focusable || !PassiveSemantics(child) || !MultiChildren(child, owner)) return false;
        }
        return true;
    }

    // The composite owns one registered editor and template repeat buttons. Keep
    // arbitrary interactive prefixes/custom editors on the existing Drawing path.
    // The real editor remains a separate peer with browser selection/IME ownership.
    private static bool NumericChildren(IDrawingElement element, DrawingNumericUpDown owner, DrawingTextBox editor)
    {
        if (element is not IDrawingContainer container) return true;
        foreach (var child in container.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, element)) continue;
            if (ReferenceEquals(child, editor)) continue;
            if (child.GetType() == typeof(DrawingRepeatButton) &&
                ReferenceEquals(DrawingTree.ResolveSource(child, DrawingSourceReference.TemplatedParent), owner))
            { if (!PassiveChildren(child)) return false; continue; }
            if (child.Focusable || !PassiveSemantics(child) || !NumericChildren(child, owner, editor)) return false;
        }
        return true;
    }

    // A template ScrollViewer owns the editor's offsets. An independent HTML textarea would
    // scroll separately from those parts; retain Drawing ink and the shared IME path there.
    // Password semantics deliberately remain masked even while visual ink is revealed.
    // Do not promote that protected peer to the visible editor or weaken its semantics.
    internal static string? EditorValidationMessage(DrawingTextBox editor)
    {
        var message = editor.ValidationMessage;
        var owner = DrawingTree.ResolveSource(editor, DrawingSourceReference.TemplatedParent);
        if (owner is DrawingPickerBase picker &&
            (ReferenceEquals(picker.EditorPart, editor) ||
             picker is DrawingDateRangePicker range && ReferenceEquals(range.EndEditorPart, editor)))
        {
            message = JoinErrors(message, picker.ValidationMessage);
            if (picker.HasInvalidText)
                message = JoinErrors(message, DrawingControlText.Get(picker,
                    picker is DrawingTimePicker ? "Property.InvalidTime" : "Property.InvalidDate"));
        }
        else if (owner is DrawingColorView color &&
            ReferenceEquals(color.TemplateNameScope?.Find<IDrawingTextEditorPart>("PART_TextBox"), editor))
        {
            message = JoinErrors(message, color.ValidationMessage);
            if (color.HasInvalidText)
                message = JoinErrors(message, DrawingControlText.Get(color, "Property.InvalidColor"));
        }

        // A TreeDataGrid editor can be replaced while the cell still owns the
        // transaction. Read the live occurrence instead of copying its error.
        for (var ancestor = editor.VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
            if (ancestor is IDrawingSemanticTableCellElement)
                return JoinErrors(message, (ancestor as IDrawingSemanticTableCellValidation)?.GetSemanticEditError(editor));
        return message;
    }

    private static string? JoinErrors(string? first, string? second)
        => string.IsNullOrWhiteSpace(first) ? second : string.IsNullOrWhiteSpace(second) || first == second
            ? first : first + "\n" + second;

    internal static bool CanPresentTextEditor(DrawingTextBox editor)
        => !editor.IsPassword && editor.ScrollViewer is null && Supports(editor) && HasNativeGeometry(editor);

    internal static bool CanPresentPasswordEditor(DrawingTextBox editor)
        => editor is { IsPassword: true, IsPasswordRevealed: false, AcceptsReturn: false, PasswordChar: '\u2022', Mask: null } &&
            editor.Wrapping == TextLayoutWrapping.NoWrap && editor.ScrollViewer is null && Supports(editor) && HasNativeGeometry(editor);

    internal static bool TryGetScrollingEditorInsets(DrawingTextBox editor, DrawingTextBoxPresenter presenter, out Thickness insets)
    {
        insets = default;
        if (editor is not { IsPassword: false, AcceptsReturn: true, ScrollViewer: { } viewer } ||
            !ReferenceEquals(viewer.Content, presenter) || !(Supports(editor) || SupportsRichEditor(editor)) ||
            !HasNativeGeometry(presenter) ||
            viewer.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled ||
            viewer.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled ||
            DrawingVisualGeometry.GetBounds(viewer, presenter) is not { IsEmpty: false } viewport) return false;

        // ScrollViewer can overlay its template bars on top of the text viewport.
        // Exclude those strips from the native input's ink and pointer target.
        double left = 0, top = 0, right = 0, bottom = 0;
        if (IntersectBar(viewer.VerticalScrollBar) is { IsEmpty: false } vertical)
        {
            if (vertical.Right >= viewport.Right - .001) right = vertical.Width;
            else if (vertical.Left <= viewport.Left + .001) left = vertical.Width;
            else return false;
        }
        if (IntersectBar(viewer.HorizontalScrollBar) is { IsEmpty: false } horizontal)
        {
            if (horizontal.Bottom >= viewport.Bottom - .001) bottom = horizontal.Height;
            else if (horizontal.Top <= viewport.Top + .001) top = horizontal.Height;
            else return false;
        }
        insets = new Thickness(left, top, right, bottom);
        return left + right < viewport.Width && top + bottom < viewport.Height;

        Rect IntersectBar(DrawingScrollBar? bar)
        {
            if (bar is null || DrawingVisualGeometry.GetBounds(viewer, bar) is not { } bounds) return Rect.Zero;
            var startX = Math.Max(viewport.Left, bounds.Left);
            var startY = Math.Max(viewport.Top, bounds.Top);
            return new Rect(startX, startY, Math.Max(0, Math.Min(viewport.Right, bounds.Right) - startX),
                Math.Max(0, Math.Min(viewport.Bottom, bounds.Bottom) - startY));
        }
    }

    internal static bool CanPresentRichEditor(DrawingTextBox editor)
        => editor.ScrollViewer is null && SupportsRichEditor(editor) && HasNativeGeometry(editor);

    private static bool SupportsRichEditor(DrawingTextBox editor)
        => editor is { IsPassword: false, AcceptsReturn: true, RichText: { } document } &&
            editor.SelectionForegroundBrush is null && !document.Text.Contains('\r') &&
            HasNativeEditorBrushes(editor);

    private static bool Supports(IDrawingTextBox editor) =>
        editor is DrawingTextBox { RichText: null } && HasNativeEditorBrushes(editor);
    private static bool HasNativeEditorBrushes(IDrawingTextBox editor) =>
        editor.Foreground is null or SolidColorBrush && editor.CaretBrush is null or SolidColorBrush &&
        editor.SelectionBrush is null or SolidColorBrush && editor.PlaceholderBrush is null or SolidColorBrush;
    private static bool HasNativeGeometry(IDrawingElement editor)
    {
        IDrawingElement root = editor;
        for (IDrawingElement? node = editor; node is not null; node = node.VisualParent)
        {
            if (DrawingPresentation.GetOpacity(node) != 1 || DrawingPresentation.HasProjection(node) ||
                node is IDrawingGeometryClip { Clip: not null } ||
                node is DrawingElement { OpacityMask: not null } ||
                node is DrawingElement blended && blended.BlendMode != DrawingBlendMode.SourceOver) return false;

            var transform = DrawingPresentation.GetTransform(node);
            // The editor mounts inside the same CSS transform and rectangular
            // clip as its chrome. Positive axis scales preserve visual insets.
            if (transform.M12 != 0 || transform.M21 != 0 ||
                !double.IsFinite(transform.M11) || transform.M11 <= 0 ||
                !double.IsFinite(transform.M22) || transform.M22 <= 0 ||
                !double.IsFinite(transform.OffsetX) || !double.IsFinite(transform.OffsetY)) return false;
            root = node;
        }
        return DrawingVisualGeometry.GetBounds(root, editor) is { IsEmpty: false };
    }
    private static DrawingRadioGroupPresenter? NativeRadioPresenter(DrawingRadioGroup group) =>
        group.GetType() == typeof(DrawingRadioGroup) && !group.IsDisposed && group.IsVisible && group.IsSemanticVisible &&
        group.TemplateNameScope?.Find<DrawingRadioGroupPresenter>("PART_ItemsPresenter") is { IsDisposed: false, IsVisible: true } presenter &&
        HitTestPath(presenter) ? presenter : null;

    private static bool PassiveChildren(IDrawingElement element)
    {
        if (element is not IDrawingContainer container) return true;
        foreach (var child in container.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, element)) continue;
            if (child.Focusable || !PassiveSemantics(child) ||
                !PassiveChildren(child)) return false;
        }
        return true;
    }

    private static bool PassiveSemantics(IDrawingElement element)
    {
        if (element is not IDrawingSemanticElement semantic || semantic.SemanticRole == DrawingSemanticRole.Image) return true;
        // Read-only text advertises editor semantics only while selection is enabled.
        // A normal label or access-key label is phrasing content, not an HTML input.
        // Keep unknown subclasses and hidden interactive controls conservative.
        return element is DrawingTextBlock { IsSelectable: false, IsSemanticVisible: false } &&
            (element.GetType() == typeof(DrawingTextBlock) || element.GetType() == typeof(DrawingAccessText));
    }
}
