using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

internal static class DrawingMenuNavigation
{
    internal static IDrawingElement? NavigationParent(DrawingMenuItem item)
    { var parent = item.LogicalParent; while (parent is DrawingMenuItem { IsGroupHeader: true } group) parent = group.LogicalParent; return parent; }
    internal static DrawingMenuItemCollection? NavigationSiblings(DrawingMenuItem item) => ItemsOf(NavigationParent(item));
    internal static IEnumerable<DrawingMenuItem> Candidates(DrawingMenuItemCollection items)
    {
        foreach (var item in items.OfType<DrawingMenuItem>())
        {
            if (item.IsDisposed || !item.IsVisible) continue;
            if (item.IsGroupHeader) { foreach (var child in Candidates(item.Items)) yield return child; }
            else if (Usable(item)) yield return item;
        }
    }
    internal static DrawingMenuItemCollection? Siblings(DrawingMenuItem item) => ItemsOf(item.LogicalParent);
    internal static DrawingMenuItemCollection? ItemsOf(IDrawingElement? owner) => owner switch
    { DrawingMenu menu => menu.Items, DrawingContextMenu context => context.Items, DrawingMenuItem item => item.Items, _ => null };
    internal static IDrawingElement? Root(IDrawingElement? element)
    {
        for (var depth = 0; element is not null && depth <= 64; depth++, element = element.LogicalParent)
            if (element is DrawingMenu or DrawingContextMenu) return element;
        return null;
    }
    internal static bool BelongsTo(IDrawingElement? element, IDrawingElement root)
    {
        for (; element is not null; element = element.VisualParent)
            if (ReferenceEquals(Root(element), root) || ReferenceEquals(element, root)) return true;
        return false;
    }
    internal static void CloseItems(DrawingMenuItemCollection items)
    {
        var cleanup = new DrawingNotificationBatch();
        foreach (var item in items.ToArray().OfType<DrawingMenuItem>())
        { cleanup.Run(item.CloseSubMenu); cleanup.Run(() => item.SetSelected(false)); }
        cleanup.ThrowIfAny();
    }
    internal static void Detach(IDrawingElement item)
    {
        if (item is DrawingMenuItem menu) { menu.CloseSubMenu(); menu.SetSelected(false); }
        if (item.VisualParent is IDrawingBorrowedChildSource borrowed && borrowed.IsBorrowedChild(item) && item.VisualParent is IDrawingContainer container) container.Children.Remove(item);
    }
    internal static void CloseRoot(IDrawingElement element, bool restoreFocus = true, bool fromPointer = false,
        bool restoreNativeActivation = false)
    {
        switch (Root(element))
        {
            case DrawingMenu menu:
                menu.Close(restoreFocus, onlySuppressHoveredHeaders: fromPointer, restoreNativeActivation: restoreNativeActivation);
                break;
            case DrawingContextMenu context: context.Close(restoreFocus); break;
        }
    }
    internal static DrawingMenuItem? FocusEdge(DrawingMenuItemCollection items, bool last)
    {
        var candidates = Candidates(items).ToArray();
        return FocusRow(candidates.Length == 0 ? null : candidates[last ? candidates.Length - 1 : 0]);
    }
    private static DrawingMenuItem? FocusRow(DrawingMenuItem? item)
    {
        if (item?.VisualRoot is DrawingScene { NativePopupNavigationRoot: not null, IsFocused: false } popup)
        {
            // Native activation can restore remembered focus synchronously. Finish that
            // handoff before placing focus on the row requested by this menu action.
            popup.Focus();
            if (!ReferenceEquals(item.VisualRoot, popup) || !Usable(item)) return null;
        }
        item?.Focus();
        return item;
    }
    internal static bool Usable(DrawingMenuItem item) => !item.IsDisposed && item.IsVisible && item.Focusable && item.IsInputEnabled && item.IsHitTestVisible;
    private static IEnumerable<DrawingMenuItem> SiblingCandidates(DrawingMenuItem item)
    {
        if (item.VisualParent is IDrawingMenuPresenter && item.VisualParent is IDrawingContainer visual)
            return visual.Children.OfType<DrawingMenuItem>().Where(candidate => !candidate.IsGroupHeader && Usable(candidate));
        return NavigationSiblings(item) is { } siblings ? Candidates(siblings) : Enumerable.Empty<DrawingMenuItem>();
    }
    private static DrawingMenuItem? Move(DrawingMenuItem item, int direction, bool open)
    {
        var candidates = SiblingCandidates(item).ToArray();
        if (candidates is not { Length: > 0 }) return null;
        var index = Array.FindIndex(candidates, candidate => ReferenceEquals(candidate, item));
        var next = FocusRow(candidates[(index + direction + candidates.Length) % candidates.Length]);
        if (open && next?.HasSubMenu == true) next.OpenSubMenu();
        return next;
    }
    internal static bool HandleOpenSubMenuKey(DrawingMenuItem owner, KeyEventArgs args, Key action)
    {
        if (args.Handled || args.IsComposing || args.Modifiers != ModifierKeys.None ||
            owner.IsDisposed || !owner.IsSubMenuOpen || owner.UsesInlineChildren ||
            action is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.Escape or Key.Return)) return false;
        // Hover deliberately keeps native focus on the previous header/editor.
        // A keyboard navigation request belongs to the deepest presented menu,
        // not to that stale focused header in the owner scene.
        var level = owner;
        for (var depth = 0; depth < 64; depth++)
        {
            var child = Candidates(level.Items).FirstOrDefault(item => item.IsSubMenuOpen && item.HasSubMenu && !item.UsesInlineChildren);
            if (child is null) break;
            level = child;
        }
        level.CancelHoverCloseChain();
        var key = DrawingFlowLayout.LogicalKey(level, action);
        if (key is Key.Left or Key.Escape)
        {
            if (key == Key.Escape && args.IsRepeat) return true;
            level.SuppressHoverOpenUntilExit(); level.CloseSubMenu(); level.Focus(); return true;
        }
        (Root(level) as DrawingMenu)?.BeginSession();
        if (key is Key.Home or Key.End) { FocusEdge(level.Items, key == Key.End); return true; }
        var current = Candidates(level.Items).FirstOrDefault(item => item.OwnsMenuFocus) ??
            Candidates(level.Items).FirstOrDefault(item => item.IsSelected);
        if (key == Key.Return)
        {
            if (!args.IsRepeat)
                (current ?? FocusEdge(level.Items, last: false))?.OnClick(new ClickEventArgs(isKeyboardOriginated: true));
            return true;
        }
        if (current is null)
        {
            current = FocusEdge(level.Items, key == Key.Up);
            if (key == Key.Right && current?.HasSubMenu == true) current.OpenSubMenu();
            return true;
        }
        return HandleKey(current, args, action);
    }
    internal static bool HandleKey(DrawingMenuItem item, KeyEventArgs args)
        => HandleKey(item, args, args.Key) || HandleMnemonic(item, args);

    internal static bool HandleKey(DrawingMenuItem item, KeyEventArgs args, Key action)
    {
        if ((args.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd | ModifierKeys.Alt)) != 0) return false;
        if (action is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.Escape)
            item.CancelHoverCloseChain();
        switch (DrawingFlowLayout.LogicalKey(item, action))
        {
            case Key.F10: if (!args.IsRepeat) CloseRoot(item); return true;
            case Key.Home: SiblingCandidates(item).FirstOrDefault()?.Focus(); return true;
            case Key.End: SiblingCandidates(item).LastOrDefault()?.Focus(); return true;
            case Key.Escape:
                if (NavigationParent(item) is DrawingMenuItem { IsSubMenuOpen: true } escapeParent)
                { escapeParent.SuppressHoverOpenUntilExit(); escapeParent.CloseSubMenu(); escapeParent.Focus(); }
                else if (Root(item) is DrawingContextMenu { IsOpen: true } ||
                    Root(item) is DrawingMenu menu && (menu.IsOverflowOpen || menu.HasKeyboardSession || !menu.UsesInlineChildren &&
                        (menu.PreviousFocus is not null || Candidates(menu.Items).Any(candidate => candidate.IsSubMenuOpen))))
                    CloseRoot(item);
                // Persistent inline navigation is not a transient menu session.
                // Leave Escape to an open keyboard/overlay or platform Back.
                else return false;
                return true;
            case Key.Down: if (item.IsTopLevel) item.OpenSubMenu(); else Move(item, 1, false); return true;
            case Key.Up: if (item.IsTopLevel) item.OpenSubMenu(true); else Move(item, -1, false); return true;
            case Key.Right:
                if (item.IsTopLevel) Move(item, 1, item.IsSubMenuOpen);
                else if (item.HasSubMenu) item.OpenSubMenu();
                else if (Top(item) is { } nextTop) Move(nextTop, 1, true);
                return true;
            case Key.Left:
                if (item.IsTopLevel) Move(item, -1, item.IsSubMenuOpen);
                else if (NavigationParent(item) is DrawingMenuItem parent)
                { parent.SuppressHoverOpenUntilExit(); parent.CloseSubMenu(); parent.Focus(); }
                else if (Top(item) is { } previousTop) Move(previousTop, -1, true);
                return true;
        }
        return false;
    }

    internal static bool HandleMnemonic(DrawingMenuItem item, KeyEventArgs args)
    {
        if ((args.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd | ModifierKeys.Alt)) != 0) return false;
        // Plain key symbols activate visible siblings' mnemonics while a menu has keyboard focus.
        var symbol = args.KeySymbol;
        if (string.IsNullOrEmpty(symbol) && args.Key >= Key.A && args.Key <= Key.Z) symbol = ((char)args.Key).ToString();
        if (string.IsNullOrEmpty(symbol) || NavigationSiblings(item) is not { } siblings) return false;
        var matches = Candidates(siblings).Where(candidate =>
            string.Equals(HeaderAccessKey(candidate.Header), symbol, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length == 0) return false;
        if (args.IsRepeat) return true;
        var index = Array.FindIndex(matches, candidate => ReferenceEquals(candidate, item));
        var selected = matches[(index + 1) % matches.Length]; selected.Focus();
        if (matches.Length == 1) selected.OnClick(new ClickEventArgs(isKeyboardOriginated: true));
        return true;
    }
    private static DrawingMenuItem? Top(DrawingMenuItem item)
    { while (NavigationParent(item) is DrawingMenuItem parent) item = parent; return item.LogicalParent is DrawingMenu ? item : null; }
    private static string? HeaderAccessKey(object? header) => header switch
    { string text => AccessKeyText.Parse(text).AccessKey, IDrawingAccessText text => text.AccessKey, _ => null };
}
