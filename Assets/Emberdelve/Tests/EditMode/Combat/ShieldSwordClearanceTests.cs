using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Emberdelve.Data;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    public sealed class ShieldSwordClearanceTests
    {
        [Test]
        public void ArmingCutAndRecoveryKeepBladeOutOfCarriedShield()
        {
            var root = new GameObject("Shield and sword movement test");
            bool backfaces = Physics.queriesHitBackfaces;
            try
            {
                var model = Object.Instantiate(Resources.Load<GameObject>("Emberdelve/PlayerVisuals/WarriorLowPoly"), root.transform);
                var sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_ArmingSword.asset");
                var shield = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberbulwarkShield.asset");
                var pose = root.AddComponent<RemoteWeaponPresentation>();
                pose.BindBody(root.transform, model);
                var frame = new SwingFrame(Vector3.up * 1.68f, Quaternion.identity);
                pose.Present(sword.weaponId, shield.weaponId, "", false, false, 0, default, frame, bot: true);
                pose.PoseNow();

                var weapon = root.transform.Find("RemoteMainHand");
                var steel = weapon.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "default");
                var board = root.transform.Find("RemoteOffHand").GetComponentsInChildren<MeshFilter>().Single(f => f.name == "kite_shield_body");
                var wood = board.gameObject.AddComponent<MeshCollider>();
                wood.sharedMesh = board.sharedMesh;
                Physics.queriesHitBackfaces = true;

                // Only blade edges above the crossguard, transformed with the model actually in the fist.
                var points = steel.sharedMesh.vertices.Select(p => weapon.InverseTransformPoint(steel.transform.TransformPoint(p))).ToArray();
                var triangles = steel.sharedMesh.triangles;
                const float bladeStart = .10f;
                var edges = new HashSet<(int a, int b)>();
                for (int i = 0; i < triangles.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    int a = triangles[i + j], b = triangles[i + (j + 1) % 3];
                    if (Mathf.Max(points[a].y, points[b].y) > bladeStart) edges.Add(a < b ? (a, b) : (b, a));
                }
                var blade = edges.Select(edge =>
                {
                    Vector3 a = points[edge.a], b = points[edge.b];
                    if (a.y < bladeStart) a = Vector3.Lerp(a, b, (bladeStart - a.y) / (b.y - a.y));
                    if (b.y < bladeStart) b = Vector3.Lerp(b, a, (bladeStart - b.y) / (a.y - b.y));
                    return (a, b);
                }).ToArray();
                Assert.That(blade.Length, Is.GreaterThan(0));

                var pattern = sword.swingPatterns[sword.comboSteps[0].patternIndex];
                var timing = sword.ComboTiming(0, pattern);
                const float dt = 1f / 30;
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(restore, Is.Not.Null);
                for (int i = 0; i < Mathf.CeilToInt((timing.Total + .45f) / dt); i++)
                {
                    // In play the behaviour restores the last frame's IK before animation and LateUpdate.
                    restore.Invoke(pose, null);
                    float elapsed = i * dt;
                    bool swing = elapsed < timing.Total;
                    pose.Present(sword.weaponId, shield.weaponId, pattern.patternId, false, swing,
                        elapsed, timing, frame, bot: true);
                    pose.PoseNow(dt);
                    Physics.SyncTransforms();
                    foreach (var edge in blade)
                    {
                        Vector3 a = weapon.TransformPoint(edge.a), b = weapon.TransformPoint(edge.b);
                        Vector3 delta = b - a;
                        if (wood.Raycast(new Ray(a, delta), out _, delta.magnitude))
                            Assert.Fail($"The equipped blade crossed the shield at {elapsed:F3}s, sample {i}.");
                    }
                }
            }
            finally
            {
                Physics.queriesHitBackfaces = backfaces;
                foreach (string name in new[] { "RemoteOffHand", "RemoteMainHand" })
                    if (root.transform.Find(name) is Transform item) Object.DestroyImmediate(item.gameObject);
                Object.DestroyImmediate(root);
            }
        }
    }
}
