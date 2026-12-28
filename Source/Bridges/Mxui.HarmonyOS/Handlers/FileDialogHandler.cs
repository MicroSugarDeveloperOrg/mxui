using System.Text;
using IFileDialogHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IFileDialog, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.HarmonyOSFileDialogState>>;

namespace MicroSugar.Mxui.HarmonyOS;

public sealed class HarmonyOSFileDialogState
{
    public FileDialogMode Mode { get; set; }
    public string? Title { get; set; }
    public bool AllowMultiple { get; set; }
    public string? SuggestedFileName { get; set; }
    public string? InitialDirectory { get; set; }
}

/// <summary>
/// HarmonyOS <see cref="IFileDialog"/> handler dispatching system picker requests over
/// <see cref="MxuiOhosHostApiV1.OpenFileDialogAsync"/> and resolving via
/// <see cref="HarmonyOSAsyncRequests"/>. Never throws; degrades to <c>null</c> when the
/// host bridge is unavailable, and returns an empty <see cref="FileDialogResult"/> on user cancel.
/// </summary>
public sealed unsafe class FileDialogHandler : ViewHandler<IFileDialog, PlatformView<HarmonyOSFileDialogState>>, IFileDialogHandler, IFileDialogPresenter
{
    public FileDialogHandler() : base(FileDialogMapper, FileDialogCommandMapper) { }

    public static readonly IPropertyMapper<IFileDialog, IFileDialogHandler> FileDialogMapper =
        new PropertyMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IFileDialog.Mode)] = (h, v) => { if (h.PlatformView?.View is { } s) s.Mode = v.Mode; },
            [nameof(IFileDialog.Title)] = (h, v) => { if (h.PlatformView?.View is { } s) s.Title = v.Title; },
            [nameof(IFileDialog.AllowMultiple)] = (h, v) => { if (h.PlatformView?.View is { } s) s.AllowMultiple = v.AllowMultiple; },
            [nameof(IFileDialog.SuggestedFileName)] = (h, v) => { if (h.PlatformView?.View is { } s) s.SuggestedFileName = v.SuggestedFileName; },
            [nameof(IFileDialog.InitialDirectory)] = (h, v) => { if (h.PlatformView?.View is { } s) s.InitialDirectory = v.InitialDirectory; },
            [nameof(IFileDialog.Filters)] = static (_, _) => { },
            [nameof(IFileDialog.SuggestedStartLocation)] = static (_, _) => { },
            [nameof(IFileDialog.ViewMode)] = static (_, _) => { },
            [nameof(IFileDialog.CommitButtonText)] = static (_, _) => { },
        };

    public static readonly ICommandMapper<IFileDialog, IFileDialogHandler> FileDialogCommandMapper =
        new CommandMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewCommandMapper);

    protected override PlatformView<HarmonyOSFileDialogState> CreatePlatformElement()
        => new(new HarmonyOSFileDialogState(), 0, static () => { });

    protected override void ConnectHandler(IFileDialog virtualView, PlatformView<HarmonyOSFileDialogState> platformView) { }
    protected override void DisconnectHandler(IFileDialog virtualView, PlatformView<HarmonyOSFileDialogState> platformView) { }

    public async Task<FileDialogResult?> ShowAsync(IVirtualView? owner)
    {
        try
        {
            if (VirtualView is not { } dialog)
                return null;
            if (!HarmonyOSContext.HasHostApi || HarmonyOSContext.HostApi.OpenFileDialogAsync is null)
                return null;

            var (requestId, pendingTask) = HarmonyOSAsyncRequests.Create();
            var mode = dialog.Mode;
            string payloadJson = HarmonyOSDialogJson.EncodeFileDialogRequest(dialog);
            byte[] utf8 = Encoding.UTF8.GetBytes(payloadJson + "\0");
            int submitResult;
            fixed (byte* ptr = utf8)
            {
                submitResult = HarmonyOSContext.HostApi.OpenFileDialogAsync(requestId, (int)mode, ptr);
            }

            if (submitResult != 0)
            {
                HarmonyOSAsyncRequests.Cancel(requestId);
                return null;
            }

            var response = await pendingTask.ConfigureAwait(false);
            if (response.StatusCode < 0)
                return null;

            var uris = HarmonyOSDialogJson.DecodeStringArray(response.PayloadJson);
            if (uris.Count == 0)
                return new FileDialogResult(Array.Empty<PickedFile>());

            var picked = new List<PickedFile>(uris.Count);
            foreach (var uri in uris)
            {
                picked.Add(PickedFileBookmarkProvider.Create(uri, mode == FileDialogMode.Open, mode == FileDialogMode.Save));
            }
            return new FileDialogResult(picked);
        }
        catch (Exception error)
        {
            HarmonyOSErrors.Log(error);
            return null;
        }
    }
}
