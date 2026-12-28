using System.Collections.Concurrent;

namespace MicroSugar.Mxui.HotReload.Watch;

// One recursive watch per source root also discovers new directories and the
// first markup file in a code-only library. Normal edits do not rescan the tree.
internal sealed class MarkupFileWatch : IDisposable
{
    private readonly List<FileSystemWatcher> watchers = new();
    private readonly ConcurrentDictionary<string, bool> pending = new(MarkupProject.Paths);
    private readonly HashSet<string> candidates = new(MarkupProject.Paths);
    private readonly HashSet<string> roots = new(MarkupProject.Paths);
    private readonly HashSet<string> exclusions;
    private readonly HashSet<string> inputs;
    private readonly string project;
    private MarkupInputSnapshot projectSnapshot;
    private static bool IsMarkup(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mxaml" or ".mxcss";
    internal MarkupFileWatch(string project, MarkupProject state, Action signal, Action<Exception> failed)
    {
        this.project = project;
        projectSnapshot = MarkupInputSnapshot.Read([project]);
        exclusions = state.ExcludedDirectories;
        inputs = state.Inputs;
        var directory = Path.GetDirectoryName(project)!;
        roots.Add(directory);
        foreach (var file in inputs)
        {
            var parent = Path.GetDirectoryName(file);
            // A missing external path must not broaden a source watch to an
            // entire drive. Project-root directories are already recursive.
            if (parent is not null && Directory.Exists(parent) && !Inside(parent, directory)) roots.Add(parent);
        }
        roots.RemoveWhere(root => roots.Any(other => !MarkupProject.Paths.Equals(root, other) && Inside(root, other)));
        foreach (var root in roots)
        {
            var watcher = new FileSystemWatcher(root)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size
            };
            void Changed(string path, bool structural)
            {
                if (Ignored(path)) return;
                if (structural && (IsMarkup(path) || !File.Exists(path)))
                { pending[path] = true; signal(); }
                else if (inputs.Contains(path) || IsMarkup(path) || MarkupProject.Paths.Equals(path, project)) signal();
            }
            watcher.Changed += (_, e) => Changed(e.FullPath, false);
            watcher.Created += (_, e) => Changed(e.FullPath, true);
            watcher.Deleted += (_, e) => Changed(e.FullPath, true);
            watcher.Renamed += (_, e) => { Changed(e.OldFullPath, true); Changed(e.FullPath, true); };
            watcher.Error += (_, e) => failed(e.GetException());
            watcher.EnableRaisingEvents = true;
            watchers.Add(watcher);
        }
        foreach (var root in roots) Scan(root, candidates);
    }
    private static bool Inside(string path, string directory) =>
        MarkupProject.Paths.Equals(path, directory) || path.StartsWith(Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    private bool Ignored(string path)
    {
        if (inputs.Contains(path)) return false; // Explicit inputs can live outside the default globs.
        if (exclusions.Any(directory => Inside(path, directory))) return true;
        var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Any(part => part.ToLowerInvariant() is ".vs" or ".git" or "bin" or "obj" or "binary" or "node_modules");
    }
    private void Scan(string directory, ISet<string> result)
    {
        if (!Directory.Exists(directory)) return;
        foreach (var file in Directory.EnumerateFiles(directory)) if (IsMarkup(file) && !Ignored(file)) result.Add(file);
        foreach (var child in Directory.EnumerateDirectories(directory))
            if (!Ignored(child) && (File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0) Scan(child, result);
    }
    internal bool MembershipChanged()
    {
        var currentProject = MarkupInputSnapshot.Read([project]);
        var changed = currentProject.ChangesSince(projectSnapshot).Length != 0;
        projectSnapshot = currentProject;
        foreach (var path in pending.Keys)
        {
            pending.TryRemove(path, out _);
            if (!IsMarkup(path))
            {
                var current = new HashSet<string>(MarkupProject.Paths);
                foreach (var root in roots) Scan(root, current);
                changed |= !candidates.SetEquals(current);
                candidates.Clear(); candidates.UnionWith(current);
            }
            else if (File.Exists(path)) changed |= candidates.Add(path);
            else changed |= candidates.Remove(path);
        }
        return changed;
    }
    internal bool DiffersFrom(MarkupFileWatch previous) => !candidates.SetEquals(previous.candidates);
    public void Dispose() { foreach (var watcher in watchers) watcher.Dispose(); }
}
