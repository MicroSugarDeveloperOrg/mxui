using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Platform;

/// <summary>Local raw-input keyboard devices. RDP does not enumerate the client's
/// input devices, so an empty list in a remote session cannot establish absence.</summary>
internal static unsafe class WindowsHardwareKeyboard
{
    internal static HardwareKeyboardPresence Read()
    {
        try
        {
            if (!OperatingSystem.IsWindows() || GetSystemMetrics(0x1000) != 0) return HardwareKeyboardPresence.Unknown;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                uint count = 0;
                if (GetRawInputDeviceList(null, ref count, (uint)sizeof(Device)) == uint.MaxValue || count > 4096)
                    return HardwareKeyboardPresence.Unknown;
                if (count == 0) return HardwareKeyboardPresence.Absent;
                var devices = new Device[(int)count];
                fixed (Device* data = devices)
                {
                    var read = GetRawInputDeviceList(data, ref count, (uint)sizeof(Device));
                    if (read == uint.MaxValue)
                    { if (Marshal.GetLastWin32Error() == 122) continue; return HardwareKeyboardPresence.Unknown; }
                    for (var index = 0; index < read; index++)
                        if (data[index].Type == 1) return HardwareKeyboardPresence.Present;
                    return HardwareKeyboardPresence.Absent;
                }
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        return HardwareKeyboardPresence.Unknown;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Device { internal nint Handle; internal uint Type; }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceList(Device* devices, ref uint count, uint size);
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
