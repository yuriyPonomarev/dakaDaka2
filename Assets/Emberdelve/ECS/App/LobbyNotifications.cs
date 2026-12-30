using System;
using Emberdelve.Core;

namespace Emberdelve.Flow
{
    // Only the optional inspection HUD mirrors lobby events. The live lobby owns its own status text.
    internal static class LobbyNotifications
    {
        public static Action<string> Toast;
        public static Action<RunState> RunStateChanged;
    }
}
