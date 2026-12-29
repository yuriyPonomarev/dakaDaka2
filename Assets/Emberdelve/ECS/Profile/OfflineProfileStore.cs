using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Emberdelve.Items
{
    [Serializable]
    public sealed class OfflineProfileEnvelope
    {
        public int version = 2;
        public string classId;
        public long revision;
        public int gold;
        public string activeRaid;
        public string supplied;
        public string stash;
        public string loadout;
        public string ammunition;
        public string ammunitionChecksum;
        public string checksum;
        public string Digest() => ContainerSnapshot.ChecksumOf(version + "|" + classId + "|" + revision + "|" + gold + "|" + activeRaid + "|" + stash + "|" + loadout + (string.IsNullOrEmpty(supplied) ? "" : "|" + supplied) +
            (version == 1 ? "" : "|" + ammunition + "|" + ammunitionChecksum));
    }

    /// <summary>Owns the save file, its compare-and-replace transaction and the per-raid lock.
    /// The caller validates item definitions against the catalog without passing Unity objects to storage.</summary>
    public sealed class OfflineProfileStore : IDisposable
    {
        public delegate bool ValidateSnapshot(PreparationState snapshot, out string reason);
        public delegate bool MigrateSnapshot(PreparationState snapshot, out bool changed, out string reason);

        private readonly string _path;
        private readonly string _classId;
        private readonly ValidateSnapshot _validate;
        private readonly MigrateSnapshot _migrate;
        private FileStream _raidLease;

        public OfflineProfileStore(string path, string classId, ValidateSnapshot validate, MigrateSnapshot migrate)
        {
            _path = path;
            _classId = classId;
            _validate = validate ?? throw new ArgumentNullException(nameof(validate));
            _migrate = migrate ?? throw new ArgumentNullException(nameof(migrate));
        }

        public string SavePath => _path;

        public void Dispose()
        {
            _raidLease?.Dispose();
            _raidLease = null;
        }

        public bool TryLockRaid(out string reason)
        {
            reason = "This profile is already in a raid in another game instance";
            if (_raidLease != null) return false;
            try
            {
                _raidLease = new FileStream(_path + ".raidlock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                reason = null;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; }
        }

        // A missing file is a new profile. A failed read must never be treated as a new profile.
        public bool TryRead(out PreparationState state, out bool replaced, out string reason)
        {
            state = null;
            replaced = false;
            reason = null;
            if (!File.Exists(_path)) return true;
            try { return Decode(File.ReadAllText(_path, Encoding.UTF8), out state, out replaced, out reason); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            { reason = "Could not open profile: " + e.Message; return false; }
        }

        public bool TryCommit(PreparationState next, long expectedRevision, out string reason)
        {
            next.Stash.Seal();
            next.Ready.Seal();
            if (!_validate(next, out reason)) return false;
            if (expectedRevision == long.MaxValue) { reason = "Profile revision limit reached"; return false; }
            next.Revision = expectedRevision + 1;
            var envelope = new OfflineProfileEnvelope { classId = _classId, revision = next.Revision, gold = next.Gold,
                activeRaid = next.ActiveRaid, supplied = next.Supplied, stash = next.Stash.ToJson(), loadout = next.Ready.ToJson(), ammunition = next.Ammunition.ToJson() };
            envelope.ammunitionChecksum = ContainerSnapshot.ChecksumOf(envelope.ammunition);
            envelope.checksum = envelope.Digest();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                using (var lease = new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    if (File.Exists(_path))
                    {
                        if (!Decode(File.ReadAllText(_path, Encoding.UTF8), out var disk, out _, out reason)) return false;
                        if (disk.Revision != expectedRevision) { reason = "Profile changed in another game instance. Reopen preparation."; return false; }
                    }
                    else if (expectedRevision != -1) { reason = "Profile file disappeared; refusing to recreate it"; return false; }
                    using (var file = new FileStream(_path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(envelope, true));
                        file.Write(bytes, 0, bytes.Length); file.Flush(true);
                    }
                    if (File.Exists(_path)) File.Replace(_path + ".tmp", _path, _path + ".bak");
                    else File.Move(_path + ".tmp", _path);
                }
                reason = null;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            { reason = "Could not save profile. Nothing changed: " + e.Message; return false; }
        }

        private bool Decode(string json, out PreparationState state, out bool replaced, out string reason)
        {
            state = null; replaced = false; reason = "Profile is damaged or from an unsupported version; the file was kept unchanged";
            OfflineProfileEnvelope envelope;
            try { envelope = JsonUtility.FromJson<OfflineProfileEnvelope>(json); } catch (ArgumentException) { return false; }
            if (envelope == null || (envelope.version != 1 && envelope.version != 2) || envelope.classId != _classId || envelope.revision < 0 || envelope.checksum != envelope.Digest()) return false;
            if (!ContainerSnapshot.TryFromJson(envelope.stash, out var stash, out reason) ||
                !LoadoutSnapshot.TryFromJson(envelope.loadout, out var kit, out reason)) return false;
            var ammunition = new OfflineAmmunition();
            if (envelope.version == 2 && (string.IsNullOrEmpty(envelope.ammunition) ||
                envelope.ammunitionChecksum != ContainerSnapshot.ChecksumOf(envelope.ammunition) ||
                !AmmunitionJson.TryFromJson(envelope.ammunition, out ammunition, out reason))) return false;
            var candidate = new PreparationState { Ammunition = ammunition, Revision = envelope.revision, Gold = envelope.gold, ActiveRaid = envelope.activeRaid ?? "", Supplied = envelope.supplied ?? "", Stash = stash, Ready = kit };
            if (!_migrate(candidate, out replaced, out reason) || !_validate(candidate, out reason)) return false;
            state = candidate;
            return true;
        }
    }
}
