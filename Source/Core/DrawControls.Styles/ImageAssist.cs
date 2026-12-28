using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

public static class ImageAssist
{
    public static readonly BindableProperty<DrawingImageView, bool> ShowProgressProperty = BindableProperty<DrawingImageView, bool>.CreateAttached("ImageShowProgress", false);
    public static bool GetShowProgress(DrawingImageView owner) => owner.GetValue(ShowProgressProperty);
    public static void SetShowProgress(DrawingImageView owner, bool value) => owner.SetValue(ShowProgressProperty, value);
}
