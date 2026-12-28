using MicroSugar.Mxui.Ide.HotReload;

namespace MicroSugar.Mxui.HotReload.Watch;

// One writer per project, regardless of whether VS or the existing script owns it.
// The OS releases the lease even when a watcher crashes; no stale PID files to clear.
// FileShare.None is required: on Linux and macOS .NET takes a shared lock for FileShare.Read,
// which a second watcher can also acquire.
public static class GenerationLease
{
    public static FileStream? TryAcquire(string project)
    {
        var directory = HotReloadApplyProtocol.DirectoryFor(project);
        Directory.CreateDirectory(directory);
        try { return new FileStream(Path.Combine(directory, "generation.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return null; }
    }
}
