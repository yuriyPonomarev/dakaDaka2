using System;
using UnityEngine.SceneManagement;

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

    /// <summary>
    /// Session boundary for the lobby and offline tools. ECS registers the launch handler before the first scene loads.
    /// </summary>
    public static class NetLobbyBridge
    {
        /// <summary>Starts a client (host == false) or a host. Returns "" on success, else the reason it could not start.</summary>
        public delegate string StartHandler(bool host, string address, int port, string classId, string slot);

        private static StartHandler _start;
        private static Action _cancel;
        private static Func<bool, bool> _resultNavigation;
        private static Action _pendingRetry;
        private static string _sessionSlot;

        public const string NetworkFloorPath = "Assets/Emberdelve/ECS/Scenes/" + App.SliceLauncher.SceneName + ".unity";

        public static bool TryGetRaidScene(out string scene, out string error)
        {
            scene = App.SliceLauncher.SceneName;
            bool available = SceneUtility.GetBuildIndexByScenePath(NetworkFloorPath) >= 0;
            error = available ? "" : scene + " is not included in this build";
            return available;
        }

        public static bool IsAvailable => _start != null;
        public static NetLobbyPhase Phase { get; private set; } = NetLobbyPhase.Idle;
        public static string Status { get; private set; } = "";
        public static bool ConnectingOrConnected => Phase == NetLobbyPhase.Connecting || Phase == NetLobbyPhase.Connected;

        // A local raid has two worlds too. Only the launch request distinguishes it.
        public static bool HasNetworkSession => App.SliceLauncher.SceneMode is
            Components.LaunchMode.Host or Components.LaunchMode.Client or Components.LaunchMode.Dedicated;

        public static bool AllowsOfflineTools => !ConnectingOrConnected && !HasNetworkSession;

        /// <summary>Raised whenever <see cref="Phase"/> or <see cref="Status"/> changes.</summary>
        public static event Action Changed;

        /// <summary>
        /// The development-scoped identity this process joins with (NOT authentication; see NETWORK_SPIKE). Generated once per
        /// process, so leaving and joining again in the same session is a rejoin under the same slot; two game windows on one PC get
        /// two different slots. A command-line -ember-slot overrides it.
        /// </summary>
        public static string SessionSlot
        {
            get
            {
                if (string.IsNullOrEmpty(_sessionSlot)) _sessionSlot = "p" + Guid.NewGuid().ToString("N").Substring(0, 8);
                return _sessionSlot;
            }
        }

        public static void Register(StartHandler start, Action cancel, Func<bool, bool> resultNavigation = null)
        {
            _start = start;
            _cancel = cancel;
            _resultNavigation = resultNavigation;
        }

        /// <summary>Leave or retry an ended network run through the network session owner.</summary>
        public static bool NavigateResult(bool retry) => _resultNavigation != null && _resultNavigation(retry);

        /// <summary>Queued only after the old network manager is destroyed; consumed by the next lobby update.</summary>
        public static void QueueRetry(bool host, string address, int port, string classId)
        {
            _pendingRetry = () => TryStart(host, address, port, classId, out _);
        }

        public static void StartPendingRetry()
        {
            if (_pendingRetry == null || ConnectingOrConnected || HasNetworkSession) return;
            Action retry = _pendingRetry;
            _pendingRetry = null;
            retry();
        }

        /// <summary>Asks the network layer to start. A false result carries the reason (also reported as the status).</summary>
        public static bool TryStart(bool host, string address, int port, string classId, out string error)
        {
            error = "";
            if (_start == null)
            {
                error = "networking is not available in this build";
                Report(NetLobbyPhase.Failed, error);
                return false;
            }

            if (ConnectingOrConnected)
            {
                error = "already " + (Phase == NetLobbyPhase.Connecting ? "connecting" : "connected");
                return false;
            }

            Report(NetLobbyPhase.Connecting, host ? "starting host..." : "connecting to " + address + ":" + port + "...");
            string result;
            try { result = _start(host, address, port, classId, SessionSlot); }
            catch (Exception e) { result = "start failed: " + e.Message; }

            if (!string.IsNullOrEmpty(result))
            {
                error = result;
                Report(NetLobbyPhase.Failed, result);
                return false;
            }

            return true;
        }

        public static void Cancel()
        {
            if (_cancel != null) _cancel();
        }

        public static void Report(NetLobbyPhase phase, string status)
        {
            Phase = phase;
            Status = status ?? "";
            Action handler = Changed;
            if (handler != null) handler();
        }

        /// <summary>Back to a blank state (tests; a fresh lobby after a finished session keeps the last message on purpose).</summary>
        public static void ResetForTests()
        {
            Phase = NetLobbyPhase.Idle;
            Status = "";
            _sessionSlot = null;
            _pendingRetry = null;
        }
    }
}
