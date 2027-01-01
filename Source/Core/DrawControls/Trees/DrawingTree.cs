using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Read-only tree relation lookup for any IDrawingElement implementation. UI-thread only.</summary>
public static partial class DrawingTree
{
    public static bool TryFindResource(IDrawingElement element, object key, object? theme, out object? value)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (key is null) throw new ArgumentNullException(nameof(key));
        theme ??= (element as IThemeVariantProvider)?.ActualThemeVariant.Key;
        for (IDrawingElement? current = element; current is not null;
             current = current.LogicalParent ?? current.TemplatedParent)
            if (DrawingResourceSubscriptions.GetExistingResources(current) is { } dictionary &&
                dictionary.TryFindResource(key, theme, out value)) return true;
        value = null;
        return false;
    }

    internal sealed class Links
    {
        public IDrawingElement? VisualParent;
        public IDrawingElement? LogicalParent;
        public IDrawingElement? TemplatedParent;
        public DrawingTemplatedControl? TemplateOwner;
        public DrawingTemplatedControl? PresenterOwner;
        public long VisualVersion;
        public long LogicalVersion;
        public long TemplatedVersion;
        public IDrawingRoot? VisualRoot;
        public IDrawingRoot? LogicalRoot;
        public bool Mounted;
        public long RootVersion;
        public readonly long Identity = checked(++_nextLinkIdentity);
        public Dictionary<long, WeakReference<IDrawingElement>>? Dependents;
        public int NextDependentPrune = 64;
    }
    private static readonly ConditionalWeakTable<IDrawingElement, Links> LinksByElement = new();
    // Built-in nodes own their links directly. Foreign IDrawingElement objects
    // keep the weak-table path; neither path adds a global strong owner.
    private static Links GetLinks(IDrawingElement element)
        => element is DrawingElement drawing ? drawing.TreeLinks ??= new Links() : LinksByElement.GetOrCreateValue(element);
    private static bool TryGetLinks(IDrawingElement element, out Links links)
    {
        if (element is DrawingElement drawing) { links = drawing.TreeLinks!; return links is not null; }
        return LinksByElement.TryGetValue(element, out links!);
    }
    private static long _nextLinkIdentity;
    internal static DrawingTemplatedControl? GetTemplateOwner(IDrawingElement element)
        => TryGetLinks(element, out var links) ? links.TemplateOwner : null;
    internal static void SetTemplateOwner(IDrawingElement element, DrawingTemplatedControl? owner)
        => GetLinks(element).TemplateOwner = owner;
    internal static DrawingTemplatedControl? GetPresenterOwner(IDrawingElement element)
        => TryGetLinks(element, out var links) ? links.PresenterOwner : null;
    internal static void SetPresenterOwner(IDrawingElement element, DrawingTemplatedControl? owner)
        => GetLinks(element).PresenterOwner = owner;
    [ThreadStatic] private static bool _mutating;
    public static IDrawingElement? GetVisualParent(IDrawingElement element)
    {
        if (element == null) throw new ArgumentNullException(nameof(element));
        return TryGetLinks(element, out var links) ? links.VisualParent : null;
    }
    public static IDrawingElement? GetLogicalParent(IDrawingElement element)
    {
        if (element == null) throw new ArgumentNullException(nameof(element));
        return TryGetLinks(element, out var links) ? links.LogicalParent : null;
    }
    public static IDrawingElement? GetTemplatedParent(IDrawingElement element)
    {
        if (element == null) throw new ArgumentNullException(nameof(element));
        return TryGetLinks(element, out var links) ? links.TemplatedParent : null;
    }
    internal static void AttachVisual(IDrawingElement child, IDrawingElement parent)
    {
        var links = GetLinks(child);
        links.VisualParent = parent;
        links.VisualVersion++;
        DrawingInputPolicyRevision.Invalidate();
        TrackDependent(parent, child);
    }
    internal static void AttachLogical(IDrawingElement child, IDrawingElement parent)
    {
        (child as DrawingElement)?.PrepareDrawingInheritanceChange();
        var links = GetLinks(child);
        links.LogicalParent = parent;
        links.LogicalVersion++;
        BindableInheritedReadScope.Invalidate();
        TrackDependent(parent, child);
    }
    internal static void DetachVisual(IDrawingElement child, IDrawingElement parent)
    {
        var links = GetLinks(child);
        if (ReferenceEquals(links.VisualParent, parent))
        {
            links.VisualParent = null;
            links.VisualVersion++;
            DrawingInputPolicyRevision.Invalidate();
        }
        RemoveIfEmpty(child, links);
    }
    internal static void DetachLogical(IDrawingElement child, IDrawingElement parent)
    {
        (child as DrawingElement)?.PrepareDrawingInheritanceChange();
        var links = GetLinks(child);
        if (ReferenceEquals(links.LogicalParent, parent))
        {
            links.LogicalParent = null;
            links.LogicalVersion++;
            BindableInheritedReadScope.Invalidate();
        }
        RemoveIfEmpty(child, links);
    }
    public static void SetTemplatedParent(IDrawingElement element, IDrawingElement? parent)
    {
        if (element == null) throw new ArgumentNullException(nameof(element));
        if (element.IsDisposed && parent is not null) throw new ObjectDisposedException(nameof(element));
        if (parent?.IsDisposed == true) throw new ObjectDisposedException(nameof(parent));
        for (var ancestor = parent; ancestor != null; ancestor = ancestor.LogicalParent ?? ancestor.TemplatedParent)
            if (ReferenceEquals(ancestor, element))
                throw new InvalidOperationException("Templated-parent cycle.");
        var links = GetLinks(element);
        var old = links.TemplatedParent;
        if (ReferenceEquals(old, parent)) return;
        (element as DrawingElement)?.PrepareDrawingInheritanceChange();
        links.TemplatedParent = parent;
        links.TemplatedVersion++;
        BindableInheritedReadScope.Invalidate();
        var version = links.TemplatedVersion;
        if (parent is not null) TrackDependent(parent, element);
        RemoveIfEmpty(element, links);
        var batch = new DrawingNotificationBatch();
        batch.Run(() => RefreshRoots(element));
        batch.Run(() => (element as DrawingElement)?.RefreshDrawingInheritanceParent());
        if (GetTemplatedVersion(element) == version)
            batch.Run(() => element.OnTemplatedParentChanged(new DrawingParentChangedEventArgs(old, parent)));
        if (GetTemplatedVersion(element) == version)
            batch.Run(element.OnAncestryChanged);
        batch.ThrowIfAny();
    }
    private static void RemoveIfEmpty(IDrawingElement element, Links links)
    {
        if (links.VisualParent is null && links.LogicalParent is null && links.TemplatedParent is null && links.TemplateOwner is null &&
            links.VisualRoot is null && links.LogicalRoot is null && !links.Mounted &&
            (links.Dependents is null || links.Dependents.Count == 0) &&
            links.VisualVersion == 0 && links.LogicalVersion == 0 && links.TemplatedVersion == 0)
        {
            if (element is DrawingElement drawing) drawing.TreeLinks = null;
            else LinksByElement.Remove(element);
        }
    }
    /// <summary>
    /// 标记"正在做结构变更"。
    ///
    /// <para>
    /// ⚠️ 它保护的是**结构变更那一小段**（Validate / Attach / base.XxxItem / Detach），
    /// <b>不是</b>用户回调 —— 回调（<c>Notify</c>）已经移到区间之外，因此回调里改树是合法的，
    /// 见 <c>DrawingElementCollection</c> 里四个 Item 覆写上方的说明。
    /// 现在唯一还会撞到这道的，是"结构变更期间被用户实现的 getter 反过来改树"这类异常时序。
    /// </para>
    /// </summary>
    internal static void BeginMutation()
    {
        if (_mutating) throw new InvalidOperationException("Drawing tree structure cannot be mutated reentrantly.");
        _mutating = true;
    }
    internal static void EndMutation() => _mutating = false;
}
