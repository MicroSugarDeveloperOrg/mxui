using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingAvatarImagePresenter : IDrawingElement
{
    ImageSource? Source { get; set; }
    IDrawingImageSourceLoader? SourceLoader { get; set; }
    bool LoadAsynchronously { get; set; }
    bool IsImageReady { get; }
    event EventHandler? LoadStateChanged;
}

/// <summary>Reusable image part; contains no avatar palette, clipping shape or layout policy.</summary>
public class DrawingAvatarImagePresenter : DrawingImageView, IDrawingAvatarImagePresenter
{
    public DrawingAvatarImagePresenter() { Theme = null; IsFaultTolerant = true; IsDecorative = true; Stretch = ImageStretch.UniformToFill; }
    public bool IsImageReady => LoadState == DrawingImageLoadState.Ready;
}

/// <summary>Image avatar with icon/content fallback. All sizing, clipping and text fitting are template policy.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ImagePresenter", typeof(IDrawingAvatarImagePresenter), DrawingTemplatePartRequirement.Optional)]
public class DrawingAvatar : DrawingContentControl, IDrawingSemanticElement, IDrawingSemanticVisibility
{
    public static readonly BindableProperty<DrawingAvatar, ImageSource?> SourceProperty = BindableProperty<DrawingAvatar, ImageSource?>.Create(nameof(Source), null, propertyChanged: static (c, _, _) => c.RefreshImage());
    public ImageSource? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public static readonly BindableProperty<DrawingAvatar, IDrawingImageSourceLoader?> SourceLoaderProperty = BindableProperty<DrawingAvatar, IDrawingImageSourceLoader?>.Create(nameof(SourceLoader), null, propertyChanged: static (c, _, _) => c.RefreshImage());
    public IDrawingImageSourceLoader? SourceLoader { get => GetValue(SourceLoaderProperty); set => SetValue(SourceLoaderProperty, value); }
    public static readonly BindableProperty<DrawingAvatar, bool> LoadAsynchronouslyProperty = BindableProperty<DrawingAvatar, bool>.Create(nameof(LoadAsynchronously), false, propertyChanged: static (c, _, _) => c.RefreshImage());
    public bool LoadAsynchronously { get => GetValue(LoadAsynchronouslyProperty); set => SetValue(LoadAsynchronouslyProperty, value); }
    public static readonly BindableProperty<DrawingAvatar, object?> IconProperty = BindableProperty<DrawingAvatar, object?>.Create(nameof(Icon), null,
        validateValue: static (c, v) => CanAcceptSlot(c, v, c.Icon), propertyChanged: static (c, old, v) => c.ChangeIcon(old, v));
    public object? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public static readonly BindableProperty<DrawingAvatar, IDrawingDataTemplate?> IconTemplateProperty = BindableProperty<DrawingAvatar, IDrawingDataTemplate?>.Create(nameof(IconTemplate), null, propertyChanged: static (c, _, _) => c.RefreshFallback());
    public IDrawingDataTemplate? IconTemplate { get => GetValue(IconTemplateProperty); set => SetValue(IconTemplateProperty, value); }
    public static readonly BindableProperty<DrawingAvatar, string?> AlternativeTextProperty = BindableProperty<DrawingAvatar, string?>.Create(nameof(AlternativeText), null);
    public string? AlternativeText { get => GetValue(AlternativeTextProperty); set => SetValue(AlternativeTextProperty, value); }
    public static readonly BindableProperty<DrawingAvatar, bool> IsDecorativeProperty = BindableProperty<DrawingAvatar, bool>.Create(nameof(IsDecorative), false);
    public bool IsDecorative { get => GetValue(IsDecorativeProperty); set => SetValue(IsDecorativeProperty, value); }
    private static readonly BindablePropertyKey<DrawingAvatar, bool> HasImageKey = BindableProperty<DrawingAvatar, bool>.CreateReadOnly(nameof(HasImage), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingAvatar, bool> HasImageProperty = HasImageKey.BindableProperty;
    public bool HasImage => GetValue(HasImageProperty);
    private static readonly BindablePropertyKey<DrawingAvatar, bool> HasFallbackKey = BindableProperty<DrawingAvatar, bool>.CreateReadOnly(nameof(HasFallback), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingAvatar, bool> HasFallbackProperty = HasFallbackKey.BindableProperty;
    public bool HasFallback => GetValue(HasFallbackProperty);
    private bool UseIcon => Icon is not null || IconTemplate is not null;
    internal override object? PresentationContent => UseIcon ? Icon : Content;
    internal override IDrawingDataTemplate? PresentationTemplate => UseIcon ? IconTemplate : ContentTemplate;
    private IDrawingAvatarImagePresenter? _image;
    private void ChangeIcon(object? old, object? value)
    {
        if (old is IDrawingElement || value is IDrawingElement) ContentPresenter?.Present(null);
        if (old is IDrawingElement before) { before.Disposed -= IconDisposed; LogicalOnlyChildren.Remove(before); }
        if (!IsDisposed && ReferenceEquals(Icon, value) && value is IDrawingElement after) { LogicalOnlyChildren.Add(after); after.Disposed += IconDisposed; }
        RefreshFallback();
    }
    private void IconDisposed(object? sender, EventArgs e) { if (ReferenceEquals(Icon, sender)) Icon = null; }
    private void RefreshFallback()
    { SetValue(HasFallbackKey, UseIcon || ContentTemplate is not null || Content is not null and not ""); RefreshPresentation(); }
    protected override void OnContentChanged(object? oldContent, object? newContent) { base.OnContentChanged(oldContent, newContent); RefreshFallback(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == ContentTemplateProperty) RefreshFallback(); }
    private void RefreshImage()
    {
        if (_image is { IsDisposed: false } image)
        { image.SourceLoader = SourceLoader; image.LoadAsynchronously = LoadAsynchronously; image.Source = Source; }
        ImageChanged(this, EventArgs.Empty);
    }
    private void ImageChanged(object? sender, EventArgs e) => SetValue(HasImageKey, Source is not null && _image?.IsImageReady == true && Equals(_image.Source, Source));
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e); _image = e.NameScope.Find<IDrawingAvatarImagePresenter>("PART_ImagePresenter");
        if (_image is not null) _image.LoadStateChanged += ImageChanged;
        RefreshImage(); RefreshFallback();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { if (_image is not null) _image.LoadStateChanged -= ImageChanged; _image = null; SetValue(HasImageKey, false); base.OnTemplateRemoving(e); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Image;
    public string? SemanticName => AlternativeText ?? Content as string;
    public bool IsSemanticVisible => !IsDecorative && !string.IsNullOrEmpty(SemanticName);
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => false;
    protected override void OnDispose() { if (Icon is IDrawingElement icon) icon.Disposed -= IconDisposed; base.OnDispose(); }
}
