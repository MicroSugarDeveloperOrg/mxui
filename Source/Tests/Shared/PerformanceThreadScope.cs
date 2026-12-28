using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.TestSupport;

/// <summary>Disables Windows execution-speed throttling on the synchronous measurement thread.</summary>
internal readonly struct PerformanceThreadScope : IDisposable
{
    private const int ThreadPowerThrottling = 3;
    private const uint ExecutionSpeed = 1;
    private const uint CurrentVersion = 1;
    private static readonly nint CurrentThread = -2;
    private static readonly uint StateSize = (uint)Marshal.SizeOf<ThreadPowerThrottlingState>();

    private readonly ThreadPowerThrottlingState _previous;
    private readonly int _managedThreadId;

    private PerformanceThreadScope(ThreadPowerThrottlingState previous)
    {
        _previous = previous;
        _managedThreadId = Environment.CurrentManagedThreadId;
    }

    internal static PerformanceThreadScope Enter()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
            return default;

        var previous = GetPolicy();
        var policy = new ThreadPowerThrottlingState { Version = CurrentVersion, ControlMask = ExecutionSpeed };
        SetPolicy(policy);
        return new PerformanceThreadScope(previous);
    }

    public void Dispose()
    {
        if (_managedThreadId == 0)
            return;

        if (_managedThreadId != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("The measurement scope must exit on the thread that entered it.");

        SetPolicy(_previous);
    }

    private static ThreadPowerThrottlingState GetPolicy()
    {
        var state = new ThreadPowerThrottlingState { Version = CurrentVersion };
        if (!GetThreadInformation(CurrentThread, ThreadPowerThrottling, ref state, StateSize))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return state;
    }

    private static void SetPolicy(ThreadPowerThrottlingState state)
    {
        if (!SetThreadInformation(CurrentThread, ThreadPowerThrottling, in state, StateSize))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ThreadPowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetThreadInformation(nint thread, int informationClass,
        ref ThreadPowerThrottlingState state, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetThreadInformation(nint thread, int informationClass,
        in ThreadPowerThrottlingState state, uint size);
}
