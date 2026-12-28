using System.Diagnostics.CodeAnalysis;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Android.Rendering;

internal static class AndroidTextEditMenu
{
    internal static bool TryBegin(ITextEditMenuSource source, Point point, Action cancelContact,
        [NotNullWhen(true)] out TextEditMenu? menu)
    {
        if (!source.TryGetTextEditMenu(point, out menu) || menu is null) return false;
        cancelContact();
        return true;
    }
}
