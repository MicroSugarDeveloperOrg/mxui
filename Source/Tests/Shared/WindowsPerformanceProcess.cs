using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.TestSupport;

internal static class WindowsPerformanceProcess
{
    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeed = 1;
    private static readonly nint CurrentProcess = -1;
    private static readonly uint StateSize = (uint)Marshal.SizeOf<PowerState>();
    private static PowerState? _previousPowerState;

    private static string? _error;
    private static bool _enabled;

    internal static void Initialize(TestContext context)
    {
        if (!OperatingSystem.IsWindows()) return;
        _enabled = true;
        try
        {
            var previous = ReadPowerState();
            SetPowerState(new PowerState { Version = 1, ControlMask = ExecutionSpeed, StateMask = 0 });
            _previousPowerState = previous;
            var actual = ReadPowerState();
            if ((actual.ControlMask & ExecutionSpeed) == 0 || (actual.StateMask & ExecutionSpeed) != 0)
                _error = $"Unexpected power policy: control={actual.ControlMask:X8}, state={actual.StateMask:X8}";
        }
        catch (Win32Exception ex)
        {
            _error = $"{ex.Message} Win32={ex.NativeErrorCode}";
        }
        catch (EntryPointNotFoundException ex)
        {
            _error = ex.Message;
        }
        if (_error != null) context.WriteLine(_error);
    }

    internal static void Require(TestContext context)
    {
        if (!_enabled) return;
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        var status = _error == null ? "disabled" : $"setup failed: {_error}";
        context.WriteLine($"Windows execution-speed throttling={status}, priority={process.PriorityClass}");
        if (_error != null) Assert.Inconclusive(_error);
    }

    public static void Cleanup()
    {
        if (_previousPowerState is not { } previous)
            return;

        SetPowerState(previous);
        var actual = ReadPowerState();
        var restored = actual.Version == previous.Version &&
            actual.ControlMask == previous.ControlMask &&
            actual.StateMask == previous.StateMask;
        if (Environment.GetEnvironmentVariable("MXUI_CORE_POWER_THROTTLING_LOG") is { Length: > 0 } logPath)
        {
            File.WriteAllLines(logPath,
            [
                $"Before Version={previous.Version} ControlMask=0x{previous.ControlMask:X8} StateMask=0x{previous.StateMask:X8}",
                $"After  Version={actual.Version} ControlMask=0x{actual.ControlMask:X8} StateMask=0x{actual.StateMask:X8}",
                $"Restored={restored}"
            ]);
        }

        if (!restored)
            throw new InvalidOperationException("The test host did not restore the original Windows process power-throttling policy.");

        _previousPowerState = null;
    }

    private static PowerState ReadPowerState()
    {
        var state = new PowerState { Version = 1 };
        if (!GetProcessInformation(CurrentProcess, ProcessPowerThrottling, ref state, StateSize))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GetProcessInformation(ProcessPowerThrottling) failed.");
        return state;
    }

    private static void SetPowerState(PowerState state)
    {
        if (!SetProcessInformation(CurrentProcess, ProcessPowerThrottling, in state, StateSize))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "SetProcessInformation(ProcessPowerThrottling) failed.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessInformation(nint process, int informationClass, ref PowerState state, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessInformation(nint process, int informationClass, in PowerState state, uint size);
}
