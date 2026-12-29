using System;
using UnityEngine;

namespace Emberdelve.Items
{
    public static class AmmunitionJson
    {
        public static string ToJson(this OfflineAmmunition ammunition) => JsonUtility.ToJson(ammunition);
        public static bool TryFromJson(string json, out OfflineAmmunition ammunition, out string reason)
        {
            ammunition = null; reason = "Invalid ammunition data";
            if (string.IsNullOrWhiteSpace(json)) return false;
            try
            {
                var parsed = JsonUtility.FromJson<OfflineAmmunition>(json);
                if (parsed == null || !parsed.ValidateRecords(out reason)) return false;
                ammunition = parsed; reason = null; return true;
            }
            catch (ArgumentException) { return false; }
        }
    }
}
