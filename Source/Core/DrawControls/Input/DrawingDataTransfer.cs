namespace MicroSugar.Mxui.DrawControls;

public static class DrawingDataTransfer
{
    public static Point ToPartPoint(IDrawingElement owner, IDrawingElement? part, Point position)
    {
        if (part is null) return position;
        var chain = new Stack<IDrawingElement>(); var current = part;
        for (; current is not null && !ReferenceEquals(current, owner); current = current.VisualParent) chain.Push(current);
        if (current is null) throw new InvalidOperationException("The transfer presenter is not in the owner's visual tree.");
        while (chain.Count > 0)
        {
            var element = chain.Pop(); position = new(position.X - element.LayoutRect.X, position.Y - element.LayoutRect.Y);
            var transform = DrawingPresentation.GetTransform(element);
            if (!transform.IsIdentity) position = transform.Inverse().TransformPoint(position);
        }
        return position;
    }
    public static Task<bool> WriteApplyAsync(IDrawingElement element, DataTransferPackage data, Func<bool> stillCurrent, Func<bool> apply)
        => WriteApplyAsync(element, data, stillCurrent, apply, null);
    public static async Task<bool> WriteApplyAsync(IDrawingElement element, DataTransferPackage data, Func<bool> stillCurrent, Func<bool> apply, IMxuiDispatcher? fallbackDispatcher)
    {
        var scene = FindScene(element); var clipboard = Clipboard(element);
        if (scene is null || clipboard is null || data.Formats.Count == 0 || !stillCurrent()) return false;
        var dispatcher = scene.TextClipboardDispatcher ?? fallbackDispatcher ?? (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Dispatcher : null);
        try
        {
            var write = clipboard.SetDataAsync(data); var synchronous = write.IsCompleted;
            if (!await write.ConfigureAwait(false)) return false;
            bool Apply() => !element.IsDisposed && ReferenceEquals(FindScene(element), scene) && ReferenceEquals(Clipboard(element), clipboard) && stillCurrent() && apply();
            return dispatcher is null ? synchronous && Apply() : await dispatcher.InvokeAsync(Apply).ConfigureAwait(false);
        }
        catch { return false; }
    }
    public static IDrawingScene? FindScene(IDrawingElement element)
    { for (IDrawingElement? node = element; node is not null; node = node.VisualParent) if (node is IDrawingScene scene) return scene; return null; }
    public static ITextClipboard? Clipboard(IDrawingElement element) => FindScene(element)?.TextClipboard ??
        (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Clipboard : null);
    /// <summary>Return to the original scene dispatcher before inspecting mutable
    /// editor state. Without a dispatcher only synchronous providers may edit.</summary>
    public static Task<bool> ReadApplyAsync(IDrawingElement element, IReadOnlyList<string> formats, Func<bool> stillCurrent, Func<DataTransferPackage, bool> apply)
        => ReadApplyAsync(element, formats, stillCurrent, apply, null);
    public static async Task<bool> ReadApplyAsync(IDrawingElement element, IReadOnlyList<string> formats, Func<bool> stillCurrent, Func<DataTransferPackage, bool> apply, IMxuiDispatcher? fallbackDispatcher)
    {
        var scene = FindScene(element); var clipboard = Clipboard(element);
        if (scene is null || clipboard is null) return false;
        var dispatcher = scene.TextClipboardDispatcher ?? fallbackDispatcher ?? (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Dispatcher : null);
        try
        {
            var read = clipboard.GetDataAsync(formats); var synchronous = read.IsCompleted;
            var data = await read.ConfigureAwait(false); if (data is null) return false;
            bool Apply() => !element.IsDisposed && ReferenceEquals(FindScene(element), scene) && ReferenceEquals(Clipboard(element), clipboard) && stillCurrent() && apply(data);
            return dispatcher is null ? synchronous && Apply() : await dispatcher.InvokeAsync(Apply).ConfigureAwait(false);
        }
        catch { return false; }
    }
}
