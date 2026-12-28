#nullable disable
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>Publishes the style compiler and its dependencies at an immutable path.</summary>
public sealed class MxuiStageCompilerRuntime : Task
{
    [Required] public ITaskItem[] Files { get; set; }
    [Required] public string OutputDirectory { get; set; }
    [Required] public string RuntimeDirectory { get; set; }
    [Required] public string EntryPoint { get; set; }
    [Output] public string StagedEntryPoint { get; set; }

    public override bool Execute()
    {
        try
        {
            var output = Path.GetFullPath(OutputDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var files = Files.Select(item => item.GetMetadata("FullPath")).Distinct(StringComparer.Ordinal)
                .OrderBy(path => path, StringComparer.Ordinal)
                .Select(path => (Name: path.Substring(output.Length), Content: File.ReadAllBytes(path)))
                .ToArray();

            using var hash = SHA256.Create();
            using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
            using var writer = new BinaryWriter(stream, Encoding.UTF8);
            foreach (var file in files)
            {
                writer.Write(file.Name);
                writer.Write(file.Content.Length);
                writer.Write(file.Content);
            }
            writer.Flush();
            stream.FlushFinalBlock();

            var root = Path.GetFullPath(RuntimeDirectory);
            var destination = Path.Combine(root, BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant());
            if (!Directory.Exists(destination))
            {
                var temporary = Path.Combine(root, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(temporary);
                try
                {
                    foreach (var file in files)
                    {
                        var stagedPath = Path.Combine(temporary, file.Name);
                        Directory.CreateDirectory(Path.GetDirectoryName(stagedPath));
                        File.WriteAllBytes(stagedPath, file.Content);
                    }
                    try
                    {
                        Directory.Move(temporary, destination);
                    }
                    catch (IOException) when (Directory.Exists(destination))
                    {
                        // Another build has already published this exact runtime.
                    }
                }
                finally
                {
                    if (Directory.Exists(temporary))
                        Directory.Delete(temporary, recursive: true);
                }
            }

            StagedEntryPoint = Path.Combine(destination, EntryPoint);
            return true;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            Log.LogErrorFromException(exception);
            return false;
        }
    }
}
