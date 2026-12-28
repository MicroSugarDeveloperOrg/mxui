using System.Runtime.CompilerServices;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.WinUI;

internal sealed class WinUICursor : IDisposable
{
    private readonly FrameworkElement _element;
    private InputSystemCursor? _cursor;
    private CursorShape? _shape;
    private bool _pointerInside, _hidden;

    internal WinUICursor(FrameworkElement element)
    {
        _element = element;
        _element.PointerEntered += OnPointerEntered;
        _element.PointerExited += OnPointerExited;
        _element.Unloaded += OnUnloaded;
    }

    internal void Set(CursorShape shape)
    {
        if (_shape == shape) return;
        var cursor = InputSystemCursor.Create(Map(shape));
        try
        {
            SetProtectedCursor(_element, cursor);
        }
        catch
        {
            cursor.Dispose();
            throw;
        }

        var previous = _cursor;
        _cursor = cursor;
        _shape = shape;
        UpdateVisibility();
        previous?.Dispose();
    }

    // Native XAML elements keep their original WinRT identity in NativeAOT.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ProtectedCursor")]
    private static extern void SetProtectedCursor(UIElement element, InputCursor? cursor);

    private void UpdateVisibility()
        => WinUICursorVisibility.Set(ref _hidden, _pointerInside && _shape == CursorShape.None);

    private void OnPointerEntered(object sender, PointerRoutedEventArgs args)
    {
        _pointerInside = true;
        UpdateVisibility();
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs args) => Leave();
    private void OnUnloaded(object sender, RoutedEventArgs args) => Leave();

    private void Leave()
    {
        _pointerInside = false;
        UpdateVisibility();
    }

    public void Dispose()
    {
        _element.PointerEntered -= OnPointerEntered;
        _element.PointerExited -= OnPointerExited;
        _element.Unloaded -= OnUnloaded;
        Leave();
        var cursor = _cursor;
        _cursor = null;
        if (cursor is null) return;
        try { SetProtectedCursor(_element, null); }
        finally { cursor.Dispose(); }
    }

    private static InputSystemCursorShape Map(CursorShape shape) => shape switch
    {
        CursorShape.IBeam => InputSystemCursorShape.IBeam,
        CursorShape.Wait => InputSystemCursorShape.Wait,
        CursorShape.Cross => InputSystemCursorShape.Cross,
        CursorShape.SizeUpDown => InputSystemCursorShape.SizeNorthSouth,
        CursorShape.SizeLeftRight => InputSystemCursorShape.SizeWestEast,
        CursorShape.SizeNorthWestSouthEast => InputSystemCursorShape.SizeNorthwestSoutheast,
        CursorShape.SizeNorthEastSouthWest => InputSystemCursorShape.SizeNortheastSouthwest,
        CursorShape.SizeAll => InputSystemCursorShape.SizeAll,
        CursorShape.No => InputSystemCursorShape.UniversalNo,
        CursorShape.Hand => InputSystemCursorShape.Hand,
        CursorShape.Help => InputSystemCursorShape.Help,
        CursorShape.UpArrow => InputSystemCursorShape.UpArrow,
        _ => InputSystemCursorShape.Arrow,
    };
}
