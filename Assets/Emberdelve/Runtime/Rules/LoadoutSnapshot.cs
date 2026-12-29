using System;
using System.Collections.Generic;
using System.Text;
using Emberdelve.Data;

namespace Emberdelve.Items
{
    /// <summary>
    /// R9: the bag and the equipment of one player as ONE persistence unit. Restored atomically across both
    /// containers: both are fully validated first (each against the catalog, plus uid uniqueness across the two and
    /// against any other containers of the profile), and only then are both committed. A bad bag or a bad equipment
    /// section refuses the whole loadout and neither container changes.
    ///
    /// Same rules as <see cref="ContainerSnapshot"/>: schemaVersion, strict fields (unknown/missing/repeated are
    /// refused), canonical JSON, and a checksum over the canonical body (which includes both container documents and
    /// their own checksums). The checksum is tamper evidence, not security; server-owned storage plus validation is
    /// the real defence (U4C).
    ///
    /// D3c (schemaVersion 4): the wrapper also carries the live weapon set (<see cref="weaponSet"/>, 0 = Weapon + OffHand,
    /// 1 = AltWeapon + AltOffHand) and the utility belt (<see cref="belt"/>: four identities, "" or "i:" + item id or "u:" + uid).
    /// A model whose schemaVersion is below 4 is written WITHOUT them, byte for byte as the older versions wrote the wrapper
    /// (that is how an old document is rebuilt for its integrity check), and a version 4 document must carry both.
    /// </summary>
    public sealed class LoadoutSnapshot
    {
        /// <summary>D3c: the belt has six entries split between the 3/4 quick wheels.</summary>
        public const int BeltSlotCount = 6;

        public int schemaVersion = ContainerSnapshot.CurrentSchemaVersion;
        public ContainerSnapshot bag;
        public ContainerSnapshot equipment;
        /// <summary>D3c (version 4): the weapon set in hand, 0 or 1.</summary>
        public int weaponSet;
        /// <summary>D3c (version 4): the utility belt, one text per key: "" (empty), "i:" + itemId (a carried item) or "u:" + 32 hex digits (an item with an identity).</summary>
        public string[] belt = new string[BeltSlotCount] { "", "", "", "", "", "" };
        public string checksum = "";

        public LoadoutSnapshot Clone()
        {
            return new LoadoutSnapshot
            {
                schemaVersion = schemaVersion,
                bag = bag != null ? bag.Clone() : null,
                equipment = equipment != null ? equipment.Clone() : null,
                weaponSet = weaponSet,
                belt = belt != null ? (string[])belt.Clone() : null,
                checksum = checksum
            };
        }

        /// <summary>Seals both containers (canonical order + their checksums), then this loadout's checksum.</summary>
        public LoadoutSnapshot Seal()
        {
            if (bag != null) bag.Seal();
            if (equipment != null) equipment.Seal();
            checksum = ComputeChecksum();
            return this;
        }

        public string ComputeChecksum()
        {
            return ContainerSnapshot.ChecksumOf(BuildBody(true));
        }

        public bool ChecksumMatches()
        {
            return !string.IsNullOrEmpty(checksum) && string.Equals(checksum, ComputeChecksum(), StringComparison.Ordinal);
        }

        private string BuildBody(bool forChecksum)
        {
            StringBuilder sb = new StringBuilder(512);
            sb.Append("{\"schemaVersion\":");
            StrictJson.AppendInt(sb, schemaVersion);
            sb.Append(",\"bag\":");
            if (bag != null) bag.AppendJson(sb, forChecksum); else sb.Append("null");
            sb.Append(",\"equipment\":");
            if (equipment != null) equipment.AppendJson(sb, forChecksum); else sb.Append("null");

            if (schemaVersion >= 4)
            {
                sb.Append(",\"weaponSet\":");
                StrictJson.AppendInt(sb, weaponSet);
                sb.Append(",\"belt\":[");
                if (belt != null)
                {
                    for (int i = 0; i < belt.Length; i++)
                    {
                        if (i > 0) sb.Append(',');
                        StrictJson.AppendString(sb, belt[i] ?? "");
                    }
                }
                sb.Append(']');
            }

            return sb.ToString();
        }

        public string ToJson()
        {
            StringBuilder sb = new StringBuilder(512);
            sb.Append(BuildBody(false));
            sb.Append(",\"checksum\":");
            StrictJson.AppendString(sb, checksum ?? "");
            sb.Append('}');
            return sb.ToString();
        }

        /// <summary>
        /// Structure-only read of a loadout tree with no version handling and no migration, for an older version's
        /// integrity check (the wrapper checksum covers both containers' text, so the model is rebuilt to recompute it).
        /// </summary>
        internal static bool TryReadFieldsForVerification(JsonNode root, out LoadoutSnapshot result, out string reason)
        {
            result = null;

            if (!StrictJson.TryInt(ContainerSchema.Member(root, "schemaVersion"), "loadout schemaVersion", out int version, out reason)) return false;
            string[] fields = version >= 4
                ? new[] { "schemaVersion", "bag", "equipment", "weaponSet", "belt", "checksum" }
                : new[] { "schemaVersion", "bag", "equipment", "checksum" };
            if (!StrictJson.TryExpectObject(root, "loadout snapshot", fields,
                    out Dictionary<string, JsonNode> map, out reason)) return false;

            LoadoutSnapshot parsed = new LoadoutSnapshot();
            if (!StrictJson.TryInt(map["schemaVersion"], "loadout schemaVersion", out parsed.schemaVersion, out reason)) return false;
            if (!ContainerSnapshot.TryReadFields(map["bag"], "loadout bag", out parsed.bag, out reason)) return false;
            if (!ContainerSnapshot.TryReadFields(map["equipment"], "loadout equipment", out parsed.equipment, out reason)) return false;
            if (!StrictJson.TryString(map["checksum"], "loadout checksum", out parsed.checksum, out reason)) return false;

            if (version >= 4)
            {
                if (!StrictJson.TryInt(map["weaponSet"], "loadout weaponSet", out parsed.weaponSet, out reason)) return false;
                if (parsed.weaponSet < 0 || parsed.weaponSet > 1) { reason = "invalid legacy weapon set"; return false; }
                int legacySlots = version >= 5 ? BeltSlotCount : 4;
                if (!StrictJson.TryArray(map["belt"], "legacy belt", legacySlots, out List<JsonNode> entries, out reason)) return false;
                if (entries.Count != legacySlots) { reason = $"a version {version} belt has exactly {legacySlots} entries"; return false; }
                parsed.belt = new string[legacySlots];
                for (int i = 0; i < legacySlots; i++)
                    if (!StrictJson.TryString(entries[i], "legacy belt entry", out parsed.belt[i], out reason)
                        || !TryReadBeltKey(parsed.belt[i], out _, out _, out reason)) return false;
            }

            result = parsed;
            return true;
        }

        /// <summary>Strict structural parse, canonical-only input and the same migration rules as <see cref="ContainerSnapshot.TryFromJson"/>; content validation happens in <see cref="TryRestore"/>.</summary>
        public static bool TryFromJson(string json, out LoadoutSnapshot snapshot, out string reason)
        {
            snapshot = null;
            if (!StrictJson.TryParse(json, out JsonNode root, out reason)) return false;
            if (!ContainerSchema.TryReadVersionAndUpgrade(root, "loadout snapshot", out bool migrated, out reason)) return false;

            if (!StrictJson.TryExpectObject(root, "loadout snapshot", new[] { "schemaVersion", "bag", "equipment", "weaponSet", "belt", "checksum" },
                    out Dictionary<string, JsonNode> map, out reason)) return false;

            LoadoutSnapshot result = new LoadoutSnapshot();
            if (!StrictJson.TryInt(map["schemaVersion"], "loadout schemaVersion", out result.schemaVersion, out reason)) return false;
            if (!ContainerSnapshot.TryRead(map["bag"], "loadout bag", out result.bag, out bool bagMigrated, out reason)) return false;
            if (!ContainerSnapshot.TryRead(map["equipment"], "loadout equipment", out result.equipment, out bool gearMigrated, out reason)) return false;
            if (!StrictJson.TryInt(map["weaponSet"], "loadout weaponSet", out result.weaponSet, out reason)) return false;
            if (!StrictJson.TryArray(map["belt"], "loadout belt", BeltSlotCount, out List<JsonNode> beltNodes, out reason)) return false;
            result.belt = new string[beltNodes.Count];
            for (int i = 0; i < beltNodes.Count; i++)
            {
                if (!StrictJson.TryString(beltNodes[i], $"loadout belt key {i + 1}", out result.belt[i], out reason)) return false;
            }
            if (!TryCheckWeaponSetAndBelt(result.weaponSet, result.belt, out reason)) return false;
            if (!StrictJson.TryString(map["checksum"], "loadout checksum", out result.checksum, out reason)) return false;

            if (!migrated && (bagMigrated || gearMigrated))
            {
                reason = "loadout snapshot is current but one of its containers is from an older schema version: the wrapper and its containers share one version";
                return false;
            }

            if (migrated)
            {
                result.Seal(); // the original loadout's integrity was verified before migration
            }
            else if (!string.Equals(result.ToJson(), json, StringComparison.Ordinal))
            {
                reason = "loadout snapshot is not in canonical form (its re-serialization differs from the text): " +
                         "whitespace, escapes, member order, number spelling or -0 are not accepted";
                return false;
            }

            snapshot = result;
            return true;
        }

        /// <summary>
        /// D3c: the shape of the version 4 members, with no catalog needed: weaponSet is 0 or 1; the belt has exactly one text per
        /// key, each "" or "i:" + a non-empty item id or "u:" + 32 lowercase hex digits. Whether an item id exists is the restore's job.
        /// </summary>
        public static bool TryCheckWeaponSetAndBelt(int weaponSet, string[] belt, out string reason)
        {
            if (weaponSet < 0 || weaponSet >= EquipmentSlots.WeaponSetCount)
            {
                reason = $"loadout weaponSet {weaponSet} is not a weapon set (0 or 1)";
                return false;
            }

            if (belt == null || belt.Length != BeltSlotCount)
            {
                reason = $"loadout belt must hold exactly {BeltSlotCount} keys (it holds {(belt == null ? 0 : belt.Length)})";
                return false;
            }

            for (int i = 0; i < belt.Length; i++)
            {
                if (!TryReadBeltKey(belt[i], out _, out _, out string why))
                {
                    reason = $"loadout belt key {i + 1}: {why}";
                    return false;
                }
            }

            reason = null;
            return true;
        }

        public static bool TryReadBeltKey(string text, out string itemId, out Guid uid, out string reason)
        {
            uid = Guid.Empty;
            itemId = null;
            if (text == null)
            {
                reason = "a belt key may not be null";
                return false;
            }

            if (text.Length == 0)
            {
                reason = null;
                return true;
            }

            if (text.StartsWith("u:", StringComparison.Ordinal))
            {
                string hex = text.Substring(2);
                bool shape = hex.Length == 32;
                for (int i = 0; shape && i < hex.Length; i++)
                {
                    char c = hex[i];
                    shape = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                }

                if (!shape || !Guid.TryParseExact(hex, "N", out Guid parsed) || parsed == Guid.Empty)
                {
                    reason = $"'{text}' is not 'u:' and 32 lowercase hex digits";
                    return false;
                }

                uid = parsed;
                reason = null;
                return true;
            }

            if (text.StartsWith("i:", StringComparison.Ordinal) && text.Length > 2)
            {
                itemId = text.Substring(2);
                reason = null;
                return true;
            }

            reason = $"'{text}' is neither empty, 'i:' + an item id, nor 'u:' + a uid";
            return false;
        }
    }
}
