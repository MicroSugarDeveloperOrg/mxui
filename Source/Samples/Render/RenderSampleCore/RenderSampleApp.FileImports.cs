using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

public sealed partial class RenderSampleApp
{
    protected override void OnConfigureApplication(ApplicationBuilder builder)
    {
        base.OnConfigureApplication(builder);
#if DEBUG
        MicroSugar.Mxui.Rendering.Hosting.RenderApplicationRegistration.UseRender(builder, options => options.EnableRecoveryFaultInjection = true);
#endif
        builder.UseDrawingSoftKeyboard(options =>
        {
            options.InputMethodFactory = static _ => RenderSampleRegistration.InputMethodFactory?.Invoke();
            options.KeyboardFactory = static _ => new DrawingSoftKeyboard { Mode = RenderSampleRegistration.DefaultKeyboardMode };
        });
        builder.UseFileImports(options =>
        {
            options.MaximumBytesPerFile = 2 * 1024 * 1024;
            options.ReauthorizeReadAsync = async (_, token) =>
            {
                token.ThrowIfCancellationRequested();
                using var dialog = new OpenFileDialog { Mode = FileDialogMode.Open };
                var result = await dialog.ShowAsync(MxuiApplication.SharedApplication.MainView);
                token.ThrowIfCancellationRequested();
                return result?.Files.FirstOrDefault() is { } file ? ImportedFile.FromPickedFile(file) : null;
            };
        });
    }
}
