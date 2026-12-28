using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDisposable? TryBeginTagPrimary(IDrawingElement element)
    {
        if (element is not DrawingContentPresenter { IsDisposed: false, IsVisible: true } presenter ||
            DrawingTree.ResolveSource(presenter, DrawingSourceReference.TemplatedParent) is not DrawingTag tag ||
            !DomNativeControlPolicy.IsStandaloneTag(tag) || !DomNativeControlPolicy.HasTagPrimaryAction(tag) ||
            !ReferenceEquals(tag.TemplateNameScope?.Find<DrawingContentPresenter>("PART_ContentPresenter"), presenter))
            return null;

        var id = NativeSemantics?.GetElementId(tag) ?? 0;
        if (id <= 0) return null;
        DomInterop.BeginNativeControl(ImmediateSession, id, tag.SemanticName ?? "", tag.IsSemanticEnabled && tag.IsInputEnabled,
            presenter.LayoutRect.Width, presenter.LayoutRect.Height, tag.IsCheckable ? "togglebutton" : "button",
            tag.IsChecked == true ? "true" : "false", false, 0, "select", false);
        return new NativeControlScope(this);
    }

    private IDisposable? TryBeginStandaloneFeedback(IDrawingElement element)
    {
        if (ContentIdentities is not { } identities || element is not DrawingPopup { IsOpen: true, IsDisposed: false, IsVisible: true } popup)
            return null;

        var type = popup.GetType();
        string kind, title, text;
        int anchor = 0;
        bool urgent = false;
        if (type == typeof(DrawingToolTip))
        {
            kind = "tooltip";
            title = "";
            text = FeedbackText(popup.Content);
            if (popup.PlacementTarget is { } target) anchor = NativeSemantics?.GetElementId(target) ?? 0;
        }
        else if (type == typeof(DrawingMessage) && popup is DrawingMessage message)
        {
            kind = "message";
            title = FeedbackText(message.Title);
            text = FeedbackText(message.Content);
            urgent = message.Kind == MessageKind.Error;
        }
        else if (type == typeof(DrawingNotification) && popup is DrawingNotification { HasSemanticDescendants: true } notice)
        {
            kind = "notification";
            title = FeedbackText(notice.Title);
            text = FeedbackText(notice.Content);
            urgent = notice.Kind == NotificationKind.Error;
        }
        else return null;

        var blocked = popup.VisualRoot is IDrawingSemanticScope { IsSemanticScopeActive: true } scope &&
            !scope.IsInSemanticScope(popup);
        return DomInterop.BeginFeedback(ImmediateSession, identities.GetId(popup), kind, title, text, anchor, urgent, blocked,
            popup.LayoutRect.Width, popup.LayoutRect.Height) ? new FeedbackScope(this) : null;
    }

    private static string FeedbackText(object? content) => content switch
    {
        string text => text,
        DrawingTextBlock text => text.Text ?? "",
        IDrawingSemanticElement semantic => semantic.SemanticName ?? "",
        _ => ""
    };

    private sealed class FeedbackScope(WasmDrawingSession owner) : IDisposable
    {
        public void Dispose() => DomInterop.EndFeedback(owner.ImmediateSession);
    }
}

internal static partial class DomInterop
{
    [JSImport("beginFeedback", WasmDrawingInterop.Module)]
    internal static partial bool BeginFeedback(JSObject session, int id, string kind, string title, string text, int anchor,
        bool urgent, bool blocked, double width, double height);
    [JSImport("endFeedback", WasmDrawingInterop.Module)]
    internal static partial void EndFeedback(JSObject session);
}
