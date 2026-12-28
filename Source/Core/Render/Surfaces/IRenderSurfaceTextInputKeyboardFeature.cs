using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional action-key and automatic-keyboard policy, separate from document mirroring.</summary>
public interface IRenderSurfaceTextInputKeyboardFeature : IRenderSurfaceFeature
{
    IDisposable BindTextInputAction(Func<bool> action);
    void SetTextInputKeyboardOptions(TextInputReturnKey returnKey, bool useSystemSoftKeyboard);
}

/// <summary>Optional: the expected content kind of the focused editor (standard TextInputContentType), for soft keyboard
/// layout and input hints. Surfaces without a soft keyboard or input-scope API do not offer it.</summary>
public interface IRenderSurfaceTextInputContentFeature : IRenderSurfaceFeature
{
    void SetTextInputContentType(TextInputContentType contentType);
}

/// <summary>Optional standard InputMethod.IsInputMethodEnabled: false asks for direct character input (IME off or ASCII-only
/// input sources, as the platform allows).</summary>
public interface IRenderSurfaceTextInputMethodFeature : IRenderSurfaceFeature
{
    void SetInputMethodEnabled(bool enabled);
}

internal sealed class TextInputActionChannel
{
    private Func<bool>? _action;
    internal TextInputReturnKey ReturnKey { get; private set; }
    internal bool UseSystemSoftKeyboard { get; private set; } = true;
    internal void SetOptions(TextInputReturnKey key, bool automatic)
    { ReturnKey = key; UseSystemSoftKeyboard = automatic; }
    internal bool Invoke()
    {
        if (_action is null || ReturnKey is TextInputReturnKey.Default or TextInputReturnKey.Return) return false;
        _action(); return true; // A disabled command is still a consumed action, never a newline.
    }
    internal IDisposable Bind(Func<bool> action)
    {
        if (_action is not null) throw new InvalidOperationException("Text input action is already bound.");
        _action = action ?? throw new ArgumentNullException(nameof(action)); return new Lease(this, action);
    }
    private sealed class Lease(TextInputActionChannel owner, Func<bool> action) : IDisposable
    {
        private TextInputActionChannel? _owner = owner;
        public void Dispose()
        { var current = _owner; _owner = null; if (current is not null && ReferenceEquals(current._action, action)) current._action = null; }
    }
}
