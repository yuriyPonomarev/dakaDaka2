using System;

namespace Emberdelve.Items
{
    /// <summary>One departure and its first terminal result. A failed disk write can only retry that result.</summary>
    public sealed class ProfileRaid
    {
        public delegate bool SaveResult(string raidId, LoadoutSnapshot kit, OfflineAmmunition ammo,
            out string reason, bool cancelled);

        public string Id { get; }
        public LoadoutSnapshot Kit { get; }
        public OfflineAmmunition Ammunition { get; }
        public bool Pending { get; private set; }

        private readonly SaveResult _save;
        private LoadoutSnapshot _returning;
        private OfflineAmmunition _returningAmmo;
        private bool _cancelled;
        private bool _saved;

        public ProfileRaid(string id, LoadoutSnapshot kit, OfflineAmmunition ammunition, SaveResult save)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Missing raid ID", nameof(id));
            Id = id;
            Kit = kit ?? throw new ArgumentNullException(nameof(kit));
            Ammunition = ammunition ?? throw new ArgumentNullException(nameof(ammunition));
            _save = save ?? throw new ArgumentNullException(nameof(save));
        }

        public bool QueueResult(string raidId, LoadoutSnapshot kit, OfflineAmmunition ammo)
        {
            if (_saved || raidId != Id) return false;
            if (Pending) return true;
            _returning = kit?.Clone();
            _returningAmmo = ammo?.Clone();
            Pending = true;
            return true;
        }

        public void QueueCancellation()
        {
            if (Pending || _saved) return;
            _cancelled = true;
            QueueResult(Id, Kit, Ammunition);
        }

        public bool TrySave(out string reason)
        {
            reason = null;
            if (!Pending) return true;
            if (!_save(Id, _returning, _returningAmmo, out reason, _cancelled)) return false;
            _saved = true;
            Pending = false;
            return true;
        }
    }
}
