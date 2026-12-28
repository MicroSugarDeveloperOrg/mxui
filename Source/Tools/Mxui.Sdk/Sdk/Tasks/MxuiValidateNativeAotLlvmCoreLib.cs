using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>Build-time PE identity check. No assembly is loaded or executed.</summary>
public sealed class MxuiValidateNativeAotLlvmCoreLib : Task
{
    [Required] public string CandidatePath { get; set; }
    [Required] public string OriginalPath { get; set; }
    [Required] public string ProjectDirectory { get; set; }
    [Output] public string ResolvedPath { get; set; }
    [Output] public string Sha256 { get; set; }

    public override bool Execute()
    {
        try
        {
            var candidate = Path.GetFullPath(Path.Combine(ProjectDirectory, CandidatePath));
            if (!File.Exists(candidate) || !string.Equals(Path.GetFileName(candidate), "System.Private.CoreLib.dll", StringComparison.Ordinal))
                return Fail("MXUISDK034", "Select an existing file named System.Private.CoreLib.dll; no runtime fallback is performed.");
            var original = AssemblyName.GetAssemblyName(Path.GetFullPath(Path.Combine(ProjectDirectory, OriginalPath)));
            var selected = AssemblyName.GetAssemblyName(candidate);
            if (original.Name != "System.Private.CoreLib" || selected.Name != original.Name || selected.Version != original.Version ||
                !string.Equals(selected.CultureName ?? "", original.CultureName ?? "", StringComparison.Ordinal) ||
                !(selected.GetPublicKey() ?? Array.Empty<byte>()).SequenceEqual(original.GetPublicKey() ?? Array.Empty<byte>()))
                return Fail("MXUISDK035", "The selected CoreLib assembly name, version, culture and public key must match the resolved runtime pack.");
            ResolvedPath = candidate;
            using (var hash = SHA256.Create()) using (var stream = File.OpenRead(candidate))
                Sha256 = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
            Log.LogMessage(MessageImportance.High, "Mxui explicit NativeAOT-LLVM CoreLib: {0} (SHA256 {1})", ResolvedPath, Sha256);
            return true;
        }
        catch (Exception error) { return Fail("MXUISDK035", "Cannot validate the selected CoreLib PE identity: " + error.Message); }
    }

    private bool Fail(string code, string message)
    {
        Log.LogError(null, code, null, CandidatePath, 0, 0, 0, 0, message);
        return false;
    }
}
