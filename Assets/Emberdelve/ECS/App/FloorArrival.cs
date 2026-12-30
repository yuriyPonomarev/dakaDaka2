using Emberdelve.Components;
using Emberdelve.UI;
using Emberdelve.View;
using UnityEngine;

namespace Emberdelve.App
{
    // Transit can be skipped entirely between two snapshots. Either the new
    // floor map or the authoritative snapshot can be the first to arrive.
    public struct FloorArrival
    {
        private int source;
        private double began;
        public int Destination { get; private set; }
        public bool Active => Destination != 0;
        public bool ServerReady { get; private set; }
        public bool Expired(double now) => Active && now - began >= 65;

        public void Observe(RaidSnapshot raid, int map, double now)
        {
            if (raid.Finished) { this = default; return; }
            if (source == 0)
            {
                if (raid.Phase == RaidPhase.Running) source = raid.Floor;
                return;
            }
            if (!Active && (raid.Phase == RaidPhase.Transit || map > source || raid.Floor > source))
            {
                Destination = source + 1;
                began = now;
            }
            ServerReady = Active && raid.Floor == Destination && raid.Phase == RaidPhase.Running;
        }

        public bool TryEnter(int presented)
        {
            if (!Active || !ServerReady || presented != Destination) return false;
            source = Destination;
            Destination = 0;
            ServerReady = false;
            return true;
        }
    }

    public sealed partial class SliceLauncher
    {
        private RoomViewSystem floorView;
        private FloorArrival arrival;
        private FloorLoadingScreen loading;
        public bool ChangingFloor => arrival.Active;

        internal bool ObserveFloor(RaidSnapshot raid, int map)
        {
            if (floorView == null) return false;
            arrival.Observe(raid, map, Time.realtimeSinceStartupAsDouble);
            return ChangingFloor;
        }

        private void PresentArrival()
        {
            if (!ChangingFloor || ending || Result.Number != 0)
            {
                loading?.Hide();
                return;
            }
            if (arrival.Expired(Time.realtimeSinceStartupAsDouble))
            {
                Failure = "Не удалось загрузить этаж. Возврат в лобби.";
                ending = true;
                return;
            }
            int target = arrival.Destination;
            bool prepared = floorView.ReadyFloor == target;
            if (loading != null && loading.Visible && arrival.TryEnter(floorView.ReadyFloor))
            {
                loading.Hide();
                return;
            }
            loading ??= new FloorLoadingScreen(Camera);
            loading.Show(target, floorView.PresentedFloor == target, prepared, arrival.ServerReady);
        }

        private void ReleaseArrival()
        {
            loading?.Dispose();
            loading = null;
            floorView = null;
            arrival = default;
        }
    }
}
