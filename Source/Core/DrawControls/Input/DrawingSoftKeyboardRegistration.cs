using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Application policy for event-driven automatic drawing keyboards. Unknown
/// hardware or native-panel observations never establish permission to auto-open.</summary>
public sealed class DrawingSoftKeyboardOptions : BindableObject, IApplicationBuilderExtension
{
    public static readonly BindableProperty<DrawingSoftKeyboardOptions, bool> AutoShowProperty =
        BindableProperty<DrawingSoftKeyboardOptions, bool>.Create(nameof(AutoShow), false);
    public bool AutoShow { get => GetValue(AutoShowProperty); set => SetValue(AutoShowProperty, value); }
    /// <summary>Optional borrowed input method, created only when an automatic keyboard is needed.</summary>
    public Func<IMxuiApplication, ISoftKeyboardInputMethod?>? InputMethodFactory { get; set; }
    /// <summary>Creates a new unparented keyboard with the application's or a third-party
    /// viewport-capable template. The scene owns this factory-created control.</summary>
    public Func<IMxuiApplication, DrawingSoftKeyboard>? KeyboardFactory { get; set; }
    public Action<ApplicationExtensionContext> Compile()
    {
        var auto = AutoShow; var method = InputMethodFactory; var keyboard = KeyboardFactory;
        return context =>
        {
            DrawingSoftKeyboardRegistration.Register(context.Application, new DrawingSoftKeyboardOptions
            { InputMethodFactory = method, KeyboardFactory = keyboard, AutoShow = auto });
        };
    }
}

public static class DrawingSoftKeyboardRegistration
{
    private static readonly ConditionalWeakTable<IMxuiApplication, DrawingSoftKeyboardOptions> Options = new();
    internal static void Register(IMxuiApplication application, DrawingSoftKeyboardOptions options) => Options.Add(application, options);
    internal static IDisposable? TryAttach(DrawingScene scene, IMxuiApplication application)
        => application.TryGetDrawingSoftKeyboardOptions(out _) ? new DrawingSoftKeyboardAutoShow(scene, application) : null;
    public static ApplicationBuilder UseDrawingSoftKeyboard(this ApplicationBuilder builder, Action<DrawingSoftKeyboardOptions>? configure = null)
        => (builder ?? throw new ArgumentNullException(nameof(builder))).UseExtension<DrawingSoftKeyboardOptions>(value => configure?.Invoke(value));
    public static DrawingSoftKeyboardOptions GetDrawingSoftKeyboardOptions(this IMxuiApplication application)
        => Options.TryGetValue(application ?? throw new ArgumentNullException(nameof(application)), out var options) ? options :
            throw new InvalidOperationException("Drawing soft-keyboard application policy is not registered. Call UseDrawingSoftKeyboard during application configuration.");
    public static bool TryGetDrawingSoftKeyboardOptions(this IMxuiApplication application, [NotNullWhen(true)] out DrawingSoftKeyboardOptions? options)
        => Options.TryGetValue(application ?? throw new ArgumentNullException(nameof(application)), out options);
}
