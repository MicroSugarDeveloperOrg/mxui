using System.Text.Json;
using MicroSugar.Mxui.Ide.HotReload;

namespace MicroSugar.Mxui.HotReload.Watch;

public sealed class VsHotReloadNotifier(string project, string ide = "VS")
{
    private readonly string session = Guid.NewGuid().ToString("N");
    private long sequence;
    public async Task NotifyAsync(IEnumerable<string> generatedFiles, CancellationToken token,
        IEnumerable<string>? removedFiles = null, bool structureChanged = false)
    {
        try
        {
            var request = new HotReloadApplyRequest
            {
                Session = session, Sequence = ++sequence, Project = Path.GetFullPath(project), CreatedUtc = DateTimeOffset.UtcNow,
                StructureChanged = structureChanged,
                RemovedFiles = (removedFiles ?? []).Select(Path.GetFullPath).ToArray(),
                Files = generatedFiles.Select(path => new HotReloadGeneratedFile { Path = Path.GetFullPath(path), Hash = HotReloadApplyProtocol.HashFile(path) }).ToArray()
            };
            HotReloadApplyProtocol.WriteAtomic(HotReloadApplyProtocol.RequestPath(project), JsonSerializer.Serialize(request));
            // A short acknowledgement distinguishes an installed bridge from generation-only mode.
            // It reports a VS command request, not proof that a runtime patch has been applied.
            for (var attempt = 0; attempt < 12; attempt++)
            {
                await Task.Delay(100, token);
                try
                {
                    var path = HotReloadApplyProtocol.AcknowledgementPath(project);
                    if (!File.Exists(path)) continue;
                    var ack = JsonSerializer.Deserialize<HotReloadApplyAcknowledgement>(HotReloadApplyProtocol.ReadText(path));
                    if (ack?.Session != session || ack.Sequence != request.Sequence) continue;
                    Console.WriteLine($"Mxui {ide} bridge: {ack.Status}: {ack.Message}");
                    return;
                }
                catch (Exception error) when (error is IOException or JsonException) { }
            }
            Console.WriteLine($"Mxui {ide} bridge: no acknowledgement. Check the Mxui IDE extension output, or apply Hot Reload manually.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { Console.WriteLine("Mxui {ide} bridge unavailable: " + error.Message + " Apply Hot Reload manually."); }
    }
}
