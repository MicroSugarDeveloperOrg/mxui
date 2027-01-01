#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>
/// Collects HarmonyOS extension ArkTS files, validates conflicts, stages them into
/// $(OhosHapProjectDir)/mxui/extensions/, generates MxuiServiceRegistry.ets, cleans
/// stale files from removed references, and emits read-only MXUISDK018 warnings when
/// declared permissions are missing from module.json5.
/// </summary>
public sealed class MxuiPrepareHarmonyOSExtensions : Microsoft.Build.Utilities.Task
{
    private static readonly Regex ValidIdentifier = new Regex(@"^[A-Za-z_$][A-Za-z0-9_$]*$", RegexOptions.CultureInvariant);
    private static readonly Regex SlugReplace = new Regex(@"[^a-z0-9]+", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> ReservedHostFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "MxuiHost.ets",
        "MxuiServices.ets",
        "MxuiServiceExtension.ets",
        "MxuiServiceRegistry.ets",
        "index.d.ts"
    };
    private static readonly string[] BuiltInPrefixes = new[]
    {
        "permission",
        "backgroundTask",
        "windowSnapshot",
        "print",
        "window",
        "web",
        "clipboard",
        "pasteDismiss",
        "loadFont",
        "nativeTheme",
        "cursor",
        "openUri",
        "systemBars",
        "messageBox",
        "fileDialog"
    };

    public ITaskItem[] Extensions { get; set; } = Array.Empty<ITaskItem>();
    public ITaskItem[] RequiredPermissions { get; set; } = Array.Empty<ITaskItem>();
    [Required] public string HapDirectory { get; set; }
    public bool WarnMissingPermissions { get; set; } = true;

    private sealed class FileEntry
    {
        public string SourcePath;
        public string PackageId;
        public string Slug;
        public string LogicalName;
        public string RelativePath; // "<slug>/<LogicalName>" with forward slashes
        public string ServiceFactory;
        public string[] Prefixes;
    }

    public override bool Execute()
    {
        var entries = new List<FileEntry>();
        var slugToPackage = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var relPathMap = new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in Extensions ?? Array.Empty<ITaskItem>())
        {
            var sourcePath = item.GetMetadata("FullPath");
            if (string.IsNullOrWhiteSpace(sourcePath)) sourcePath = item.ItemSpec;
            var packageId = (item.GetMetadata("PackageId") ?? string.Empty).Trim();
            var logicalName = (item.GetMetadata("LogicalName") ?? string.Empty).Trim().Replace('\\', '/');
            var factory = (item.GetMetadata("ServiceFactory") ?? string.Empty).Trim();
            var prefixRaw = (item.GetMetadata("ServiceKindPrefixes") ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                Log.LogError(null, "MXUISDK015", null, null, 0, 0, 0, 0,
                    "HarmonyOS ArkTS extension file does not exist: '{0}'.", sourcePath);
                continue;
            }
            if (string.IsNullOrWhiteSpace(packageId))
            {
                Log.LogError(null, "MXUISDK015", null, null, 0, 0, 0, 0,
                    "HarmonyOS ArkTS extension '{0}' is missing required PackageId metadata.", sourcePath);
                continue;
            }
            if (string.IsNullOrEmpty(logicalName))
                logicalName = Path.GetFileName(sourcePath);

            if (!IsValidLogicalName(logicalName))
            {
                Log.LogError(null, "MXUISDK015", null, null, 0, 0, 0, 0,
                    "Invalid HarmonyOS ArkTS LogicalName '{0}' in package '{1}'. Must be a relative .ets path without '..' or reserved host names.",
                    logicalName, packageId);
                continue;
            }

            var slug = MakeSlug(packageId);
            if (string.IsNullOrEmpty(slug))
            {
                Log.LogError(null, "MXUISDK015", null, null, 0, 0, 0, 0,
                    "Invalid HarmonyOS ArkTS PackageId '{0}'.", packageId);
                continue;
            }

            if (slugToPackage.TryGetValue(slug, out var existingPkg) &&
                !string.Equals(existingPkg, packageId, StringComparison.OrdinalIgnoreCase))
            {
                Log.LogError(null, "MXUISDK016", null, null, 0, 0, 0, 0,
                    "HarmonyOS ArkTS packages '{0}' and '{1}' map to the same directory slug '{2}'.",
                    existingPkg, packageId, slug);
                continue;
            }
            slugToPackage[slug] = packageId;

            if (!string.IsNullOrEmpty(factory) && !ValidIdentifier.IsMatch(factory))
            {
                Log.LogError(null, "MXUISDK017", null, null, 0, 0, 0, 0,
                    "Invalid ServiceFactory identifier '{0}' in package '{1}'.", factory, packageId);
                continue;
            }

            var prefixes = string.IsNullOrEmpty(prefixRaw)
                ? Array.Empty<string>()
                : prefixRaw.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => p.Trim())
                    .Where(p => p.Length > 0)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

            if (!string.IsNullOrEmpty(factory) && prefixes.Length == 0)
            {
                Log.LogError(null, "MXUISDK017", null, null, 0, 0, 0, 0,
                    "HarmonyOS ArkTS service factory '{0}' in package '{1}' must declare ServiceKindPrefixes so command prefix conflicts can be checked.",
                    factory, packageId);
                continue;
            }

            var relPath = slug + "/" + logicalName;
            var fullSource = Path.GetFullPath(sourcePath);

            if (relPathMap.TryGetValue(relPath, out var prior))
            {
                // Deduplicate identical transitive items (same source file, factory, and prefixes).
                if (string.Equals(prior.SourcePath, fullSource, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(prior.ServiceFactory, factory, StringComparison.Ordinal) &&
                    prior.Prefixes.SequenceEqual(prefixes, StringComparer.Ordinal))
                {
                    continue;
                }
                Log.LogError(null, "MXUISDK016", null, null, 0, 0, 0, 0,
                    "Duplicate HarmonyOS ArkTS target '{0}' declared in package '{1}' (sources: '{2}' and '{3}').",
                    relPath, packageId, prior.SourcePath, fullSource);
                continue;
            }

            var entry = new FileEntry
            {
                SourcePath = fullSource,
                PackageId = packageId,
                Slug = slug,
                LogicalName = logicalName,
                RelativePath = relPath,
                ServiceFactory = factory,
                Prefixes = prefixes
            };
            relPathMap[relPath] = entry;
            entries.Add(entry);
        }

        // Prefix conflict checks (bidirectional StartsWith: e.g. "ble." conflicts with "ble.scan.").
        var declaredPrefixes = new List<(string Prefix, string PackageId, string LogicalName)>();
        foreach (var entry in entries)
        {
            foreach (var prefix in entry.Prefixes)
            {
                foreach (var builtin in BuiltInPrefixes)
                {
                    if (PrefixesConflict(prefix, builtin))
                    {
                        Log.LogError(null, "MXUISDK017", null, null, 0, 0, 0, 0,
                            "HarmonyOS ArkTS service prefix '{0}' in package '{1}' conflicts with built-in host command '{2}'.",
                            prefix, entry.PackageId, builtin);
                    }
                }
                foreach (var other in declaredPrefixes)
                {
                    if (PrefixesConflict(prefix, other.Prefix))
                    {
                        Log.LogError(null, "MXUISDK017", null, null, 0, 0, 0, 0,
                            "HarmonyOS ArkTS service prefix '{0}' in package '{1}' conflicts with '{2}' in package '{3}'.",
                            prefix, entry.PackageId, other.Prefix, other.PackageId);
                    }
                }
                declaredPrefixes.Add((prefix, entry.PackageId, entry.LogicalName));
            }
        }

        if (Log.HasLoggedErrors) return false;

        // Deterministic sort by PackageId (OrdinalIgnoreCase), LogicalName, ServiceFactory.
        entries.Sort((a, b) =>
        {
            int c = StringComparer.OrdinalIgnoreCase.Compare(a.PackageId, b.PackageId);
            if (c != 0) return c;
            c = StringComparer.OrdinalIgnoreCase.Compare(a.LogicalName, b.LogicalName);
            if (c != 0) return c;
            return StringComparer.Ordinal.Compare(a.ServiceFactory, b.ServiceFactory);
        });

        var extRoot = Path.Combine(HapDirectory, "mxui", "extensions");
        var arktsRoot = Path.Combine(extRoot, "arkts");
        Directory.CreateDirectory(extRoot);

        var expectedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var manifestLines = new List<string>();
        foreach (var entry in entries)
        {
            var dest = Path.Combine(arktsRoot, entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            expectedFiles.Add(Path.GetFullPath(dest));
            manifestLines.Add(entry.RelativePath);
            CopyIfDifferent(entry.SourcePath, dest);
        }

        // Remove stale staged files & empty directories.
        if (Directory.Exists(arktsRoot))
        {
            foreach (var file in Directory.GetFiles(arktsRoot, "*", SearchOption.AllDirectories))
            {
                if (!expectedFiles.Contains(Path.GetFullPath(file)))
                    File.Delete(file);
            }
            PruneEmptyDirectories(arktsRoot);
            if (entries.Count == 0 && Directory.Exists(arktsRoot))
                Directory.Delete(arktsRoot, false);
        }

        // Generate MxuiServiceRegistry.ets (content-diff write for incremental build stability).
        var registryPath = Path.Combine(extRoot, "MxuiServiceRegistry.ets");
        WriteIfDifferent(registryPath, BuildRegistry(entries));

        // Write manifest.json listing all managed relative paths.
        var manifestPath = Path.Combine(extRoot, "manifest.json");
        WriteIfDifferent(manifestPath, BuildManifestJson(manifestLines));

        // Read-only permission check against entry/src/main/module.json5.
        if (WarnMissingPermissions && RequiredPermissions != null && RequiredPermissions.Length > 0)
        {
            var moduleJsonPath = Path.Combine(HapDirectory, "entry", "src", "main", "module.json5");
            if (File.Exists(moduleJsonPath))
            {
                var content = File.ReadAllText(moduleJsonPath, Encoding.UTF8);
                var checkedPerms = new HashSet<string>(StringComparer.Ordinal);
                foreach (var permItem in RequiredPermissions)
                {
                    var perm = (permItem.ItemSpec ?? string.Empty).Trim();
                    var pkg = (permItem.GetMetadata("PackageId") ?? string.Empty).Trim();
                    if (string.IsNullOrEmpty(perm) || !checkedPerms.Add(perm)) continue;
                    if (content.IndexOf(perm, StringComparison.Ordinal) < 0)
                    {
                        Log.LogWarning(null, "MXUISDK018", null, moduleJsonPath, 0, 0, 0, 0,
                            "HarmonyOS permission '{0}' required by '{1}' was not found in module.json5. Declare it under requestPermissions with a localized reason and usedScene.abilities.",
                            perm, string.IsNullOrEmpty(pkg) ? "referenced extension" : pkg);
                    }
                }
            }
        }

        return !Log.HasLoggedErrors;
    }

    private static bool IsValidLogicalName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (!name.EndsWith(".ets", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("/", StringComparison.Ordinal) || name.Contains(":")) return false;
        var segments = name.Split('/');
        foreach (var seg in segments)
        {
            if (string.IsNullOrEmpty(seg) || seg == "." || seg == "..") return false;
        }
        if (segments.Length == 1 && ReservedHostFiles.Contains(segments[0])) return false;
        return true;
    }

    private static string MakeSlug(string packageId) =>
        SlugReplace.Replace(packageId.ToLowerInvariant(), "_").Trim('_');

    private static bool PrefixesConflict(string a, string b) =>
        a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal);

    private static string BuildRegistry(List<FileEntry> entries)
    {
        var services = entries.Where(e => !string.IsNullOrEmpty(e.ServiceFactory)).ToList();
        var sb = new StringBuilder();
        sb.Append("// Auto-generated by Mxui.Sdk. Do not edit.\n");
        sb.Append("import { MxuiServiceExtension } from './MxuiServiceExtension';\n");
        for (int i = 0; i < services.Count; i++)
        {
            var svc = services[i];
            var modulePath = "./extensions/" + svc.RelativePath.Substring(0, svc.RelativePath.Length - 4);
            sb.Append("import { ").Append(svc.ServiceFactory).Append(" as ext").Append(i)
              .Append(" } from '").Append(modulePath).Append("';\n");
        }
        sb.Append('\n');
        sb.Append("export function createMxuiServiceExtensions(): MxuiServiceExtension[] {\n");
        if (services.Count == 0)
        {
            sb.Append("  return [];\n");
        }
        else
        {
            sb.Append("  return [\n");
            for (int i = 0; i < services.Count; i++)
                sb.Append("    ext").Append(i).Append("(),\n");
            sb.Append("  ];\n");
        }
        sb.Append("}\n");
        return sb.ToString();
    }

    private static string BuildManifestJson(List<string> relativePaths)
    {
        var sb = new StringBuilder();
        sb.Append("{\"files\":[");
        for (int i = 0; i < relativePaths.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append('"').Append(relativePaths[i].Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
        }
        sb.Append("]}\n");
        return sb.ToString();
    }

    private static void CopyIfDifferent(string source, string dest)
    {
        var bytes = File.ReadAllBytes(source);
        if (File.Exists(dest))
        {
            var existing = File.ReadAllBytes(dest);
            if (BytesEqual(existing, bytes))
                return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        File.WriteAllBytes(dest, bytes);
    }

    private static bool BytesEqual(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    private static void WriteIfDifferent(string path, string content)
    {
        var utf8 = new UTF8Encoding(false);
        if (File.Exists(path) && string.Equals(File.ReadAllText(path, utf8), content, StringComparison.Ordinal))
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, content, utf8);
    }

    private static void PruneEmptyDirectories(string root)
    {
        foreach (var dir in Directory.GetDirectories(root))
        {
            PruneEmptyDirectories(dir);
            if (Directory.GetFiles(dir).Length == 0 && Directory.GetDirectories(dir).Length == 0)
                Directory.Delete(dir, false);
        }
    }
}
