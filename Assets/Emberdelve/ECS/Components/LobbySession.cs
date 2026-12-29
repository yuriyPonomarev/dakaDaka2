using System;

namespace Emberdelve.Core
{
    /// <summary>Where the lobby's Online panel is in the join flow.</summary>
    public enum NetLobbyPhase
    {
        Idle = 0,
        Connecting = 1,
        Connected = 2,
        /// <summary>The server (or the transport) said no before the player ever got in.</summary>
        Refused = 3,
        /// <summary>The player was in and the connection ended (server gone, left with Escape).</summary>
        Left = 4,
        Failed = 5
    }

    /// <summary>Read-only connection status and commands for the lobby and result panels.</summary>
    public interface ILobbySession
    {
        bool IsAvailable { get; }
        bool HasNetworkSession { get; }
        bool ConnectingOrConnected { get; }
        NetLobbyPhase Phase { get; }
        string Status { get; }
        event Action Changed;
        void StartSession(bool host, string endpoint, string classId);
        bool NavigateResult(bool retry);
        void Cancel();
        void StartPendingRetry();
    }
}
