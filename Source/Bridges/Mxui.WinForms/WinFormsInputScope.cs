using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// Standard TextInputContentType as the window's Text Services Framework input scope, which the Windows touch keyboard
/// uses to pick its layout. Shared by native text boxes and the drawn surface. Only well-established scopes are used;
/// kinds without one (Social) keep the default layout.
/// </summary>
internal static partial class WinFormsInputScope
{
    // InputScope values from inputscope.h.
    private const int Default = 0, Url = 1, EmailSmtpAddress = 5, PersonalFullName = 7, Digits = 28, Number = 29, Password = 31, AlphanumericHalfWidth = 40, Search = 50;

    [LibraryImport("msctf.dll")]
    private static partial int SetInputScope(nint hwnd, int inputScope);

    internal static int For(TextInputContentType type) => type switch
    {
        TextInputContentType.Alpha => AlphanumericHalfWidth,
        TextInputContentType.Digits or TextInputContentType.Pin => Digits,
        TextInputContentType.Number => Number,
        TextInputContentType.Email => EmailSmtpAddress,
        TextInputContentType.Url => Url,
        TextInputContentType.Name => PersonalFullName,
        TextInputContentType.Password => Password,
        TextInputContentType.Search => Search,
        _ => Default
    };

    /// <summary>Applies now, or once the control's window exists.</summary>
    internal static void Apply(Control control, TextInputContentType type)
    {
        if (control.IsDisposed) return;
        if (control.IsHandleCreated) { _ = SetInputScope(control.Handle, For(type)); return; }
        void Created(object? sender, EventArgs e) { control.HandleCreated -= Created; _ = SetInputScope(control.Handle, For(type)); }
        control.HandleCreated += Created;
    }
}
