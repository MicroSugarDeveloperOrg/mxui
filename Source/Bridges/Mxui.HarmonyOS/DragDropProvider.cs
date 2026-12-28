using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.HarmonyOS;

// ArkUI supplies window-relative vp. The Core surface starts inside the content insets.
internal sealed class DragDropProvider : IDragDropProvider, ISystemDragSourceProvider
{
    public bool IsSupported => HarmonyOSContext.HasHostApi;
    public bool IsDragSourceSupported => HarmonyOSContext.HasHostApi;

    public IDisposable? BindDragSource(IPlatformView view, ISystemDragSource source) =>
        IsDragSourceSupported && view.View is OhosArkUINode node ? new OhosDragSource(node, source) : null;

    internal static bool Route(HarmonyOSWindow window, int phase, double x, double y, string? text, string? html,
        IReadOnlyList<string>? fileUris = null, ModifierKeys modifiers = ModifierKeys.None)
    {
        // The system does not say what the source permits, and shows the data only when it is dropped.
        DragEffect Send(DragPhase to, DataTransferPackage? data = null, IReadOnlyList<DragFile>? files = null) =>
            DragDrop.RouteSurface(to, window.DropTarget!, x, y, data?.GetText(), files, data, modifiers, DragEffect.Copy);

        if (window.DropTarget is null) return false;
        if (window.BlockedBy is not null) phase = 2;
        x -= window.ContentInsetLeft;
        y -= window.ContentInsetTop;
        if (!double.IsFinite(x) || !double.IsFinite(y)) phase = 2;
        switch (phase)
        {
            case 0:
                window.DragActive = true;
                Send(DragPhase.Enter);
                return true;
            case 1:
                window.DragActive = true;
                Send(DragPhase.Over);
                return true;
            case 2:
                if (!window.DragActive) return false;
                window.DragActive = false;
                Send(DragPhase.Leave);
                return false;
            case 3:
                try
                {
                    var files = fileUris?.Select(PickedFileBookmarkProvider.CreateDragFile).ToArray();
                    if (string.IsNullOrEmpty(text) && string.IsNullOrEmpty(html) && files is not { Length: > 0 }) return false;
                    var data = DataTransferPackage.Empty;
                    if (!string.IsNullOrEmpty(text)) data = data.WithText(text);
                    if (!string.IsNullOrEmpty(html)) data = data.WithText(html, DataTransferPackage.Html);
                    return Send(DragPhase.Drop, data, files) != DragEffect.None;
                }
                finally { Route(window, 2, 0, 0, null, null); }
            default: return false;
        }
    }
}
