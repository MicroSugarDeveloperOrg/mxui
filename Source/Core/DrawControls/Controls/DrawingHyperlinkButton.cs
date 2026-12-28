using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard XAML HyperlinkButton: clicking opens <see cref="NavigateUri"/> through the application's
/// external-open service (after the button's own Click/Command) and marks the link visited (:visited).</summary>
[DrawingPseudoClasses("visited")]
public class DrawingHyperlinkButton : DrawingButton
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingHyperlinkButton);
    public static readonly BindableProperty<DrawingHyperlinkButton, Uri?> NavigateUriProperty =
        BindableProperty<DrawingHyperlinkButton, Uri?>.Create(nameof(NavigateUri), null);
    public static readonly BindableProperty<DrawingHyperlinkButton, bool> IsVisitedProperty =
        BindableProperty<DrawingHyperlinkButton, bool>.Create(nameof(IsVisited), false, propertyChanged: static (b, _, _) => b.InvalidateVisual());
    public Uri? NavigateUri { get => GetValue(NavigateUriProperty); set => SetValue(NavigateUriProperty, value); }
    public bool IsVisited { get => GetValue(IsVisitedProperty); set => SetValue(IsVisitedProperty, value); }
    public override void OnClick(ClickEventArgs? e = null)
    {
        base.OnClick(e);
        if (NavigateUri is not { } uri || !IsInputEnabled) return;
        IsVisited = true;
        if (MxuiApplication.SharedApplication is { } app)
            _ = app.GetExternalOpen().OpenAsync(new ExternalOpenRequest(ExternalOpenKind.Uri, uri.IsAbsoluteUri ? uri.AbsoluteUri : uri.OriginalString));
    }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (IsVisited) yield return "visited"; }
}
