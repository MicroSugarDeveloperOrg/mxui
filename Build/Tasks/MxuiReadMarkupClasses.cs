#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>Build-only root metadata. Never loaded into a Mxui application.</summary>
public sealed class MxuiReadMarkupClasses : Microsoft.Build.Utilities.Task
{
    [Required] public ITaskItem[] Sources { get; set; } = Array.Empty<ITaskItem>();
    [Output] public ITaskItem[] Resolved { get; set; } = Array.Empty<ITaskItem>();
    public override bool Execute()
    {
        var result = new List<ITaskItem>();
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var source in Sources)
        {
            var item = new TaskItem(source); result.Add(item);
            var path = item.GetMetadata("FullPath");
            try
            {
                if (string.Equals(Path.GetExtension(path), ".mxaml", StringComparison.OrdinalIgnoreCase) && File.Exists(path) &&
                    (item.GetMetadata("_MxuiDefaultNamespace") == "true" || item.GetMetadata("_MxuiDefaultClass") == "true"))
                {
                    using (var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                    {
                        reader.MoveToContent();
                        var name = reader.GetAttribute("Class", "http://schemas.microsoft.com/winfx/2006/xaml");
                        if (name != null)
                        {
                            var dot = name.LastIndexOf('.');
                            if (dot < 1 || dot == name.Length - 1) throw new FormatException("x:Class needs a fully qualified class name.");
                            if (item.GetMetadata("_MxuiDefaultNamespace") == "true") item.SetMetadata("Namespace", name.Substring(0, dot));
                            if (item.GetMetadata("_MxuiDefaultClass") == "true") item.SetMetadata("ClassName", name.Substring(dot + 1));
                        }
                    }
                }
                var identity = item.GetMetadata("Namespace") + "." + item.GetMetadata("ClassName");
                if (names.TryGetValue(identity, out var previous)) throw new FormatException("Generated class '" + identity + "' is also used by '" + previous + "'. Set Namespace or ClassName explicitly.");
                names.Add(identity, path);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is XmlException || error is FormatException)
            {
                var xml = error as XmlException;
                Log.LogError(null, "MXUI1099", null, path, Math.Max(1, xml?.LineNumber ?? 0),
                    Math.Max(1, xml?.LinePosition ?? 0), 0, 0, error.Message);
            }
        }
        Resolved = result.ToArray();
        return !Log.HasLoggedErrors;
    }
}
