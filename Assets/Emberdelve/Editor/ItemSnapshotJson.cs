#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Emberdelve.Items
{
    /// <summary>Single-item JsonUtility round trips for the editor inspection tools.</summary>
    public static class ItemSnapshotJson
    {
        public static string ToJson(this ItemSnapshot item, bool pretty = false)
        {
            return JsonUtility.ToJson(item, pretty);
        }

        /// <summary>
        /// Parse only. A null/blank string, a parse failure or a parse that produced no object is a refusal
        /// with a reason and a null snapshot; a syntactically valid but semantically broken document still
        /// parses and is left for <see cref="ItemInstance.TryValidateSnapshot"/> to refuse on the facts.
        /// </summary>
        public static bool TryFromJson(string json, out ItemSnapshot snapshot, out string reason)
        {
            snapshot = null;
            reason = null;

            if (string.IsNullOrEmpty(json) || string.IsNullOrWhiteSpace(json))
            {
                reason = "item snapshot json is empty";
                return false;
            }

            try
            {
                snapshot = JsonUtility.FromJson<ItemSnapshot>(json);
            }
            catch (Exception e)
            {
                snapshot = null;
                reason = $"item snapshot json could not be parsed: {e.Message}";
                return false;
            }

            if (snapshot == null)
            {
                reason = "item snapshot json did not produce an item snapshot";
                return false;
            }

            return true;
        }
    }
}
#endif
