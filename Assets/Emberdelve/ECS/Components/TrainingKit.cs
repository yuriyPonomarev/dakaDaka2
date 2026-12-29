using System;

namespace Emberdelve.Combat
{
    /// <summary>
    /// R1c1: WHO is sending a combat command, as the authority sees it. Plain data on purpose (one int), so a
    /// future server builds it from the network connection a packet arrived on and never from the packet body.
    /// <list type="bullet">
    /// <item><see cref="None"/> (default): no identity; every sender-bound command from it is refused.</item>
    /// <item><see cref="ForPlayer"/>: a player session; owns exactly the combat entities the host bound to it.</item>
    /// <item><see cref="TrustedHost"/>: the process that runs the world (AI, fixtures, scripted entities). It acts for
    /// entities NO player owns, and can never act for a player's entity.</item>
    /// </list>
    /// In the local process the player sender id is the player id the run director already admitted; U3A replaces
    /// the source (connection/session id) without changing the contract.
    /// </summary>
    public readonly struct CombatSenderId : IEquatable<CombatSenderId>
    {
        public readonly int Value;

        private CombatSenderId(int value) { Value = value; }

        public static CombatSenderId None => default;
        public static CombatSenderId TrustedHost => new CombatSenderId(-1);
        public static CombatSenderId ForPlayer(int playerId) => new CombatSenderId(playerId > 0 ? playerId : 0);

        public bool IsNone => Value == 0;
        public bool IsTrustedHost => Value == -1;
        public bool IsPlayer => Value > 0;

        public bool Equals(CombatSenderId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is CombatSenderId other && Equals(other);
        public override int GetHashCode() => Value;
        public static bool operator ==(CombatSenderId a, CombatSenderId b) => a.Value == b.Value;
        public static bool operator !=(CombatSenderId a, CombatSenderId b) => a.Value != b.Value;

        public override string ToString() => IsNone ? "none" : IsTrustedHost ? "host" : "player#" + Value;
    }

    /// <summary>Why a rig is handing the authority a kit seed (R1c2). The reason decides what the seed may change.</summary>
    public enum KitSeedReason
    {
        /// <summary>A class was (re)applied: new kit epoch, pools rebuilt and refilled, ammo pools rebuilt. A run start, not a gear change.</summary>
        ClassApply,
        /// <summary>The rig respawned / the kit was restored: new epoch (cooldowns die), regen resumes. Mana and ammo are carried, not refilled.</summary>
        Respawn,
        /// <summary>The rig died: new epoch, regen and reload suspended.</summary>
        Death,
        /// <summary>Worn equipment changed (the shared inventory/equipment revision): mana ceiling and regen rules only, clamp-only, never a refill.</summary>
        Revision,
        /// <summary>The weapon in hand changed: ammo pools the authority already knows are KEPT (no free refill); only pools it has never seen are adopted.</summary>
        Weapon,
    }
}
