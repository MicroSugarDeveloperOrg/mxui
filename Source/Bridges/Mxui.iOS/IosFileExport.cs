using Foundation;

namespace MicroSugar.Mxui.iOS;

// Clipboard and drag item providers can be read later. Only the batch owns staged files.
internal static class IosFileExport
{
    internal static NSItemProvider Provider(FileExportBatch batch, ExportedFile file)
    {
        if (file.IsDirectory) throw new NotSupportedException("iOS file providers cannot export directories.");
        using var url = NSUrl.FromFilename(file.Path);
        if (IsLocal(file.Path)) return new NSItemProvider(url) { SuggestedName = file.Name };

        var copy = Directory.CreateTempSubdirectory("mxui-export-");
        var lease = new StagedFile(copy);
        try
        {
            var path = Path.Combine(copy.FullName, Path.GetFileName(file.Path));
            var access = url.StartAccessingSecurityScopedResource();
            try { File.Copy(file.Path, path); }
            finally { if (access) url.StopAccessingSecurityScopedResource(); }
            batch.OwnNativeLease(lease);
            using var local = NSUrl.FromFilename(path);
            return new NSItemProvider(local) { SuggestedName = file.Name };
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    private static bool IsLocal(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(home)) return false;
        var relative = Path.GetRelativePath(home, path);
        if (relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            return false;

        // A symlink inside the container may point to an external document.
        foreach (var part in relative.Split(Path.DirectorySeparatorChar))
        {
            home = Path.Combine(home, part);
            if ((File.GetAttributes(home) & FileAttributes.ReparsePoint) != 0) return false;
        }
        return true;
    }

    private sealed class StagedFile(DirectoryInfo directory) : IDisposable
    {
        public void Dispose()
        {
            // iOS can purge the temporary directory before the last batch reference is released.
            if (!Directory.Exists(directory.FullName)) return;
            try { directory.Delete(true); }
            catch (DirectoryNotFoundException) { } // Purged between the check and deletion.
        }
    }
}
