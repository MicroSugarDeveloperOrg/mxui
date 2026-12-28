using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;
/// <summary>Lookless header/body container with optional extra, cover and footer slots. Visual content is borrowed.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ContentPresenter", typeof(DrawingContentPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_HeaderPresenter", typeof(IDrawingHeaderContentPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_HeaderExtraPresenter", typeof(IDrawingHeaderContentPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_CoverPresenter", typeof(IDrawingHeaderContentPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_FooterPresenter", typeof(IDrawingHeaderContentPresenter), DrawingTemplatePartRequirement.Optional)]
public class DrawingHeaderContentControl : DrawingContentControl, IDrawingHeaderContentControl
{
    public static readonly BindableProperty<DrawingHeaderContentControl, object?> HeaderProperty = BindableProperty<DrawingHeaderContentControl, object?>.Create(nameof(Header), null, validateValue: static (control, value) => CanAcceptSlot(control, value, control.Header), propertyChanged: static (control, old, value) => control.ChangeSlot(HeaderContentSlot.Header, old, value), options: BindablePropertyOptions.AffectsMeasure);
    public object? Header { get => GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }
    public static readonly BindableProperty<DrawingHeaderContentControl, IDrawingDataTemplate?> HeaderTemplateProperty = BindableProperty<DrawingHeaderContentControl, IDrawingDataTemplate?>.Create(nameof(HeaderTemplate), null, propertyChanged: static (control, _, _) => control.RefreshSlot(HeaderContentSlot.Header), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? HeaderTemplate { get => GetValue(HeaderTemplateProperty); set => SetValue(HeaderTemplateProperty, value); }
    public static readonly BindableProperty<DrawingHeaderContentControl, object?> HeaderExtraProperty = BindableProperty<DrawingHeaderContentControl, object?>.Create(nameof(HeaderExtra), null, validateValue: static (control, value) => CanAcceptSlot(control, value, control.HeaderExtra), propertyChanged: static (control, old, value) => control.ChangeSlot(HeaderContentSlot.HeaderExtra, old, value), options: BindablePropertyOptions.AffectsMeasure);
    public object? HeaderExtra { get => GetValue(HeaderExtraProperty); set => SetValue(HeaderExtraProperty, value); }
    public static readonly BindableProperty<DrawingHeaderContentControl, IDrawingDataTemplate?> HeaderExtraTemplateProperty = BindableProperty<DrawingHeaderContentControl, IDrawingDataTemplate?>.Create(nameof(HeaderExtraTemplate), null, propertyChanged: static (control, _, _) => control.RefreshSlot(HeaderContentSlot.HeaderExtra), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? HeaderExtraTemplate { get => GetValue(HeaderExtraTemplateProperty); set => SetValue(HeaderExtraTemplateProperty, value); }
    public static readonly BindableProperty<DrawingHeaderContentControl, object?> CoverProperty = BindableProperty<DrawingHeaderContentControl, object?>.Create(nameof(Cover), null, validateValue: static (control, value) => CanAcceptSlot(control, value, control.Cover), propertyChanged: static (control, old, value) => control.ChangeSlot(HeaderContentSlot.Cover, old, value), options: BindablePropertyOptions.AffectsMeasure);
    public object? Cover { get => GetValue(CoverProperty); set => SetValue(CoverProperty, value); }
    public static readonly BindableProperty<DrawingHeaderContentControl, IDrawingDataTemplate?> CoverTemplateProperty = BindableProperty<DrawingHeaderContentControl, IDrawingDataTemplate?>.Create(nameof(CoverTemplate), null, propertyChanged: static (control, _, _) => control.RefreshSlot(HeaderContentSlot.Cover), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? CoverTemplate { get => GetValue(CoverTemplateProperty); set => SetValue(CoverTemplateProperty, value); }
    public static readonly BindableProperty<DrawingHeaderContentControl, object?> FooterProperty = BindableProperty<DrawingHeaderContentControl, object?>.Create(nameof(Footer), null, validateValue: static (control, value) => CanAcceptSlot(control, value, control.Footer), propertyChanged: static (control, old, value) => control.ChangeSlot(HeaderContentSlot.Footer, old, value), options: BindablePropertyOptions.AffectsMeasure);
    public object? Footer { get => GetValue(FooterProperty); set => SetValue(FooterProperty, value); }
    public static readonly BindableProperty<DrawingHeaderContentControl, IDrawingDataTemplate?> FooterTemplateProperty = BindableProperty<DrawingHeaderContentControl, IDrawingDataTemplate?>.Create(nameof(FooterTemplate), null, propertyChanged: static (control, _, _) => control.RefreshSlot(HeaderContentSlot.Footer), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? FooterTemplate { get => GetValue(FooterTemplateProperty); set => SetValue(FooterTemplateProperty, value); }
    private static readonly BindablePropertyKey<DrawingHeaderContentControl, bool> HasHeaderKey = BindableProperty<DrawingHeaderContentControl, bool>.CreateReadOnly(nameof(HasHeader), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingHeaderContentControl, bool> HasHeaderProperty = HasHeaderKey.BindableProperty;
    public bool HasHeader => GetValue(HasHeaderProperty);
    private static readonly BindablePropertyKey<DrawingHeaderContentControl, bool> HasHeaderExtraKey = BindableProperty<DrawingHeaderContentControl, bool>.CreateReadOnly(nameof(HasHeaderExtra), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingHeaderContentControl, bool> HasHeaderExtraProperty = HasHeaderExtraKey.BindableProperty;
    public bool HasHeaderExtra => GetValue(HasHeaderExtraProperty);
    private static readonly BindablePropertyKey<DrawingHeaderContentControl, bool> HasHeaderAreaKey = BindableProperty<DrawingHeaderContentControl, bool>.CreateReadOnly(nameof(HasHeaderArea), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingHeaderContentControl, bool> HasHeaderAreaProperty = HasHeaderAreaKey.BindableProperty;
    public bool HasHeaderArea => GetValue(HasHeaderAreaProperty);
    private static readonly BindablePropertyKey<DrawingHeaderContentControl, bool> HasCoverKey = BindableProperty<DrawingHeaderContentControl, bool>.CreateReadOnly(nameof(HasCover), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingHeaderContentControl, bool> HasCoverProperty = HasCoverKey.BindableProperty;
    public bool HasCover => GetValue(HasCoverProperty);
    private static readonly BindablePropertyKey<DrawingHeaderContentControl, bool> HasFooterKey = BindableProperty<DrawingHeaderContentControl, bool>.CreateReadOnly(nameof(HasFooter), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingHeaderContentControl, bool> HasFooterProperty = HasFooterKey.BindableProperty;
    public bool HasFooter => GetValue(HasFooterProperty);
    private readonly List<Part> _parts = new();
    private sealed class Part(HeaderContentSlot slot, IDrawingHeaderContentPresenter presenter, Context context)
    { public readonly HeaderContentSlot Slot = slot; public readonly IDrawingHeaderContentPresenter Presenter = presenter; public readonly Context Context = context; public DrawingPresenterAttachment? Attachment; }
    private object? Value(HeaderContentSlot slot) => slot switch { HeaderContentSlot.Header => Header, HeaderContentSlot.HeaderExtra => HeaderExtra, HeaderContentSlot.Cover => Cover, _ => Footer };
    private IDrawingDataTemplate? TemplateFor(HeaderContentSlot slot) => slot switch { HeaderContentSlot.Header => HeaderTemplate, HeaderContentSlot.HeaderExtra => HeaderExtraTemplate, HeaderContentSlot.Cover => CoverTemplate, _ => FooterTemplate };
    private void ChangeSlot(HeaderContentSlot slot, object? old, object? value)
    {
        if (IsDisposed) return;
        using var update = DrawingUpdates.Begin(this); using var styles = DrawingStyles.BeginUpdate();
        if (old is IDrawingElement || value is IDrawingElement)
            foreach (var part in _parts.Where(part => part.Slot == slot).ToArray()) part.Presenter.Clear();
        if (old is IDrawingElement before) { before.Disposed -= SlotDisposed; LogicalOnlyChildren.Remove(before); }
        // Logical callbacks may replace the slot or dispose the control.
        if (!IsDisposed && ReferenceEquals(Value(slot), value) && value is IDrawingElement after)
        { LogicalOnlyChildren.Add(after); if (ReferenceEquals(Value(slot), value) && !IsDisposed) after.Disposed += SlotDisposed; }
        RefreshSlot(slot);
    }
    private void SlotDisposed(object? sender, EventArgs e)
    {
        if (ReferenceEquals(Header, sender)) Header = null;
        if (ReferenceEquals(HeaderExtra, sender)) HeaderExtra = null;
        if (ReferenceEquals(Cover, sender)) Cover = null;
        if (ReferenceEquals(Footer, sender)) Footer = null;
    }
    private void RefreshSlot(HeaderContentSlot slot)
    {
        if (IsDisposed) return;
        using var update = DrawingUpdates.Begin(this); using var styles = DrawingStyles.BeginUpdate();
        bool Has(HeaderContentSlot value) => TemplateFor(value) is not null || Value(value) is { } data && data is not "";
        SetIfChanged(HasHeaderKey, Has(HeaderContentSlot.Header)); SetIfChanged(HasHeaderExtraKey, Has(HeaderContentSlot.HeaderExtra));
        SetIfChanged(HasHeaderAreaKey, HasHeader || HasHeaderExtra); SetIfChanged(HasCoverKey, Has(HeaderContentSlot.Cover)); SetIfChanged(HasFooterKey, Has(HeaderContentSlot.Footer));
        foreach (var part in _parts.Where(part => part.Slot == slot).ToArray()) if (part.Context.IsActive) part.Presenter.Synchronize();
    }
    private void SetIfChanged<T>(BindablePropertyKey<DrawingHeaderContentControl, T> key, T value)
    { if (!EqualityComparer<T>.Default.Equals(GetValue(key.BindableProperty), value)) SetValue(key, value); }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        foreach (var slot in new[] { HeaderContentSlot.Header, HeaderContentSlot.HeaderExtra, HeaderContentSlot.Cover, HeaderContentSlot.Footer })
        {
            if (IsDisposed || !ReferenceEquals(TemplateNameScope, e.NameScope)) break;
            if (e.NameScope.Find<IDrawingHeaderContentPresenter>("PART_" + slot + "Presenter") is not { } presenter) continue;
            if (_parts.Any(part => ReferenceEquals(part.Presenter, presenter))) throw new InvalidOperationException("A slot presenter cannot serve two regions.");
            var context = new Context(this, slot); var part = new Part(slot, presenter, context); _parts.Add(part);
            part.Attachment = DrawingPresenterAttachment.Attach(this, presenter, () => { context.Dispose(); _parts.Remove(part); }, () => presenter.Attach(context));
        }
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        var old = _parts.ToArray(); _parts.Clear(); var cleanup = new DrawingNotificationBatch();
        foreach (var part in old) cleanup.Run(() => part.Attachment?.Dispose());
        try { cleanup.ThrowIfAny(); } finally { base.OnTemplateRemoving(e); }
    }
    private sealed class Context(DrawingHeaderContentControl owner, HeaderContentSlot slot) : IDrawingHeaderContentPresentationContext, IDisposable
    {
        private DrawingHeaderContentControl? _owner = owner;
        public bool IsActive => _owner is { IsDisposed: false };
        public IDrawingHeaderContentControl Owner => _owner ?? throw new ObjectDisposedException(nameof(Context));
        public HeaderContentSlot Slot => slot;
        public object? Content => IsActive ? _owner!.Value(slot) : throw new ObjectDisposedException(nameof(Context));
        public IDrawingDataTemplate? ContentTemplate => IsActive ? _owner!.TemplateFor(slot) : throw new ObjectDisposedException(nameof(Context));
        public void Dispose() => _owner = null;
    }
    protected override void OnDispose()
    { foreach (var value in new[] { Header, HeaderExtra, Cover, Footer }) if (value is IDrawingElement element) element.Disposed -= SlotDisposed; base.OnDispose(); }
}
