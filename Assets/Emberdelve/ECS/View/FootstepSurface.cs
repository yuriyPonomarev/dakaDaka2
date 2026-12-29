using System;
using Emberdelve.Feedback;
using UnityEngine;

namespace Emberdelve.View
{
    /// <summary>Presentation fallback for existing authored surfaces; no physics material or collider is changed.</summary>
    public static class FootstepSurface
    {
        public static WorldSound Classify(string name) => TryClassify(name, out WorldSound sound) ? sound : WorldSound.Step;

        public static WorldSound FromSupport(Component support)
        {
            var collider = support as Collider;
            if (collider == null) return WorldSound.Step;
            if (collider.sharedMaterial != null && TryClassify(collider.sharedMaterial.name, out WorldSound sound)) return sound;
            var renderer = collider.GetComponent<Renderer>();
            if (renderer == null) renderer = collider.GetComponentInChildren<Renderer>();
            if (renderer != null)
                foreach (Material material in renderer.sharedMaterials)
                    if (material != null && TryClassify(material.name, out sound)) return sound;
            Transform surface = collider.transform;
            for (int depth = 0; surface != null && depth < 3; depth++, surface = surface.parent)
                if (TryClassify(surface.name, out sound)) return sound;
            return WorldSound.Step;
        }

        private static bool TryClassify(string name, out WorldSound sound)
        {
            sound = WorldSound.Step;
            if (string.IsNullOrEmpty(name)) return false;
            // A mossy stone material remains masonry. Unknown surfaces also fall back to stone.
            if (Contains(name, "stone") || Contains(name, "brick") || Contains(name, "marble") || Contains(name, "rock")) return true;
            if (Contains(name, "wood") || Contains(name, "timber") || Contains(name, "plank") || Contains(name, "barrel") || Contains(name, "crate"))
            { sound = WorldSound.StepWood; return true; }
            if (Contains(name, "dirt") || Contains(name, "soil") || Contains(name, "earth") || Contains(name, "mud") ||
                Contains(name, "sand") || Contains(name, "grass") || Contains(name, "gravel"))
            { sound = WorldSound.StepDirt; return true; }
            return false;
        }

        private static bool Contains(string name, string token) => name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
