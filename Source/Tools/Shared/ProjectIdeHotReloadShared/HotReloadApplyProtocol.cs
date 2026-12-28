using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace MicroSugar.Mxui.Ide.HotReload;

// A developer-tool protocol, shared by the watcher and VSIX; never imported by runtime assemblies.
public sealed class HotReloadGeneratedFile
{
    public string Path { get; set; } = "";
    public string Hash { get; set; } = "";
}
public sealed class HotReloadApplyRequest
{
    public int Version { get; set; } = 1;
    public string Session { get; set; } = "";
    public long Sequence { get; set; }
    public string Project { get; set; } = "";
    public DateTimeOffset CreatedUtc { get; set; }
    public HotReloadGeneratedFile[] Files { get; set; } = Array.Empty<HotReloadGeneratedFile>();
    public string[] RemovedFiles { get; set; } = Array.Empty<string>();
    public bool StructureChanged { get; set; }
}
public sealed class HotReloadApplyAcknowledgement
{
    public string Session { get; set; } = "";
    public long Sequence { get; set; }
    public int IdeProcessId { get; set; }
    public string Status { get; set; } = "";
    public string Message { get; set; } = "";
}
public static class HotReloadApplyProtocol
{
    public const string GeneratorReady = "Mxui: VS session ready.";
    public static string DirectoryFor(string project)
        => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(project))!, ".vs", "mxui-hotreload",
            System.IO.Path.GetFileNameWithoutExtension(project));
    public static string RequestPath(string project) => System.IO.Path.Combine(DirectoryFor(project), "completed.json");
    public static string AcknowledgementPath(string project) => System.IO.Path.Combine(DirectoryFor(project), "acknowledged.json");
    public static string ReadText(string path)
    {
        // Readers must not prevent Windows File.Replace from publishing the next
        // notification. A reader keeps its opened snapshot after replacement.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length > 262144) throw new InvalidDataException("Hot Reload notification is too large.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
    public static bool SamePath(string first, string second)
        => string.Equals(System.IO.Path.GetFullPath(first), System.IO.Path.GetFullPath(second),
            System.IO.Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    public static string HashFile(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }
    // No command, arguments or executable may be supplied by a marker. Only known Compile inputs.
    public static string? Validate(HotReloadApplyRequest request, string project,
        ISet<string> compileInputs, DateTimeOffset now, ISet<string>? previousCompileInputs = null)
    {
        if (request.Version != 1 || !Guid.TryParse(request.Session, out _) || request.Sequence <= 0) return "Invalid completion identity.";
        if (string.IsNullOrWhiteSpace(request.Project) || !SamePath(project, request.Project)) return "The completion belongs to another project.";
        var age = now - request.CreatedUtc;
        if (age > TimeSpan.FromSeconds(30) || age < TimeSpan.FromSeconds(-5)) return "The completion has expired.";
        if (request.Files is null || request.RemovedFiles is null || request.Files.Length + request.RemovedFiles.Length == 0 ||
            request.Files.Length + request.RemovedFiles.Length > 1024) return "Invalid generated file list.";
        foreach (var file in request.Files)
        {
            if (file is null || string.IsNullOrWhiteSpace(file.Path) || file.Path.Length > 4096 || !file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
                !compileInputs.Contains(System.IO.Path.GetFullPath(file.Path))) return "A generated file is not part of this project.";
            if (!File.Exists(file.Path) || file.Hash != HashFile(file.Path)) return "Generated C# changed again; wait for the next completion.";
        }
        foreach (var path in request.RemovedFiles)
            if (!request.StructureChanged || string.IsNullOrWhiteSpace(path) || path.Length > 4096 ||
                !path.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) || File.Exists(path) ||
                previousCompileInputs?.Contains(System.IO.Path.GetFullPath(path)) != true)
                return "A removed generated file was not a known Compile input, or has been recreated.";
        return null;
    }
    public static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, text);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

/// <summary>Bounded duplicate/out-of-order suppression for short-lived watcher sessions.</summary>
public sealed class HotReloadApplyCursor
{
    private readonly Dictionary<string, long> sequences = new(StringComparer.Ordinal);
    private readonly Queue<string> sessions = new();
    public bool TryAdvance(string session, long sequence)
    {
        if (!Guid.TryParse(session, out var id) || sequence <= 0) return false;
        session = id.ToString("N");
        if (sequences.TryGetValue(session, out var prior))
        { if (sequence <= prior) return false; }
        else
        {
            sessions.Enqueue(session);
            if (sessions.Count > 16) sequences.Remove(sessions.Dequeue());
        }
        sequences[session] = sequence;
        return true;
    }
}

// Keep all unsynchronized outputs when a later save supersedes a pending request
// for the same library (for example Page.mxaml followed by Theme.mxcss).
public sealed class HotReloadProjectUpdates
{
    private readonly Dictionary<string, HotReloadGeneratedFile> dirty = new(
        System.IO.Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private readonly HashSet<string> removed = new(
        System.IO.Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private HotReloadApplyRequest? current;
    private bool structureChanged;
    public void Record(HotReloadApplyRequest request)
    {
        foreach (var path in request.RemovedFiles) { var full = System.IO.Path.GetFullPath(path); dirty.Remove(full); removed.Add(full); }
        foreach (var file in request.Files)
        { var full = System.IO.Path.GetFullPath(file.Path); removed.Remove(full); dirty[full] = file; }
        structureChanged |= request.StructureChanged;
        request.StructureChanged = structureChanged;
        request.RemovedFiles = new string[removed.Count]; removed.CopyTo(request.RemovedFiles);
        var files = new HotReloadGeneratedFile[dirty.Count]; dirty.Values.CopyTo(files, 0);
        request.Files = files; current = request;
    }
    public bool IsCurrent(HotReloadApplyRequest request) => ReferenceEquals(current, request);
    public void CommandRequested(HotReloadApplyRequest request)
    {
        if (ReferenceEquals(current, request)) structureChanged = false;
        foreach (var path in request.RemovedFiles) removed.Remove(System.IO.Path.GetFullPath(path));
        foreach (var file in request.Files)
        {
            var path = System.IO.Path.GetFullPath(file.Path);
            if (dirty.TryGetValue(path, out var pending) && pending.Hash == file.Hash) dirty.Remove(path);
        }
    }
    public void Clear() { current = null; dirty.Clear(); removed.Clear(); structureChanged = false; }
}
