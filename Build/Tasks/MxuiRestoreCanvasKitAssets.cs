#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>Build-time only. Restore the three pinned browser assets without requiring Node/npm.</summary>
public sealed class MxuiRestoreCanvasKitAssets : Microsoft.Build.Utilities.Task, ICancelableTask
{
    [Required] public string PackageLockFile { get; set; } = "";
    [Required] public string AssetDirectory { get; set; } = "";
    [Required] public string CacheDirectory { get; set; } = "";
    public string PackageArchive { get; set; } = "";
    private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
    public void Cancel() { _cancellation.Cancel(); }

    public override bool Execute()
    {
        try
        {
            Restore(PackageLockFile, AssetDirectory, CacheDirectory, PackageArchive, _cancellation.Token);
            Log.LogMessage(MessageImportance.High, "CanvasKit browser assets restored from package-lock.json (no npm required).");
            return true;
        }
        catch (Exception error)
        {
            Log.LogError(null, "MXUIWASM001", null, PackageLockFile, 0, 0, 0, 0,
                "CanvasKit restore failed: {0}. Check network access or set CanvasKitPackageArchive to the locked .tgz for offline builds.", error.Message);
            return false;
        }
    }

    // Also exercised offline by contract tests; no MSBuild process or network is needed there.
    public static void Restore(string lockFile, string assetDirectory, string cacheDirectory,
        string packageArchive, CancellationToken cancellation)
    {
        var lockText = File.ReadAllText(lockFile);
        if (lockText.Length > 1024 * 1024) throw new InvalidDataException("Oversized CanvasKit lock file.");
        var entry = Regex.Match(lockText, "\"node_modules/canvaskit-wasm\"\\s*:\\s*\\{(?<body>[^{}]*)",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
        if (!entry.Success) throw new InvalidDataException("The lock file has no canvaskit-wasm entry.");
        Func<string, string> read = key =>
        {
            var match = Regex.Match(entry.Groups["body"].Value, "\"" + key + "\"\\s*:\\s*\"(?<value>[^\"]+)\"",
                RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
            if (!match.Success) throw new InvalidDataException("Missing locked " + key + ".");
            return match.Groups["value"].Value;
        };
        var version = read("version");
        if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+$")) throw new InvalidDataException("Unsupported CanvasKit version.");
        var url = read("resolved");
        var expectedUrl = "https://registry.npmjs.org/canvaskit-wasm/-/canvaskit-wasm-" + version + ".tgz";
        if (!string.Equals(url, expectedUrl, StringComparison.Ordinal)) throw new InvalidDataException("Untrusted CanvasKit package URL.");
        var integrity = read("integrity");
        if (!integrity.StartsWith("sha512-", StringComparison.Ordinal) || Convert.FromBase64String(integrity.Substring(7)).Length != 64)
            throw new InvalidDataException("CanvasKit requires a locked SHA-512 integrity value.");
        var cache = Path.GetFullPath(cacheDirectory);
        var assets = Path.GetFullPath(assetDirectory);
        Directory.CreateDirectory(cache);
        var archive = string.IsNullOrWhiteSpace(packageArchive) ? Path.Combine(cache, "canvaskit-wasm-" + version + ".tgz") : Path.GetFullPath(packageArchive);
        cancellation.ThrowIfCancellationRequested();
        if (!File.Exists(archive))
        {
            if (!string.IsNullOrWhiteSpace(packageArchive)) throw new FileNotFoundException("Offline CanvasKit archive not found.", archive);
            var download = archive + ".download-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var downloadCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                using (var client = new HttpClient { Timeout = TimeSpan.FromMinutes(2) })
                {
                    downloadCancellation.CancelAfter(TimeSpan.FromMinutes(2));
                    using (var response = client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, downloadCancellation.Token).GetAwaiter().GetResult())
                    {
                        response.EnsureSuccessStatusCode();
                        using (var source = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        using (var destination = File.Create(download))
                        {
                            var buffer = new byte[65536]; long bytes = 0; int count;
                            while ((count = source.ReadAsync(buffer, 0, buffer.Length, downloadCancellation.Token).GetAwaiter().GetResult()) != 0)
                            {
                                bytes += count;
                                if (bytes > 64L * 1024 * 1024) throw new InvalidDataException("Oversized CanvasKit archive.");
                                destination.Write(buffer, 0, count);
                            }
                        }
                    }
                }
                Verify(download, integrity);
                File.Move(download, archive);
            }
            finally { if (File.Exists(download)) File.Delete(download); }
        }
        Verify(archive, integrity); // Offline and cached archives must satisfy the same lock.
        cancellation.ThrowIfCancellationRequested();
        var expanded = Path.GetFullPath(Path.Combine(cache, "expand-" + Guid.NewGuid().ToString("N")));
        if (!string.Equals(Path.GetDirectoryName(expanded), cache.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Scratch directory must remain within the resolved cache.");
        Directory.CreateDirectory(expanded);
        try
        {
            var required = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "package/bin/canvaskit.js", "canvaskit.js" },
                { "package/bin/canvaskit.wasm", "canvaskit.wasm" },
                { "package/LICENSE", "LICENSE" }
            };
            var found = new HashSet<string>(StringComparer.Ordinal);
            using (var compressed = File.OpenRead(archive))
            using (var tar = new GZipStream(compressed, CompressionMode.Decompress))
            {
                var header = new byte[512]; var buffer = new byte[65536]; long total = 0;
                while (true)
                {
                    ReadExactly(tar, header, 512);
                    var empty = true; for (var i = 0; i < header.Length; i++) if (header[i] != 0) { empty = false; break; }
                    if (empty) break;
                    var name = Field(header, 0, 100); var prefix = Field(header, 345, 155);
                    if (prefix.Length != 0) name = prefix + "/" + name;
                    var sizeText = Field(header, 124, 12).Trim();
                    var size = sizeText.Length == 0 ? 0 : Convert.ToInt64(sizeText, 8);
                    if (size < 0 || size > 128L * 1024 * 1024 || (total += size) > 256L * 1024 * 1024)
                        throw new InvalidDataException("Oversized CanvasKit tar entry.");
                    string outputName; FileStream output = null;
                    if (required.TryGetValue(name, out outputName))
                    {
                        if (header[156] != 0 && header[156] != (byte)'0') throw new InvalidDataException("CanvasKit asset is not a regular file.");
                        if (size == 0 || !found.Add(name)) throw new InvalidDataException("Empty or duplicate CanvasKit asset.");
                        // Only these exact three archive paths are extracted; never use an archive path as a destination.
                        output = File.Create(Path.Combine(expanded, outputName));
                    }
                    try
                    {
                        var remaining = size;
                        while (remaining > 0)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            var count = (int)Math.Min(remaining, buffer.Length);
                            ReadExactly(tar, buffer, count);
                            if (output != null) output.Write(buffer, 0, count);
                            remaining -= count;
                        }
                    }
                    finally { if (output != null) output.Dispose(); }
                    var padding = (int)((512 - size % 512) % 512);
                    if (padding != 0) ReadExactly(tar, header, padding);
                }
            }
            if (found.Count != required.Count) throw new InvalidDataException("CanvasKit archive does not contain all three required assets.");
            cancellation.ThrowIfCancellationRequested();
            Directory.CreateDirectory(assets);
            foreach (var file in required.Values) File.Copy(Path.Combine(expanded, file), Path.Combine(assets, file), true);
            File.WriteAllText(Path.Combine(assets, ".mxui-canvaskit-restored"), version + "\n" + integrity);
        }
        finally { Directory.Delete(expanded, true); } // Task-created GUID child of the resolved cache only.
    }

    private static void Verify(string path, string integrity)
    {
        if (new FileInfo(path).Length > 64L * 1024 * 1024) throw new InvalidDataException("Oversized CanvasKit archive.");
        using (var sha = SHA512.Create())
        using (var stream = File.OpenRead(path))
            if (!string.Equals("sha512-" + Convert.ToBase64String(sha.ComputeHash(stream)), integrity, StringComparison.Ordinal))
                throw new InvalidDataException("CanvasKit archive SHA-512 does not match package-lock.json; no assets were staged.");
    }
    private static string Field(byte[] data, int start, int length) => Encoding.ASCII.GetString(data, start, length).TrimEnd('\0');
    private static void ReadExactly(Stream source, byte[] buffer, int count)
    {
        var read = 0;
        while (read < count)
        {
            var current = source.Read(buffer, read, count - read);
            if (current == 0) throw new InvalidDataException("Truncated CanvasKit tar archive.");
            read += current;
        }
    }
}
