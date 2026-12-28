using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession : IDrawingRetainedContentPresentationContext
{
    internal DomContentIdentities? ContentIdentities { get; init; }
    private int _bufferedContentDepth;
    private int _previousContentFrame;
    internal void PrepareRetainedContent()
    {
        ContentIdentities?.SetHostEpoch(_session.GetPropertyAsInt32("contentEpoch"));
        _previousContentFrame = _session.GetPropertyAsInt32("contentFrame");
    }
    public IDrawingContentRecording? BeginElementContent(IDrawingElement element, IDrawingPath? contentClip, out bool reused)
    {
        reused = false;
        if (_bufferedContentDepth == 0 || ContentIdentities is null || element is not IDrawingRenderRevision revision ||
            element.LayoutRect.Width <= 0 || element.LayoutRect.Height <= 0 ||
            element is ICompositionContentRequirementsProvider provider &&
                (provider.CompositionRequirements & CompositionContentRequirements.PerFramePainting) != 0) return null;
        // Known text or an explicitly bounded painter. Unknown custom painters,
        // native editors and unconstrained resource producers keep ordinary draw.
        if (element is DrawingTextBlock block ? SupportsRichTextBlock(block) :
            element is not IDrawingInkBounds { LocalInkBounds: not null }) return null;
        CheckAccess();
        var identity = ContentIdentities.Get(element, revision.DrawingContentVersion, contentClip);
        if (identity.Empty) { reused = true; return null; }
        // Only the immediately preceding published host frame proves this
        // entry still exists. Culled, aborted and font-invalidated frames miss.
        if (identity.CanReplay(_previousContentFrame))
        {
            _commands.Add(12, stackalloc double[] { identity.Id, identity.Token });
            identity.RetainedFrame = _previousContentFrame + 1;
            reused = true;
            return null;
        }
        var result = DomInterop.BeginRetainedContent(ImmediateSession, identity.Id, identity.Token);
        if (result == 1) { identity.RetainedFrame = _previousContentFrame + 1; reused = true; return null; }
        return result == 2 ? new ContentRecording(this, element, revision, identity) : null;
    }
    private sealed class ContentRecording(WasmDrawingSession owner, IDrawingElement element,
        IDrawingRenderRevision revision, DomContentIdentities.Identity identity) : IDrawingContentRecording
    {
        private WasmDrawingSession? _owner = owner;
        private readonly long _version = revision.DrawingContentVersion;
        private readonly int _token = identity.Token;
        private readonly IDrawingElement? _parent = element.VisualParent;
        private bool _complete;
        public void Complete() => _complete = true;
        public void Dispose()
        {
            var session = _owner; _owner = null;
            if (session is null) return;
            var retain = _complete && !element.IsDisposed && element.IsVisible &&
                _version == revision.DrawingContentVersion && _token == identity.Token && ReferenceEquals(_parent, element.VisualParent);
            session.CheckAccess();
            var result = DomInterop.EndRetainedContent(session.ImmediateSession, retain);
            if (retain && result == 1) identity.Empty = true;
            identity.RetainedFrame = retain && result == 2 ? session._previousContentFrame + 1 : -1;
        }
    }
}

internal static partial class DomInterop
{
    [JSImport("beginRetainedContent", WasmDrawingInterop.Module)]
    internal static partial int BeginRetainedContent(JSObject session, int id, int token);
    [JSImport("endRetainedContent", WasmDrawingInterop.Module)]
    internal static partial int EndRetainedContent(JSObject session, bool retain);
}
