using System;
using System.Collections.Generic;
using System.IO;

namespace MicroSugar.Mxui.Ide.HotReload;

// A snapshot of actual project-reference edges, never all projects in a solution.
// Roots become authorized only after their worker evaluates the Debug/non-AOT opt-in.
public sealed class HotReloadProjectScope
{
    private readonly Dictionary<string, string[]> references;
    private readonly HashSet<string> roots;
    private readonly HashSet<string> ready;
    private readonly DateTimeOffset startedAt;
    private HashSet<string> allowed;
    private static StringComparer Comparer => Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public HotReloadProjectScope(IEnumerable<string> startupProjects, IDictionary<string, string[]> projectReferences, DateTimeOffset? startedAt = null)
    {
        this.startedAt = startedAt ?? DateTimeOffset.UtcNow;
        roots = new HashSet<string>(Comparer);
        foreach (var path in startupProjects) roots.Add(Path.GetFullPath(path));
        references = new Dictionary<string, string[]>(Comparer);
        foreach (var pair in projectReferences)
        {
            var paths = new string[pair.Value.Length];
            for (var i = 0; i < paths.Length; i++) paths[i] = Path.GetFullPath(pair.Value[i]);
            references[Path.GetFullPath(pair.Key)] = paths;
        }
        ready = new HashSet<string>(Comparer); allowed = new HashSet<string>(Comparer);
    }
    public bool IsRoot(string project) => roots.Contains(Path.GetFullPath(project));
    public bool Allows(string project) => allowed.Contains(Path.GetFullPath(project));
    public bool Allows(HotReloadApplyRequest request) => request.CreatedUtc >= startedAt && Allows(request.Project);
    public bool MarkReady(string project)
    {
        project = Path.GetFullPath(project);
        if (!roots.Contains(project) || !ready.Add(project)) return false;
        allowed = Reachable(ready); return true;
    }
    public IEnumerable<string> AllowedProjects => allowed;
    public HashSet<string> ReachableProjects() => Reachable(roots);
    private HashSet<string> Reachable(IEnumerable<string> start)
    {
        var visited = new HashSet<string>(Comparer); var queue = new Queue<string>(start);
        while (queue.Count != 0)
        {
            var project = queue.Dequeue();
            if (!visited.Add(project) || !references.TryGetValue(project, out var dependencies)) continue;
            foreach (var dependency in dependencies) queue.Enqueue(dependency);
        }
        return visited;
    }
}
