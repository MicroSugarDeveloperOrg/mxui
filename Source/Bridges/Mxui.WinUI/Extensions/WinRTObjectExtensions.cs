using Microsoft.UI.Xaml;
using WinRT;
using WinRT.Interop;

namespace MicroSugar.Mxui.WinUI.Extensions;

internal static class WinRTObjectExtensions
{
    extension(Window thisWindow)
    {
        public int Dpi
        {
            get
            {
                var handle = WindowNative.GetWindowHandle(thisWindow);
                return WinRTInterops.GetDpiForWindow(handle);
            }
        }
    }

    extension(IWinRTObject thisObject)
    {
        public nint Handle
        {
            get
            {
                if (thisObject is null)
                    throw new ArgumentNullException(nameof(thisObject));
                return thisObject.NativeObject.ThisPtr;
            }
        }   
    }
}
