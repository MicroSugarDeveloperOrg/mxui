using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

[DrawingTemplatePart("PART_BackButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_NavigationBar", typeof(DrawingBorder), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_HeaderPresenter", typeof(DrawingContentPresenter), DrawingTemplatePartRequirement.Optional)]
// Standard NavigationPage bar on the route-based navigation view: an optional bar with a back button (visible when the
// journal can go back) and the current page's title (DrawingNavigationView.Header attached to the page).
public partial class DrawingNavigationView
{
    public static readonly BindableProperty<DrawingNavigationView, string?> AutomationNameProperty =
        BindableProperty<DrawingNavigationView, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Group;
    public string? SemanticName => AutomationName ?? DrawingControlText.Get(this, "Navigation.Label");
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => Focus();

    public static readonly BindableProperty<DrawingNavigationView, bool> HasNavigationBarProperty =
        BindableProperty<DrawingNavigationView, bool>.Create(nameof(HasNavigationBar), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingNavigationView, bool> HasBackButtonProperty =
        BindableProperty<DrawingNavigationView, bool>.Create(nameof(HasBackButton), true, propertyChanged: static (view, _, _) => view.RefreshBar());
    /// <summary>The page title shown in the navigation bar (standard Page.Header); set it on the page.</summary>
    public static readonly BindableProperty<DrawingElement, object?> HeaderProperty =
        BindableProperty<DrawingElement, object?>.CreateAttached("Header", null,
            propertyChanged: static (page, _, _) => FindOwner(page)?.RefreshBar());
    private static readonly BindablePropertyKey<DrawingNavigationView, object?> CurrentHeaderKey =
        BindableProperty<DrawingNavigationView, object?>.CreateReadOnly(nameof(CurrentHeader), null);
    public static readonly BindableProperty<DrawingNavigationView, object?> CurrentHeaderProperty = CurrentHeaderKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingNavigationView, bool> IsBackButtonVisibleKey =
        BindableProperty<DrawingNavigationView, bool>.CreateReadOnly(nameof(IsBackButtonVisible), false);
    public static readonly BindableProperty<DrawingNavigationView, bool> IsBackButtonVisibleProperty = IsBackButtonVisibleKey.BindableProperty;

    public static object? GetHeader(DrawingElement page) => page.GetValue(HeaderProperty);
    public static void SetHeader(DrawingElement page, object? value) => page.SetValue(HeaderProperty, value);

    /// <summary>Show the navigation bar (off by default: the view keeps its plain look).</summary>
    public bool HasNavigationBar { get => GetValue(HasNavigationBarProperty); set => SetValue(HasNavigationBarProperty, value); }
    public bool HasBackButton { get => GetValue(HasBackButtonProperty); set => SetValue(HasBackButtonProperty, value); }
    /// <summary>The current page's <see cref="HeaderProperty"/>.</summary>
    public object? CurrentHeader => GetValue(CurrentHeaderProperty);
    /// <summary><see cref="HasBackButton"/> and the journal can go back.</summary>
    public bool IsBackButtonVisible => GetValue(IsBackButtonVisibleProperty);

    private Command? _goBack;
    /// <summary>Goes back in the journal (the bar's back button).</summary>
    public ICommand GoBackCommand => _goBack ??= new Command(() => { if (!IsDisposed && CanGoBack) GoBack(); }, () => !IsDisposed && CanGoBack);

    private static DrawingNavigationView? FindOwner(DrawingElement page)
    {
        for (var node = (IDrawingElement?)page.VisualParent ?? page.LogicalParent; node is not null; node = node.VisualParent ?? node.LogicalParent)
            if (node is DrawingNavigationView view) return ReferenceEquals(view.Content, page) ? view : null;
        return null;
    }

    private void RefreshBar()
    {
        if (IsDisposed) return;
        SetValue(CurrentHeaderKey, Content is DrawingElement page ? GetHeader(page) : null);
        SetValue(IsBackButtonVisibleKey, HasBackButton && CanGoBack);
        _goBack?.RaiseCanExecuteChanged();
    }

    /// <summary>The template's optional PART_BackButton runs <see cref="GoBackCommand"/>.</summary>
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find("PART_BackButton") is DrawingButton back) back.Command = GoBackCommand;
        RefreshBar();
    }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == ContentProperty) RefreshBar();
    }
}
