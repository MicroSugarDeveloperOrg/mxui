using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using MicroSugar.Mxui.Drawing.Css.Compiler;
using MicroSugar.Mxui.HotReload.Watch;
using MicroSugar.Mxui.Ide.HotReload;

// This tool runs outside the application. Generated C# is compiled by the normal debugger/watch agent.
if (args.Length < 1)
{
    Console.Error.WriteLine("mxui-hotreload <project.csproj> [--run-project app.csproj] [--generate-only] [--vs-auto-apply] [-- app arguments]");
    return 2;
}
var options = WatchOptions.Parse(args);
var project = options.Project;
var generateOnly = options.GenerateOnly;
var autoApply = options.AutoApply;
var notifier = autoApply ? new VsHotReloadNotifier(project, options.Ide) : null;
var appArgs = options.ApplicationArguments;
using var lifetime = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; lifetime.Cancel(); };
var token = lifetime.Token;
if (options.VsOwned)
{
    // VS keeps stdin open without writing to it. EOF ends the worker after VS
    // stops debugging, unloads the solution, or terminates unexpectedly.
    _ = Task.Run(async () => { await Console.In.ReadToEndAsync(token); await lifetime.CancelAsync(); }, token);
}
Process? application = null;
MarkupFileWatch? watcher = null;
using var compiler = new DrawingCompilerSession();
try
{
    using var lease = GenerationLease.TryAcquire(project);
    if (lease is null && !options.VsOwned)
    {
        Console.WriteLine("Mxui: another watcher owns this project; using its generation and VS notifications.");
        return 0;
    }
    // F5 has already built the application. Never build/restore a running app
    // from the VS worker or overwrite its binaries.
    if (!options.VsOwned && await Run(["build", options.RunProject, .. options.BuildProperties, "-v:q", "-m:1"], false, token) is not { Exit: 0 }) return 1;
    async Task<(int Exit, string Output)> Query(bool refresh) => await Run(["msbuild", project,
        .. (refresh ? new[] { "-t:PrepareMxuiHotReload", "-p:BuildProjectReferences=false" } : Array.Empty<string>()),
        "-getItem:DrawingStyleSource,DrawingStyleIncludeInput",
        "-getProperty:IntermediateOutputPath,BaseIntermediateOutputPath,OutputPath,MxuiHotReloadRefreshSupported,MxuiStyleCompilerBatching,_MxuiBuildRepositoryCompiler,MxuiEnableHotReload,Configuration,TargetFramework,PublishAot,RunAOTCompilation",
        .. options.BuildProperties, "-v:q"], true, token);
    var query = await Query(false);
    if (query.Exit != 0) { Console.Error.WriteLine(query.Output); return 1; }
    using var json = JsonDocument.Parse(query.Output);
    var properties = json.RootElement.GetProperty("Properties");
    if (options.VsOwned && !WatchOptions.IsEnabled(properties, options.Referenced))
    {
        Console.WriteLine("Mxui: automatic generation disabled; requires Debug, startup opt-in (or an enabled reference-graph library), a selected TargetFramework, and no AOT.");
        return 0;
    }
    // Even a code-only startup project must authorize its referenced UI libraries.
    // A script-owned generator is reused only after the same eligibility check.
    if (options.VsOwned) Console.WriteLine(options.Ide == "VS" ? HotReloadApplyProtocol.GeneratorReady : "Mxui: IDE session ready.");
    if (lease is null)
    {
        Console.WriteLine("Mxui: another watcher owns this project; using its generation and VS notifications.");
        return 0;
    }
    var state = new MarkupProject(json.RootElement, project);
    if (state.Outputs.Count == 0)
    {
        Console.WriteLine("Mxui: no compiled markup/style inputs in this project; waiting for added files.");
        if (!state.CanRefresh) return 0;
    }
    var manifest = Path.Combine(state.Intermediate, Path.GetFileNameWithoutExtension(project) + ".mxui-batch.txt");
    // Only the repository's default compiler is interchangeable with this tool's compiler reference.
    // Custom commands and packaged compiler versions keep their original MSBuild path.
    var fast = state.Fast && File.Exists(manifest);
    // Preserve the evaluated project's base directory for relative manifest entries.
    Directory.SetCurrentDirectory(Path.GetDirectoryName(project)!);
    var previous = MarkupInputSnapshot.Read(state.Inputs);
    var ownedOutputs = state.Outputs.Where(File.Exists).ToDictionary(path => path, HotReloadApplyProtocol.HashFile, MarkupProject.Paths);
    var firstGeneration = true;
    var refreshPending = false;
    var pendingRetired = new HashSet<string>(MarkupProject.Paths);
    var pendingStructural = false;
    var pendingGenerated = new HashSet<string>(MarkupProject.Paths);
    var changes = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    MarkupFileWatch Watch(MarkupProject current) => new(project, current, () => changes.Writer.TryWrite(true), error =>
    {
        Console.Error.WriteLine("Markup watch failed: " + error.Message); lifetime.Cancel();
    });
    watcher = Watch(state);
    if (state.CanRefresh)
    {
        // Close the initial evaluation/subscription gap without regenerating or
        // resolving references when the file set stayed unchanged.
        var observed = await Query(false);
        if (observed.Exit != 0) { Console.Error.WriteLine(observed.Output); return 1; }
        using var observedJson = JsonDocument.Parse(observed.Output);
        var observedState = new MarkupProject(observedJson.RootElement, project);
        refreshPending = !state.Inputs.SetEquals(observedState.Inputs) || !state.Outputs.SetEquals(observedState.Outputs);
    }
    changes.Writer.TryWrite(true); // Close the snapshot/watcher subscription race.
    Console.WriteLine($"Mxui: watching {state.Inputs.Count} markup/style inputs; generated C# feeds the debugger's Hot Reload agent.");
    Console.WriteLine(fast ? "Mxui: compiler session ready; unchanged saves are ignored (no MSBuild per markup edit)." :
        "Mxui: using the project's custom/packaged MSBuild compiler pipeline.");
    if (generateOnly)
        Console.WriteLine(autoApply ? $"Mxui: generation only with {options.Ide} bridge; requires the updated Mxui IDE extension. Command acknowledgement does not mean the runtime patch succeeded." :
            "Mxui: generation only. After generated C# changes, click VS Hot Reload to apply; regenerated does NOT mean applied.");
    if (!generateOnly)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(options.RunProject)! };
        foreach (var arg in new[] { "watch", "--project", options.RunProject, "--non-interactive", "run", "--no-launch-profile" })
            start.ArgumentList.Add(arg);
        if (appArgs.Length > 0) { start.ArgumentList.Add("--"); foreach (var arg in appArgs) start.ArgumentList.Add(arg); }
        application = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet watch.");
        _ = application.WaitForExitAsync(token).ContinueWith(_ => lifetime.Cancel(), CancellationToken.None,
            TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }
    while (await changes.Reader.WaitToReadAsync(token))
    {
        // Wait for a quiet interval, including VS safe-save's rename/write sequence.
        do { while (changes.Reader.TryRead(out _)) { } await Task.Delay(120, token); }
        while (changes.Reader.TryPeek(out _));
        MarkupInputSnapshot current;
        try
        {
            refreshPending |= watcher.MembershipChanged();
            if (refreshPending && state.CanRefresh)
            {
                var refreshed = await Query(true);
                if (refreshed.Exit != 0)
                {
                    Console.Error.WriteLine(refreshed.Output);
                    Console.WriteLine("Mxui: file-set refresh failed; keeping the last generated UI. Save a markup file to retry.");
                    // Re-evaluate on the next event, even if the failed addition was already observed.
                    firstGeneration = true;
                    continue;
                }
                using var nextJson = JsonDocument.Parse(refreshed.Output);
                if (options.VsOwned && !WatchOptions.IsEnabled(nextJson.RootElement.GetProperty("Properties"), options.Referenced))
                { Console.WriteLine("Mxui: automatic generation disabled by the updated project configuration."); return 0; }
                var next = new MarkupProject(nextJson.RootElement, project);
                pendingStructural |= !state.Outputs.SetEquals(next.Outputs);
                pendingRetired.UnionWith(state.Outputs.Except(next.Outputs, MarkupProject.Paths));
                pendingRetired.ExceptWith(next.Outputs);
                refreshPending = false;
                state = next; fast = state.Fast && File.Exists(manifest);
                var replacement = Watch(state);
                // Observe changes arriving during MSBuild evaluation before retiring
                // the old subscription. A concurrent addition needs another query.
                refreshPending |= watcher.MembershipChanged();
                refreshPending |= replacement.DiffersFrom(watcher);
                watcher.Dispose(); watcher = replacement;
                if (refreshPending) changes.Writer.TryWrite(true);
                firstGeneration = true;
                Console.WriteLine($"Mxui: refreshed markup file set: {state.Outputs.Count} factory output(s), {pendingRetired.Count} removed; no application build.");
                // Do not publish a transient removal when safe-save or another
                // addition completed while evaluation was in flight.
                if (refreshPending) continue;
            }
            current = MarkupInputSnapshot.Read(state.Inputs);
        }
        catch (IOException) { changes.Writer.TryWrite(true); continue; } // The editor still has a save in progress.
        var changed = current.ChangesSince(previous);
        if (changed.Length == 0 && !firstGeneration) continue;
        MarkupInputSnapshot before;
        try { before = MarkupInputSnapshot.Read(state.Outputs); }
        catch (IOException) { changes.Writer.TryWrite(true); continue; }
        previous = current;
        var watch = Stopwatch.StartNew();
        var exit = state.Outputs.Count == 0 ? 0 : fast ? compiler.CompileBatch(manifest, firstGeneration ? null : changed) :
            (await Run(["msbuild", project, "-t:GenerateDrawingStyles", "-p:BuildProjectReferences=false", .. options.BuildProperties, "-v:q", "-m:1"], false, token)).Exit;
        firstGeneration = false;
        watch.Stop();
        var generatedNow = MarkupInputSnapshot.Read(state.Outputs).ChangesSince(before);
        pendingGenerated.UnionWith(generatedNow);
        foreach (var path in generatedNow.Where(File.Exists)) ownedOutputs[path] = HotReloadApplyProtocol.HashFile(path);
        pendingGenerated.IntersectWith(state.Outputs);
        if (exit != 0) Console.WriteLine($"Mxui: generation failed ({watch.Elapsed.TotalMilliseconds:F0} ms); the live application keeps its last compiled UI.");
        else
        {
            var removedOutputs = new List<string>();
            foreach (var path in pendingRetired)
            {
                // Delete only outputs this worker observed/generated, unchanged since then.
                // Never remove a user-edited generated buffer or an arbitrary stale file.
                if (ownedOutputs.TryGetValue(path, out var hash) && (!File.Exists(path) || HotReloadApplyProtocol.HashFile(path) == hash))
                { if (File.Exists(path)) File.Delete(path); removedOutputs.Add(path); ownedOutputs.Remove(path); }
                else if (File.Exists(path)) Console.WriteLine("Mxui: retained an externally modified retired output: " + path);
            }
            var changedOutputs = pendingGenerated.Where(File.Exists).ToArray();
            foreach (var path in state.Outputs.Where(File.Exists)) ownedOutputs[path] = HotReloadApplyProtocol.HashFile(path);
            var updated = changedOutputs.Length;
            Console.WriteLine($"Mxui: regenerated markup/style factories: {updated} changed C# output(s), {watch.Elapsed.TotalMilliseconds:F0} ms.");
            if (removedOutputs.Count > 0) Console.WriteLine("Mxui: generated types were removed. VS may require restarting debugging; running objects are not unloaded.");
            if (notifier is not null && (updated > 0 || removedOutputs.Count > 0))
                await notifier.NotifyAsync(changedOutputs, token, removedOutputs, pendingStructural);
            else if (generateOnly && updated > 0) Console.WriteLine("Mxui: awaiting VS Hot Reload / Apply Code Changes (UI has not been applied by this tool).");
            pendingRetired.Clear(); pendingGenerated.Clear(); pendingStructural = false;
        }
    }
    return 0;
}
catch (OperationCanceledException) { return 0; }
finally
{
    watcher?.Dispose();
    if (application is { HasExited: false }) { application.Kill(entireProcessTree: true); await application.WaitForExitAsync(); }
    application?.Dispose();
}

static async Task<(int Exit, string Output)> Run(string[] arguments, bool capture, CancellationToken token)
{
    var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = capture };
    foreach (var arg in arguments) start.ArgumentList.Add(arg);
    using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet.");
    try
    {
        var output = capture ? process.StandardOutput.ReadToEndAsync(token) : Task.FromResult("");
        await process.WaitForExitAsync(token);
        return (process.ExitCode, await output);
    }
    catch { if (!process.HasExited) process.Kill(entireProcessTree: true); throw; }
}
