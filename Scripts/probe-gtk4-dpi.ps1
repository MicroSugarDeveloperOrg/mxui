param(
    [int]$ProcessId = 0
)

$ErrorActionPreference = 'Stop'

if (-not ('MxuiGtk4DpiProbe' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class MxuiGtk4DpiProbe
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AreDpiAwarenessContextsEqual(IntPtr first, IntPtr second);

    [DllImport("user32.dll")]
    public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetClientRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
}
'@
}

if ($ProcessId -ne 0) {
    $sampleProcess = Get-Process -Id $ProcessId
} else {
    $candidates = @(Get-Process -Name 'Sample.GTK4' -ErrorAction SilentlyContinue |
        Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero })
    if ($candidates.Count -eq 0) {
        throw 'No visible Sample.GTK4 window found. Start the sample or pass -ProcessId.'
    }
    if ($candidates.Count -gt 1) {
        throw "Multiple Sample.GTK4 processes found. Pass -ProcessId: $($candidates.Id -join ', ')"
    }
    $sampleProcess = $candidates[0]
}

$hwnd = $sampleProcess.MainWindowHandle
if ($hwnd -eq [IntPtr]::Zero) {
    throw "Process $($sampleProcess.Id) has no visible main window. Open Sample.GTK4 first."
}

$windowContext = [MxuiGtk4DpiProbe]::GetWindowDpiAwarenessContext($hwnd)
$awareness = [MxuiGtk4DpiProbe]::GetAwarenessFromDpiAwarenessContext($windowContext)
$isPerMonitorV2 = [MxuiGtk4DpiProbe]::AreDpiAwarenessContextsEqual($windowContext, [IntPtr]::new(-4))

# Temporarily make this thread per-monitor aware so Win32 does not virtualize rectangles.
$previousContext = [MxuiGtk4DpiProbe]::SetThreadDpiAwarenessContext([IntPtr]::new(-4))
if ($previousContext -eq [IntPtr]::Zero) {
    throw 'Could not switch probe thread DPI awareness; physical sizes may be virtualized.'
}
try {
    $dpi = [MxuiGtk4DpiProbe]::GetDpiForWindow($hwnd)
    if ($dpi -eq 0) { throw 'GetDpiForWindow returned zero; the window may have closed.' }
    $client = [MxuiGtk4DpiProbe+Rect]::new()
    $outer = [MxuiGtk4DpiProbe+Rect]::new()
    if (-not [MxuiGtk4DpiProbe]::GetClientRect($hwnd, [ref]$client)) {
        throw 'GetClientRect failed; the window may have closed.'
    }
    if (-not [MxuiGtk4DpiProbe]::GetWindowRect($hwnd, [ref]$outer)) {
        throw 'GetWindowRect failed; the window may have closed.'
    }
} finally {
    [void][MxuiGtk4DpiProbe]::SetThreadDpiAwarenessContext($previousContext)
}

$awarenessName = switch ($awareness) {
    0 { 'Unaware' }
    1 { 'SystemAware' }
    2 { if ($isPerMonitorV2) { 'PerMonitorV2' } else { 'PerMonitor' } }
    default { "Unknown ($awareness)" }
}

[pscustomobject]@{
    ProcessId = $sampleProcess.Id
    WindowTitle = $sampleProcess.MainWindowTitle
    DpiAwareness = $awarenessName
    WindowDpi = $dpi
    WindowScale = [math]::Round($dpi / 96.0, 4)
    ClientPhysicalWidth = $client.Right - $client.Left
    ClientPhysicalHeight = $client.Bottom - $client.Top
    WindowPhysicalWidth = $outer.Right - $outer.Left
    WindowPhysicalHeight = $outer.Bottom - $outer.Top
}
