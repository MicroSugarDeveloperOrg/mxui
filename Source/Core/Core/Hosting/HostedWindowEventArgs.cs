using System;

namespace MicroSugar.Mxui.Hosting;

/// <summary><see cref="IForeignWindowHost.SessionStateChanged"/> 的事件参数。</summary>
public sealed class HostedWindowStateChangedEventArgs : EventArgs
{
    /// <param name="previousState">变更前的状态。初次进入 <see cref="HostedWindowState.Attaching"/> 时为 <see cref="HostedWindowState.Detached"/>。</param>
    /// <param name="currentState">变更后的状态。权威事实读 <see cref="HostedWindowSession.State"/>。</param>
    public HostedWindowStateChangedEventArgs(HostedWindowState previousState, HostedWindowState currentState)
    {
        PreviousState = previousState;
        CurrentState = currentState;
    }

    /// <summary>变更前的状态。</summary>
    public HostedWindowState PreviousState { get; }

    /// <summary>变更后的状态。</summary>
    public HostedWindowState CurrentState { get; }
}

/// <summary><see cref="IForeignWindowHost.HostLost"/> 的事件参数。</summary>
public sealed class HostLostEventArgs : EventArgs
{
    /// <param name="reason">失联原因。已在 <see cref="HostLostReason"/> 逐条列明成因与对策。</param>
    public HostLostEventArgs(HostLostReason reason)
    {
        Reason = reason;
    }

    /// <summary>失联原因。</summary>
    public HostLostReason Reason { get; }
}
