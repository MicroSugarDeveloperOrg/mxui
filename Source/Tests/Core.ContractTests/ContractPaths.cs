namespace MicroSugar.Mxui.ContractTests;

internal static class ContractPaths
{
    // Configuration, target framework and runtime can all change the depth.
    internal static string Repository
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "Microsugar.Mxui.slnx")))
                    return dir.FullName;
            throw new DirectoryNotFoundException($"Repository not found above {AppContext.BaseDirectory}");
        }
    }
}
