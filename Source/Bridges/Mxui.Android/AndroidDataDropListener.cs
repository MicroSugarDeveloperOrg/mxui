using Android.Views;
using MicroSugar.Mxui.Input;
using NativeView = Android.Views.View;

namespace MicroSugar.Mxui.Android;

/// <summary>Installed by WindowHandler. Only Drop requests the event's temporary
/// content-URI grant; no URI coercion, Intent execution or broad storage permission.</summary>
internal sealed class AndroidDataDropListener(IWindow window) : Java.Lang.Object, NativeView.IOnDragListener
{
    public bool OnDrag(NativeView? view, DragEvent? args)
    {
        if (view is null || args is null) return false;
        try
        {
            var density = view.Resources?.DisplayMetrics?.Density ?? 1;
            var x = args.GetX() / density; var y = args.GetY() / density;
            switch (args.Action)
            {
                case DragAction.Started:
                    return args.LocalState is AndroidDragToken || args.ClipDescription?.MimeTypeCount > 0;
                case DragAction.Entered: DragDrop.RouteSurface(DragPhase.Enter, window, x, y, null, null, null, ModifierKeys.None, DragEffect.Copy); return true;
                case DragAction.Location: DragDrop.RouteSurface(DragPhase.Over, window, x, y, null, null, null, ModifierKeys.None, DragEffect.Copy); return true;
                case DragAction.Exited: DragDrop.RouteSurface(DragPhase.Leave, window, x, y, null, null, null, ModifierKeys.None, DragEffect.Copy); return true;
                case DragAction.Ended:
                    if (args.LocalState is AndroidDragToken token) token.Finish(args.Result);
                    DragDrop.RouteSurface(DragPhase.Leave, window, x, y, null, null, null, ModifierKeys.None, DragEffect.Copy); return true;
                case DragAction.Drop:
                {
                    using var grant = AndroidFileImports.RequestDropGrant(args);
                    var resolver = AndroidContext.CurrentActivity?.ContentResolver;
                    using var imported = resolver is null ? null : AndroidFileImports.Read(args.ClipData, resolver, grant);
                    var description = args.ClipDescription; var names = new List<string>();
                    for (var i = 0; i < Math.Min(description?.MimeTypeCount ?? 0, DataTransferPackage.MaximumFormats); i++)
                        if (description!.GetMimeType(i) is { } name) names.Add(name);
                    var data = AndroidClipboardPlatform.ReadClipData(args.ClipData, names);
                    return (data is not null || imported?.Files.Count > 0) && DragDrop.RouteSurface(DragPhase.Drop, window, x, y, data?.GetText(), imported?.Files.Select(file => new DragFile(file)).ToArray(), data, ModifierKeys.None, DragEffect.Copy) != DragEffect.None;
                }
                default: return false;
            }
        }
        catch { return false; }
    }
}
