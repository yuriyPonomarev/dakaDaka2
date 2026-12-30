#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Emberdelve.Components;
using Emberdelve.Feedback;
using Emberdelve.Net;
using Emberdelve.Net.Rules;
using Unity.Core;
using Unity.Entities;
using Unity.NetCode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    // Never enter Play in the working Editor. Use the actual local bootstrap and presentation group.
    [InitializeOnLoad]
    public static class EmberdelveEcsCuesGate
    {
        private const string Pending = "Emberdelve.EcsCues.Pending";
        private const string Fight = "Assets/Emberdelve/Editor/EcsCueFight.csv";
        private static int _checks;
        private static WorldAudio _audio;
        private static int _listenerFrame;

        static EmberdelveEcsCuesGate()
        {
            if (Application.isBatchMode && SessionState.GetBool(Pending, false))
                EditorApplication.update += Poll;
        }

        public static void Run()
        {
            EcsProbeGates.RequireBatch();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Pending, true);
            EditorApplication.update += Poll;
            try { EditorApplication.EnterPlaymode(); }
            catch { Clear(); throw; }
        }

        private static void Clear()
        {
            SessionState.EraseBool(Pending);
            EditorApplication.update -= Poll;
        }

        private static void Check(bool ok, string detail)
        {
            _checks++;
            if (!ok) throw new InvalidDataException(detail);
        }

        private static void Poll()
        {
            if (!EditorApplication.isPlaying || !Application.isPlaying || World.DefaultGameObjectInjectionWorld == null) return;
            // Editor update can run while the first scene is still activating. Let the listener
            // complete its first player loop before binding and driving the recorded timeline.
            if (!_audio)
            {
                var root = new GameObject("Cue listener") { tag = "MainCamera" };
                root.AddComponent<Camera>();
                root.AddComponent<AudioListener>();
                _audio = root.AddComponent<WorldAudio>();
                _listenerFrame = Time.frameCount;
                return;
            }
            if (Time.frameCount == _listenerFrame) return;
            Clear();
            _checks = 0;
            try
            {
                var world = World.DefaultGameObjectInjectionWorld;
                var manager = world.EntityManager;
                var anchor = world.GetExistingSystem<BeginPresentationEntityCommandBufferSystem>();
                Check(manager.HasComponent<CueInbox>(anchor), "Local inbox is absent.");
                var owner = manager.GetComponentData<CueInbox>(anchor).Owner;
                using var fresh = manager.CreateEntityQuery(ComponentType.ReadOnly<FreshCue>());
                Check(fresh.CalculateEntityCount() == 1, "Expected exactly one output.");
                Replay(world, owner, fresh.GetSingletonEntity());
                Window(world, owner, fresh.GetSingletonEntity());
                EcsProbeGates.Report("EcsCues", true, _checks);
            }
            catch (Exception ex)
            {
                Debug.LogError("[EcsCues] " + ex);
                EcsProbeGates.Report("EcsCues", false, _checks);
            }
        }

        private static void Replay(World world, Entity owner, Entity output)
        {
            var audio = _audio;
            var root = audio.gameObject;
            WorldAudio.BindListener(root.transform);
            Check(WorldAudio.CanHear(Vector3.forward) && Time.timeScale > 0f,
                $"Listener unavailable, active={audio.isActiveAndEnabled} timeScale={Time.timeScale}");
            Check(GameSoundBank.Get(WorldSound.ArrowImpact, 0) != null, "ArrowImpact clip unavailable");
            Check(world.GetExistingSystemManaged<Emberdelve.Audio.CombatAudioSystem>() != null &&
                world.GetExistingSystemManaged<Emberdelve.Audio.AudioPlaySystem>() != null,
                "Combat audio systems missing from local world");
            var voices = new List<WorldSound>();
            // PushTime advances the ECS world only. Retire a voice at its recorded end,
            // preserving overlap and the production pool limit inside the compressed replay.
            double seconds = 0;
            var ends = new Dictionary<AudioSource, double>();
            void AdvanceAudio(double stamp)
            {
                seconds = stamp;
                foreach (var voice in ends)
                    if (voice.Value <= seconds && voice.Key.isPlaying) voice.Key.Stop();
            }
            audio.VoiceStarted += (sound, source) =>
            {
                var clip = source.clip;
                Check(clip && clip.name.StartsWith(sound + "_", StringComparison.Ordinal), "Wrong clip for " + sound);
                ends[source] = seconds + clip.length / source.pitch;
                voices.Add(sound);
            };
            var expected = new List<CueKind>();
            var totals = new Dictionary<CueKind, int>();
            var manager = world.EntityManager;
            var recorded = File.ReadAllLines(Fight).Skip(1).Select(line => line.Split(',')).ToArray();
            Check(recorded.Length == 62, "Missing fight data");
            // The recording predates ghosts. Translate measured impacts to ECS cues
            // using the source and damage fields, independently of the expected columns.
            var blood = new BloodHitWindow();
            var sounds = new SoundEventWindow();
            void Contact(ulong sequence, bool parried)
            {
                if (sounds.Accept(sequence))
                    FeedbackDirector.PlayGuardContact(Vector3.forward, parried, source: 100);
            }
            int peak = 0;
            foreach (var frame in recorded.GroupBy(row => row[1]))
            {
                AdvanceAudio(double.Parse(frame.First()[0], CultureInfo.InvariantCulture));
                world.PushTime(new TimeData(seconds, 1f / 90f));
                try
                {
                    expected.Clear();
                    foreach (var row in frame)
                    {
                        ulong sequence = ulong.Parse(row[3]);
                        int attacker = int.Parse(row[4]), victim = int.Parse(row[5]);
                        float damage = float.Parse(row[8], CultureInfo.InvariantCulture);
                        bool enemy = bool.Parse(row[13]);
                        if (blood.Accept(sequence, enemy, damage, 0f, 0f, 1f))
                            LocalCues.TryPost(new CueEvent { Type = CueKind.Blood, Source = victim,
                                Strength = 18, Point = Vector3.forward });
                        if (damage > 0 && sounds.Accept(sequence))
                        {
                            LocalCues.Sound(byte.Parse(row[6]) == 0 ? WorldSound.Impact : WorldSound.ArrowImpact,
                                Vector3.forward, source: attacker);
                            if (enemy)
                                LocalCues.Sound(bool.Parse(row[12]) ? WorldSound.EnemyDeath : WorldSound.EnemyHurt,
                                    Vector3.forward, .6f, source: victim);
                            ImpactFlash.Spawn(Vector3.forward, enemy ? new Color(1f, .85f, .45f) :
                                new Color(1f, .4f, .35f), .16f, source: attacker);
                        }
                        if (enemy) expected.Add(CueKind.Blood);
                        expected.Add((CueKind)Enum.Parse(typeof(CueKind), row[14]));
                        if (row[15] != "-") expected.Add((CueKind)Enum.Parse(typeof(CueKind), row[15]));
                        expected.Add(CueKind.ImpactFlash);
                    }

                    voices.Clear();
                    world.GetExistingSystem<CueTrimSystem>().Update(world.Unmanaged);
                    world.GetExistingSystemManaged<PresentationSystemGroup>().Update();
                    var actual = manager.GetBuffer<FreshCue>(output, true);
                    Check(actual.Length == expected.Count, $"Frame {frame.Key}: {actual.Length} vs {expected.Count}");
                    for (int i = 0; i < actual.Length; i++)
                    {
                        var cue = actual[i].Value;
                        Check(cue.Type == expected[i] && cue.Point.z == 1f, $"Frame {frame.Key} event {i} {cue.Type}");
                        totals.TryGetValue(cue.Type, out int count);
                        totals[cue.Type] = count + 1;
                    }
                    Check(voices.SequenceEqual(expected.Where(k => (int)k < 1024).Select(k => (WorldSound)k)),
                        $"Wrong voices on frame {frame.Key}, started={audio.PlayedCount}, " +
                        $"flashes={Object.FindObjectsByType<ImpactFlash>(FindObjectsSortMode.None).Length}: " + string.Join(",", voices));

                    var history = manager.GetBuffer<CueEvent>(owner, true);
                    for (int i = 0; i < history.Length; i++)
                        Check(LocalCues.LocalTick(seconds).TicksSince(history[i].Tick) <= 1000, "Expired history");
                    peak = Math.Max(peak, history.Length);
                }
                finally { world.PopTime(); }
            }
            Check(audio.PlayedCount == 65, "Missing or duplicate mixer starts: " + audio.PlayedCount);
            var flashes = Object.FindObjectsByType<ImpactFlash>(FindObjectsSortMode.None);
            Check(flashes.Length == 62, "Flash count mismatch");
            var quads = flashes.Select(f => f.GetComponent<Renderer>()).ToArray();
            Check(quads.All(q => q && q.HasPropertyBlock() && q.sharedMaterial &&
                q.sharedMaterial == quads[0].sharedMaterial),"Flash material multiplied or tint missing");
            Debug.Log("[EcsCues] fight=62 voices=" + audio.PlayedCount + " peak=" + peak + " " +
                string.Join(" ", totals.Select(pair => pair.Key + "=" + pair.Value)));

            AdvanceAudio(seconds + 2);
            world.PushTime(new TimeData(seconds, 1f / 90f));
            try
            {
                world.GetExistingSystem<CueTrimSystem>().Update(world.Unmanaged);
                Check(manager.GetBuffer<CueEvent>(owner).Length == 0, "Inbox did not drain");
                voices.Clear();
                Contact(900, false);
                Contact(900, false);
                Contact(901, true);
                LocalCues.Sound(WorldSound.ChestOpenSealed, Vector3.forward, source: 200);
                SceneAudio.PlayAttached(WorldSound.Equip, root.transform, Vector3.up);
                Check(voices.Count == 0, "A queued sound also played immediately");
                world.GetExistingSystemManaged<PresentationSystemGroup>().Update();
                Check(Object.FindObjectsByType<ImpactFlash>(FindObjectsSortMode.None).Count(f => f.name == "ParrySpark") == 5,
                    "Missing or duplicate parry sparks");
                Check(voices.SequenceEqual(new[] { WorldSound.Metal, WorldSound.Parry, WorldSound.ChestOpenSealed, WorldSound.Equip }),
                    "Repeated packet, parry, chest or owner sound mismatch: " + string.Join(",", voices));
                world.GetExistingSystemManaged<PresentationSystemGroup>().Update();
                Check(manager.GetBuffer<FreshCue>(output).Length == 0 && voices.Count == 4, "Replay on idle frame");

                // Lobby/preview scenes have no inbox. The same producer must deliver once and immediately.
                var anchor = world.GetExistingSystem<BeginPresentationEntityCommandBufferSystem>();
                var inbox = manager.GetComponentData<CueInbox>(anchor);
                manager.RemoveComponent<CueInbox>(anchor);
                try
                {
                    voices.Clear();
                    SceneAudio.PlayAttached(WorldSound.Equip, root.transform, Vector3.up);
                    SceneAudio.StopAttached(root.transform);
                    Check(voices.SequenceEqual(new[] { WorldSound.Equip }), "Missing or duplicate fallback sound");
                }
                finally
                {
                    manager.AddComponent<CueInbox>(anchor);
                    manager.SetComponentData(anchor, inbox);
                }
            }
            finally { world.PopTime(); }
        }

        private static void Window(World world, Entity owner, Entity output)
        {
            var manager = world.EntityManager;
            var collect = world.GetExistingSystem<CueCollectSystem>();
            world.PushTime(new TimeData(150, .01f));
            try
            {
                var now = new NetworkTick(150000);
                var older = new NetworkTick(149700);
                var cue = new CueEvent { Type = CueKind.Metal, Tick = now, Source = 17 };
                void Add(CueEvent value) => manager.GetBuffer<CueEvent>(owner).Add(value);
                void Expect(int count)
                {
                    collect.Update(world.Unmanaged);
                    int n = manager.GetBuffer<FreshCue>(output).Length;
                    Check(n == count, $"Fresh entries {n}, expected {count}");
                }
                Add(cue); Add(cue); Expect(2); Expect(0);
                Add(cue); Expect(1);
                cue.Tick = older; Add(cue); Expect(1);
                cue.Source++; Add(cue); Expect(1);
                cue.Type = CueKind.Bow; Add(cue); Expect(1);
                cue.Tick = new NetworkTick(149000); Add(cue); Expect(1);
                cue.Tick = new NetworkTick(148999); Add(cue); Expect(0);
                var history = manager.GetBuffer<CueEvent>(owner);
                CueTrimSystem.Trim(history, now, 1000);
                Check(history.Length == 7, "Boundary or unordered trim");
                history.Clear();
                cue.Tick = older; Add(cue); Expect(0); // Full snapshot restored an already played event.
                history = manager.GetBuffer<CueEvent>(owner);
                history.Clear();
                var wrapped = new NetworkTick(2);
                cue.Tick = wrapped; cue.Tick.Subtract(61); history.Add(cue);
                cue.Tick = wrapped; cue.Tick.Subtract(60); history.Add(cue);
                CueTrimSystem.Trim(history, wrapped, 60);
                Check(history.Length == 1 && wrapped.TicksSince(history[0].Tick) == 60, "Tick wrap");
            }
            finally { world.PopTime(); }
        }
    }
}
#endif
