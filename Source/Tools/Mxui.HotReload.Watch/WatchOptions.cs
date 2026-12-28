using System.Text.Json;

namespace MicroSugar.Mxui.HotReload.Watch;

public sealed record WatchOptions(string Project, bool GenerateOnly, bool AutoApply, bool VsOwned, bool Referenced,
    string Configuration, string? Platform, string? Framework, string RunProject, string[] ApplicationArguments, string Ide = "VS")
{
    public static WatchOptions Parse(string[] args)
    {
        if (args.Length == 0) throw new ArgumentException("Specify a project.csproj.");
        var project = Path.GetFullPath(args[0]);
        if (!File.Exists(project) || !project.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Specify an existing .csproj.");
        var generate = false; var apply = false; var owned = false; var referenced = false;
        string ide = "VS";
        string configuration = "Debug"; string? platform = null, framework = null;
        var runProject = project;
        var application = Array.Empty<string>();
        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--generate-only": generate = true; break;
                case "--ide-auto-apply":
                case "--vs-auto-apply": apply = true; break;
                case "--ide-owned":
                case "--vs-owned": owned = true; break;
                case "--ide-referenced":
                case "--vs-referenced": referenced = true; break;
                case "--ide": ide = Value(); break;
                case "--configuration": configuration = Value(); break;
                case "--platform": platform = Value(); break;
                case "--framework": framework = Value(); break;
                case "--run-project": runProject = Path.GetFullPath(Value()); break;
                case "--": application = args[(i + 1)..]; i = args.Length; break;
                default: throw new ArgumentException("Unknown tool option: " + args[i]);
            }
            string Value() => ++i < args.Length && !args[i].StartsWith("--", StringComparison.Ordinal)
                ? args[i] : throw new ArgumentException("Missing option value.");
        }
        if (ide is not ("VS" or "VSCode")) throw new ArgumentException("Unknown IDE bridge.");
        if (apply && !generate) throw new ArgumentException("--vs-auto-apply requires --generate-only.");
        if (owned && (!generate || !apply || application.Length != 0))
            throw new ArgumentException("--vs-owned requires generation-only VS application, without app arguments.");
        if (referenced && !owned) throw new ArgumentException("--vs-referenced requires a VS-owned reference-graph session.");
        if (!File.Exists(runProject) || !runProject.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Specify an existing --run-project .csproj.");
        if (owned && runProject != project) throw new ArgumentException("VS-owned workers do not launch another project.");
        return new(project, generate, apply, owned, referenced, configuration, platform, framework, runProject, application, ide);
    }

    public string[] BuildProperties => new[] { "-p:Configuration=" + Configuration }
        .Concat(Platform is null ? [] : new[] { "-p:Platform=" + Platform })
        .Concat(Framework is null ? [] : new[] { "-p:TargetFramework=" + Framework }).ToArray();

    public static bool IsEnabled(JsonElement properties, bool referenced = false)
    {
        string Get(string name) => properties.TryGetProperty(name, out var value) ? value.GetString() ?? "" : "";
        return Get("Configuration").Equals("Debug", StringComparison.OrdinalIgnoreCase) &&
            (Get("MxuiEnableHotReload").Equals("true", StringComparison.OrdinalIgnoreCase) ||
                (referenced && Get("MxuiEnableHotReload").Length == 0)) &&
            !Get("PublishAot").Equals("true", StringComparison.OrdinalIgnoreCase) &&
            !Get("RunAOTCompilation").Equals("true", StringComparison.OrdinalIgnoreCase) &&
            Get("TargetFramework").Length != 0;
    }
}
