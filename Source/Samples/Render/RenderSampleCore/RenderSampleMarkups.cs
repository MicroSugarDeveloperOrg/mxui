using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Markups;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>A source-discovered extension: no compiler registration or symbol file.</summary>
public sealed class CaptionExtension : BindableObject, IMarkupExtension
{
    public static readonly BindableProperty<CaptionExtension, string> PrefixProperty =
        BindableProperty<CaptionExtension, string>.Create(nameof(Prefix), "");
    public string Text { get; }
    public string Prefix { get => GetValue(PrefixProperty); set => SetValue(PrefixProperty, value); }
    public CaptionExtension(string text) => Text = text;
    public object ProvideValue(IServiceProvider serviceProvider) => Prefix + Text;
}
