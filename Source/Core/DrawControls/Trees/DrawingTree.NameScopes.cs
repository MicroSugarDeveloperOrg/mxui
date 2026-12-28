using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace MicroSugar.Mxui.DrawControls;

public static partial class DrawingTree
{
    private sealed class NameScopeHolder
    {
        internal DrawingNameScope? Value;
    }

    private static readonly ConditionalWeakTable<IDrawingElement, NameScopeHolder> NameScopes = new();

    public static void SetNameScope(IDrawingElement element, DrawingNameScope? scope)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (element.IsDisposed) throw new ObjectDisposedException(nameof(element));
        var holder = NameScopes.GetOrCreateValue(element);
        if (ReferenceEquals(holder.Value, scope)) return;
        holder.Value = scope;
        element.OnAncestryChanged();
    }

    public static DrawingNameScope? GetNameScope(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        return NameScopes.TryGetValue(element, out var holder) ? holder.Value : null;
    }

    /// <summary>Attach generated names to a fresh tree and withdraw them when its root is disposed.</summary>
    public static DrawingNameScope AttachGeneratedNameScope(IDrawingElement root,
        params (string Name, IDrawingElement Element)[] entries)
        =>AttachGeneratedObjectNameScope(root,entries.Select(entry=>(entry.Name,(object)entry.Element)).ToArray());

    public static DrawingNameScope AttachGeneratedObjectNameScope(IDrawingElement root,
        params (string Name,object Element)[] entries)
    {
        if (root is null) throw new ArgumentNullException(nameof(root));
        if (entries is null) throw new ArgumentNullException(nameof(entries));
        if (GetNameScope(root) is not null)
            throw new InvalidOperationException("The generated root already owns a name scope.");

        var scope = new DrawingNameScope();
        var registered = 0;
        void RootDisposed(object? sender, EventArgs args)
        {
            root.Disposed -= RootDisposed;
            if (NameScopes.TryGetValue(root, out var holder) && ReferenceEquals(holder.Value, scope))
                holder.Value = null;
            var cleanup = new DrawingNotificationBatch();
            for (var index = registered - 1; index >= 0; index--)
            {
                var entry = entries[index];
                cleanup.Run(() => scope.UnregisterObject(entry.Name, entry.Element));
            }
            cleanup.ThrowIfAny();
        }

        try
        {
            SetNameScope(root, scope);
            foreach (var (name, element) in entries)
            {
                if (element is DrawingElement drawing) drawing.Name = name;
                scope.RegisterObject(name, element);
                registered++;
            }
            root.Disposed += RootDisposed;
            return scope;
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch();
            for (var index = registered - 1; index >= 0; index--)
            {
                var entry = entries[index];
                cleanup.Run(() => scope.UnregisterObject(entry.Name, entry.Element));
            }
            if (NameScopes.TryGetValue(root, out var holder) && ReferenceEquals(holder.Value, scope))
            {
                holder.Value = null;
                if (!root.IsDisposed) cleanup.Run(root.OnAncestryChanged);
            }
            try { cleanup.ThrowIfAny(); }
            catch (Exception cleanupError) { throw new AggregateException(error, cleanupError); }
            ExceptionDispatchInfo.Capture(error).Throw();
            throw;
        }
    }

    public static DrawingNameScope? GetNearestNameScope(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        for (IDrawingElement? current = element; current is not null;
             current = current.LogicalParent ?? current.TemplatedParent)
            if (GetNameScope(current) is { } scope) return scope;
        return null;
    }

    public static IDrawingElement? FindName(IDrawingElement element, string name)
    {
        if (name is null) throw new ArgumentNullException(nameof(name));
        return GetNearestNameScope(element)?.Find(name);
    }

    /// <summary>Binding source lookup includes nonvisual names; visual tree APIs remain element-only.</summary>
    public static object? ResolveBindingSource(IDrawingElement element,DrawingSourceReference reference)
        =>reference.Kind==DrawingSourceKind.ElementName?GetNearestNameScope(element)?.FindObject(reference.Name!):ResolveSource(element,reference);

    public static IDrawingElement? ResolveSource(IDrawingElement element, DrawingSourceReference reference)
        => ResolveSource(element, reference, out _);

    internal static IDrawingElement? ResolveSource(IDrawingElement element, DrawingSourceReference reference, out bool inOpenPopup)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (reference is null) throw new ArgumentNullException(nameof(reference));
        inOpenPopup = false;
        switch (reference.Kind)
        {
            case DrawingSourceKind.Self: return element;
            case DrawingSourceKind.ElementName: return FindName(element, reference.Name!);
            case DrawingSourceKind.TemplatedParent:
                if (GetTemplateOwner(element) is { } templateOwner) return templateOwner;
                for (IDrawingElement? current = element; current is not null;
                     current = current.VisualParent ?? current.LogicalParent)
                    if (current.TemplatedParent is { } templatedParent) return templatedParent;
                return null;
            case DrawingSourceKind.Ancestor:
                if (reference.AncestorTree == DrawingAncestorTree.Visual)
                    return FindVisualBindingAncestor(element, reference, out inOpenPopup);
                var remaining = reference.AncestorLevel;
                for (var parent = element.LogicalParent ?? element.TemplatedParent; parent is not null;
                     parent = parent.LogicalParent ?? parent.TemplatedParent)
                    if (reference.AncestorType!.IsInstanceOfType(parent) && --remaining == 0) return parent;
                return null;
            default: throw new ArgumentOutOfRangeException(nameof(reference));
        }
    }

    private static IDrawingElement? FindVisualBindingAncestor(IDrawingElement element, DrawingSourceReference reference, out bool inOpenPopup)
    {
        inOpenPopup = false;
        var type = reference.AncestorType!;
        var remaining = reference.AncestorLevel;
        for (var parent = element.VisualParent; parent is not null; parent = parent.VisualParent)
        {
            if (type.IsInstanceOfType(parent) && --remaining == 0) return parent;
            if (parent is IDrawingPopup popup)
            {
                inOpenPopup = popup.IsOpen;
                break;
            }
        }

        // Closed popup content and submenu items can be logically owned inside
        // a different presentation. Only use that chain up to its owning popup.
        remaining = reference.AncestorLevel;
        IDrawingElement? match = null;
        for (var parent = element.LogicalParent; parent is not null; parent = parent.LogicalParent)
        {
            if (match is null && type.IsInstanceOfType(parent) && --remaining == 0) match = parent;
            if (parent is IDrawingPopup) return match;
        }
        return null;
    }
}
