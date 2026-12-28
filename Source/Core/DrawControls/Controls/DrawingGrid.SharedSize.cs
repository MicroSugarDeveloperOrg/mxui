using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard Grid.IsSharedSizeScope + DefinitionBase.SharedSizeGroup. Grids report the natural size of their grouped
// tracks to the nearest scope ancestor; each grouped track then takes at least the largest size reported by the other
// members. A change of a group's maximum re-measures the other members (it settles after one round).
public partial class DrawingGrid
{
    public static readonly BindableProperty<DrawingElement, bool> IsSharedSizeScopeProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingGrid), "IsSharedSizeScope", false,
            propertyChanged: static (element, _, _) => InvalidateGridsBelow(element));
    public static bool GetIsSharedSizeScope(DrawingElement element) => element.GetValue(IsSharedSizeScopeProperty);
    public static void SetIsSharedSizeScope(DrawingElement element, bool value) => element.SetValue(IsSharedSizeScopeProperty, value);

    private sealed class SharedSizeScope
    {
        private readonly Dictionary<(string Group, bool Horizontal), Dictionary<(DrawingGrid Grid, int Index), double>> _groups = new();
        public double OthersMax(DrawingGrid grid, bool horizontal, string group)
        {
            if (!_groups.TryGetValue((group, horizontal), out var members)) return 0;
            var max = 0d;
            foreach (var entry in members) if (!ReferenceEquals(entry.Key.Grid, grid)) max = Math.Max(max, entry.Value);
            return max;
        }
        /// <summary>Replaces <paramref name="grid"/>'s reports; re-measures other members of groups whose maximum changed.</summary>
        public void Update(DrawingGrid grid, Dictionary<(string Group, bool Horizontal, int Index), double> reports)
        {
            var touched = new HashSet<(string, bool)>(reports.Keys.Select(k => (k.Group, k.Horizontal)));
            foreach (var group in _groups) if (group.Value.Keys.Any(k => ReferenceEquals(k.Grid, grid))) touched.Add(group.Key);
            foreach (var key in touched)
            {
                if (!_groups.TryGetValue(key, out var members)) _groups[key] = members = new();
                var before = members.Count == 0 ? 0 : members.Values.Max();
                foreach (var stale in members.Keys.Where(k => ReferenceEquals(k.Grid, grid)).ToList()) members.Remove(stale);
                foreach (var report in reports) if ((report.Key.Group, report.Key.Horizontal) == key) members[(grid, report.Key.Index)] = report.Value;
                var after = members.Count == 0 ? 0 : members.Values.Max();
                if (members.Count == 0) _groups.Remove(key);
                if (!before.Equals(after))
                    foreach (var other in members.Keys.Select(k => k.Grid).Where(g => !ReferenceEquals(g, grid)).Distinct().ToList())
                        if (!other.IsDisposed) other.InvalidateMeasure();
            }
        }
    }

    private static readonly ConditionalWeakTable<DrawingElement, SharedSizeScope> s_sharedScopes = new();
    private SharedSizeScope? _sharedScope;
    private Dictionary<(string Group, bool Horizontal, int Index), double>? _sharedReports;

    private bool HasSharedGroups => ColumnDefinitions.Any(c => c.SharedSizeGroup is not null) || RowDefinitions.Any(r => r.SharedSizeGroup is not null);

    private SharedSizeScope? FindSharedScope()
    {
        for (var element = VisualParent; element is not null; element = element.VisualParent)
            if (element is DrawingElement candidate && candidate.GetValue(IsSharedSizeScopeProperty))
                return s_sharedScopes.GetValue(candidate, static _ => new SharedSizeScope());
        return null;
    }

    /// <summary>Starts a track computation: resolves the scope and opens a fresh report set.</summary>
    private SharedSizeScope? BeginSharedSize()
    {
        var scope = HasSharedGroups ? FindSharedScope() : null;
        if (!ReferenceEquals(scope, _sharedScope)) LeaveSharedScope();
        _sharedScope = scope;
        _sharedReports = scope is null ? null : new();
        return scope;
    }

    private double SharedMinimum(bool horizontal, int index, string group, double natural)
    {
        _sharedReports?.Add((group, horizontal, index), natural);
        return _sharedScope?.OthersMax(this, horizontal, group) ?? 0;
    }

    private void EndSharedSize()
    {
        if (_sharedScope is { } scope && _sharedReports is { } reports) scope.Update(this, reports);
        _sharedReports = null;
    }

    private void LeaveSharedScope()
    {
        var scope = _sharedScope; _sharedScope = null;
        scope?.Update(this, new());
    }

    public override void OnAncestryChanged() { base.OnAncestryChanged(); LeaveSharedScope(); InvalidateMeasure(); }

    private static void InvalidateGridsBelow(DrawingElement root)
    {
        var pending = new Stack<IDrawingElement>(); pending.Push(root);
        while (pending.Count > 0)
        {
            var element = pending.Pop();
            if (element is DrawingGrid grid) grid.InvalidateMeasure();
            if (element is IDrawingContainer container) foreach (var child in container.Children) pending.Push(child);
        }
    }
}
