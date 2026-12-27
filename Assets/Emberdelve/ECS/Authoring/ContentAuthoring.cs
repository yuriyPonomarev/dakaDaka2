using Emberdelve.Components;
using Unity.Entities;
using UnityEngine;
#if UNITY_EDITOR
using System;
using System.Globalization;
using UnityEditor;
#endif

namespace Emberdelve.Authoring
{
    // Attach to a simulation prefab with its gameplay definition. The catalog uses the same ID.
    public abstract class ContentAuthoring : MonoBehaviour
    {
        public UnityEngine.Object Definition;
    }

#if UNITY_EDITOR
    public static class AssetIdentity
    {
        public static string Key(UnityEngine.Object asset)
        {
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long fileId) ||
                string.IsNullOrEmpty(guid))
                throw new InvalidOperationException("Expected persistent content: " + asset);
            return guid + "/" + fileId.ToString(CultureInfo.InvariantCulture);
        }

        // Stable in the player and on the server. Zero is reserved for null.
        public static uint Number(string key)
        {
            uint result = 2166136261;
            foreach (char c in key) result = unchecked((result ^ c) * 16777619);
            if (result == 0) throw new InvalidOperationException("Reserved content ID for " + key);
            return result;
        }
    }

    [BakeDerivedTypes]
    public sealed class ContentBaker : Baker<ContentAuthoring>
    {
        public override void Bake(ContentAuthoring source)
        {
            if (!source.Definition) throw new InvalidOperationException("Select a content definition on " + source.name);
            DependsOn(source.Definition);
            var entity = GetEntity(TransformUsageFlags.Dynamic);
            AddBuffer<CueEvent>(entity);
            AddComponent(entity, new ContentId
            {
                Value = AssetIdentity.Number(AssetIdentity.Key(source.Definition))
            });
        }
    }
#endif
}
