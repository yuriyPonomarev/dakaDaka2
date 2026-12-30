using LaunchMode = Emberdelve.Components.LaunchMode;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.Core
{
    /// <summary>
    /// R7: which player a viewer (HUD, bag screen, feedback, result screen) is bound to. The locally controlled player is
    /// the one the run director names; with no run director (the lobby) nothing is bound and only
    /// <see cref="NoPlayer"/> events show. A viewer asks <see cref="Shows"/> for every per-player event.
    /// </summary>
    public static class PlayerView
    {
        public const int NoPlayer = 0;
        private static readonly List<IFloorBody> _bodies = new List<IFloorBody>();
        internal static IReadOnlyList<IFloorBody> Bodies => _bodies;
        internal static void Enter(IFloorBody body)
        {
            if (!_bodies.Contains(body)) _bodies.Add(body);
        }
        internal static void Leave(IFloorBody body) => _bodies.Remove(body);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearBodies() => _bodies.Clear();

        public static ILocalPlayerSource LocalSource { get; internal set; }
        internal static Func<LaunchMode> ReadSceneMode;
#if UNITY_EDITOR
        public static LaunchMode PreviewMode { get; set; } = LaunchMode.Offline;
#endif
        public static LaunchMode SceneMode
        {
            get
            {
#if UNITY_EDITOR
                if (!Application.isPlaying) return PreviewMode;
#endif
                return ReadSceneMode?.Invoke() ?? LaunchMode.Offline;
            }
        }

        public static int LocalPlayerId =>
            LocalSource is UnityEngine.Object owner && !owner
                ? NoPlayer : LocalSource?.LocalPlayerId ?? NoPlayer;

        /// <summary>True when an event owned by <paramref name="ownerId"/> belongs on the local viewer: its own player, or a global one.</summary>
        public static bool Shows(int ownerId)
        {
            if (ownerId == NoPlayer) return true;
            int local = LocalPlayerId;
            return local != NoPlayer && local == ownerId;
        }
    }

    /// <summary>Implemented by the run director: the id of the locally controlled player.</summary>
    public interface ILocalPlayerSource
    {
        int LocalPlayerId { get; }
    }
}
