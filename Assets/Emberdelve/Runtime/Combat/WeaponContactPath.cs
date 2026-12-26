using System;
using System.Collections.Generic;
using UnityEngine;
using Emberdelve.Data;

namespace Emberdelve.Combat
{
    // Eye-relative segments from the shared humanoid after the arm and hand solvers.
    // The server never depends on a rendered frame, animator, camera or client input.
    [Serializable]
    public sealed class WeaponContactPath
    {
        public string weapon, pattern;
        public float radius;
        public Vector3[] bases, tips, leftBases, leftTips;
        public bool fixedAim, axeBody;
        public bool Paired => leftTips != null && leftTips.Length > 0;
        [NonSerialized] public float Reach;
        [NonSerialized] public float Forward;
        [NonSerialized] public float MaxTravel;
        public const int PitchCount = 17;
        public const int Level = PitchCount / 2;
        public const float PitchStep = 85f / Level;

        [Serializable]
        public sealed class Library
        {
            public WeaponContactPath[] paths;
        }

        static Dictionary<(string, string), WeaponContactPath> cache;

        public static WeaponContactPath Find(WeaponData weapon, SwingPatternData pattern, bool axeBody = false)
        {
            if (weapon == null || pattern == null) return null;
            if (cache == null)
            {
                cache = new Dictionary<(string, string), WeaponContactPath>();
                var asset = Resources.Load<TextAsset>("Emberdelve/WeaponContactPaths");
                if (asset == null) return null;
                foreach (var path in JsonUtility.FromJson<Library>(asset.text).paths)
                {
                    int stride = path.fixedAim ? path.tips.Length : path.tips.Length / PitchCount;
                    for (int i = 0; i < path.tips.Length; i++)
                    {
                        path.Reach = Mathf.Max(path.Reach, Mathf.Max(path.bases[i].magnitude, path.tips[i].magnitude) + path.radius);
                        if (path.Paired)
                        {
                            path.Reach = Mathf.Max(path.Reach, Mathf.Max(path.leftBases[i].magnitude, path.leftTips[i].magnitude) + path.radius);
                            if (i > 0) path.MaxTravel = Mathf.Max(path.MaxTravel, (stride - 1) * Mathf.Max(
                                Vector3.Distance(path.leftBases[i-1], path.leftBases[i]), Vector3.Distance(path.leftTips[i-1], path.leftTips[i])));
                        }
                        if (path.fixedAim || i / stride == PitchCount / 2)
                            path.Forward = Mathf.Max(path.Forward, path.tips[i].z + path.radius);
                        if (i % stride != 0)
                            path.MaxTravel = Mathf.Max(path.MaxTravel, (stride - 1) * Mathf.Max(
                                Vector3.Distance(path.bases[i-1], path.bases[i]), Vector3.Distance(path.tips[i-1], path.tips[i])));
                    }
                    cache.Add((path.weapon, path.pattern), path);
                }
            }
            cache.TryGetValue((weapon.weaponId, pattern.patternId), out var result);
            return result != null && result.axeBody && !axeBody ? null : result;
        }

        public void Segment(in SwingFrame frame, float u, out Vector3 start, out Vector3 end, bool left = false)
        {
            int stride = fixedAim ? tips.Length : tips.Length / PitchCount;
            float t = Mathf.Clamp01(u) * (stride - 1);
            int i = Mathf.Min(Mathf.FloorToInt(t), stride - 2);
            if (fixedAim)
            {
                var grip = left ? leftBases : bases;
                var tip = left ? leftTips : tips;
                start = frame.Eye + frame.Rotation * Vector3.LerpUnclamped(grip[i], grip[i + 1], t - i);
                end = frame.Eye + frame.Rotation * Vector3.LerpUnclamped(tip[i], tip[i + 1], t - i);
                return;
            }
            float pitch = -Mathf.Asin(Mathf.Clamp((frame.Rotation * Vector3.forward).y, -1f, 1f)) * Mathf.Rad2Deg;
            float p = Mathf.Clamp(pitch / PitchStep + Level, 0, PitchCount - 1);
            int k = Mathf.Min(Mathf.FloorToInt(p), PitchCount - 2);
            int a = i + k * stride, b = a + stride;
            Vector3 Sample(Vector3[] points) => Vector3.LerpUnclamped(
                Vector3.LerpUnclamped(points[a], points[a + 1], t - i),
                Vector3.LerpUnclamped(points[b], points[b + 1], t - i), p - k);
            start = frame.Eye + frame.Rotation * Sample(bases);
            end = frame.Eye + frame.Rotation * Sample(tips);
        }
    }
}
