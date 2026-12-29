#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using Emberdelve.AI;
using Emberdelve.App;
using Unity.Entities;
using Unity.Transforms;
using ECS = Emberdelve.Components;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Player;
using UnityEngine;

namespace DakaDaka.TestKit
{
    /// <summary>
    /// Combat mode: shows what the combat authority resolved. It only listens: the authority's own report events
    /// (hits, projectile launches and flight ends) and the guard contact event are the source of every number and
    /// marker, the blade trails are the poses of the weapon rigs, and the monster arcs are the same committed
    /// path the authority sweeps (BladeWarning). Nothing here decides or changes an outcome.
    /// </summary>
    public sealed class TestKitCombat
    {
        private struct Popup { public Vector3 position; public string text; public Color colour; public float born; public int size; }
        private struct Marker { public Vector3 position; public string text; public Color colour; public float born; }
        private sealed class Flight { public int serial; public readonly List<Vector3> path = new List<Vector3>(128); public bool ended; public Vector3 end; public float born; public bool hit; }
        private sealed class Trail { public readonly List<Vector3> bases = new List<Vector3>(64), tips = new List<Vector3>(64); public readonly List<bool> active = new List<bool>(64); public float last; }

        public bool Active { get; private set; }
        /// <summary>Damage display only: floating numbers and location labels, without blade trails, monster arcs,
        /// damage zones, projectile paths or hit crosses.</summary>
        public bool NumbersOnly { get; set; }
        public readonly List<string> Log = new List<string>(12);
        public int Hits { get; private set; }
        public float DamageDealt { get; private set; }

        private LocalCombatAuthority authority;
        private bool guardSubscribed;
        private float lookupAt;
        private readonly List<Popup> popups = new List<Popup>(32);
        private readonly List<Marker> markers = new List<Marker>(64);
        private readonly List<Flight> flights = new List<Flight>(16);
        private readonly Dictionary<int, Trail> trails = new Dictionary<int, Trail>();
        private EnemyAgent[] enemies = new EnemyAgent[0];
        private PlayerRig[] players = new PlayerRig[0];
        private static readonly List<int> Expired = new List<int>(8);

        private World ledgerWorld;
        private Entity ledgerRoom;
        private readonly Dictionary<int,Vector3> targets = new();
        private int readIndex;
        private bool addedLedger;
        public bool HasAuthority => authority != null || ledgerWorld?.IsCreated == true;

        private void ReleaseLedger()
        {
            if (addedLedger && ledgerWorld?.IsCreated == true && ledgerWorld.EntityManager.Exists(ledgerRoom))
                ledgerWorld.EntityManager.RemoveComponent<ECS.CombatLedger>(ledgerRoom);
            ledgerWorld = null;
            ledgerRoom = Entity.Null;
            addedLedger = false;
            readIndex = 0;
        }

        private void ReadRaid(SliceLauncher raid)
        {
            var world = raid.Server ?? raid.PresentedClient;
            if (world?.IsCreated != true) return;
            var em = world.EntityManager;
            targets.Clear();
            using var query = em.CreateEntityQuery(typeof(ECS.PlayerIdentity),typeof(LocalTransform),typeof(ECS.Health));
            using var actors = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (var actor in actors)
            {
                var pose = em.GetComponentData<LocalTransform>(actor);
                Vector3 point = pose.Position;
                targets[em.GetComponentData<ECS.PlayerIdentity>(actor).Value] = point + Vector3.up;
                if (NumbersOnly || !raid.Camera || (raid.Camera.transform.position - point).sqrMagnitude > 225 ||
                    em.GetComponentData<ECS.Health>(actor).Value <= 0 || !em.HasBuffer<ECS.HitVolume>(actor)) continue;
                foreach (var shape in em.GetBuffer<ECS.HitVolume>(actor,true))
                    TestKitDraw.Capsule(pose.TransformPoint(shape.A),pose.TransformPoint(shape.B),shape.Radius,ZoneColour(shape.Zone));
            }
            if (world != raid.Server) return;
            if (world != ledgerWorld || !em.Exists(ledgerRoom))
            {
                ReleaseLedger();
                using var rooms = em.CreateEntityQuery(typeof(ECS.SliceRoom));
                if (rooms.CalculateEntityCount() != 1) return;
                ledgerWorld = world;
                ledgerRoom = rooms.GetSingletonEntity();
                addedLedger = !em.HasBuffer<ECS.CombatLedger>(ledgerRoom);
                if (addedLedger) em.AddBuffer<ECS.CombatLedger>(ledgerRoom);
                else readIndex = em.GetBuffer<ECS.CombatLedger>(ledgerRoom,true).Length;
            }
            var ledger = em.GetBuffer<ECS.CombatLedger>(ledgerRoom,!addedLedger);
            if (readIndex > ledger.Length) readIndex = 0;
            for (; readIndex < ledger.Length; ++readIndex)
            {
                var hit = ledger[readIndex];
                if (!hit.Blocked) { Hits++; DamageDealt += hit.Amount; }
                string label = hit.Blocked ? "БЛОК" : hit.Amount.ToString("0.#");
                AddLog($"{hit.Source} → {hit.Target}  {hit.Zone}  {label}");
                if (targets.TryGetValue(hit.Target,out var point))
                    popups.Add(new Popup { position = point, text = label, born = Time.unscaledTime,
                        colour = hit.Blocked ? Color.cyan : Color.white, size = 18 });
            }
            if (addedLedger) { ledger.Clear(); readIndex = 0; }
        }

        public void SetActive(bool on)
        {
            Active = on;
            if (on)
            {
                if (!guardSubscribed) { GameEvents.GuardContact += OnGuard; guardSubscribed = true; }
                lookupAt = 0f;
                return;
            }
            if (guardSubscribed) { GameEvents.GuardContact -= OnGuard; guardSubscribed = false; }
            Unhook();
            ReleaseLedger();
            Clear();
        }

        public string Clear()
        {
            popups.Clear(); markers.Clear(); flights.Clear(); trails.Clear(); Log.Clear();
            Hits = 0; DamageDealt = 0f;
            return "Метки боя очищены";
        }

        /// <summary>Full health for everything alive: the next exchange starts from a clean state.</summary>
        public string HealAll()
        {
            int n = 0;
            var raid = SliceLauncher.Presented;
            if (!NetLobbyBridge.AllowsOfflineTools) return "Лечение доступно только в одиночном режиме";
            if (raid)
            {
                if (!TestKitRaid.TryOwner(raid,out var em,out _)) return "Нет активного рейда";
                using var query = em.CreateEntityQuery(typeof(ECS.Health));
                using var actors = query.ToEntityArray(Unity.Collections.Allocator.Temp);
                foreach (var actor in actors) if (TestKitRaid.Heal(em,actor)) ++n;
                return "Здоровье восстановлено у " + n;
            }
            foreach (HealthComponent h in Object.FindObjectsByType<HealthComponent>(FindObjectsSortMode.None))
                if (!h.IsDead && h.CurrentHealth < h.MaxHealth) { h.SetHealth(h.MaxHealth); n++; }
            return "Здоровье восстановлено: " + n;
        }

        private void Hook(LocalCombatAuthority next)
        {
            Unhook();
            authority = next;
            if (authority == null) return;
            authority.HitResolved += OnHit;
            authority.ProjectileLaunched += OnLaunch;
            authority.FlightEnded += OnFlightEnd;
        }

        private void Unhook()
        {
            if (authority != null)
            {
                authority.HitResolved -= OnHit;
                authority.ProjectileLaunched -= OnLaunch;
                authority.FlightEnded -= OnFlightEnd;
            }
            authority = null;
        }

        private static string NameOf(int combatId)
        {
            if (combatId != 0 && CombatRegistry.TryGet(combatId, out ICombatEntity entity) && entity is Component c && c != null) return c.name;
            return combatId == 0 ? "?" : "#" + combatId;
        }

        private static Vector3 PositionOf(int combatId, Vector3 fallback)
        {
            if (combatId != 0 && CombatRegistry.TryGet(combatId, out ICombatEntity entity) && entity is Component c && c != null) return c.transform.position + Vector3.up * 1.4f;
            return fallback;
        }

        private void AddLog(string line)
        {
            if (Log.Count >= 10) Log.RemoveAt(0);
            Log.Add(Time.time.ToString("0.0") + "  " + line);
        }

        private void OnHit(CombatHitReport r)
        {
            Vector3 p = r.Point.sqrMagnitude > 1e-6f ? r.Point : PositionOf(r.TargetId, Vector3.zero);
            string text;
            Color colour;
            if (r.Parried) { text = "ПАРИРОВАНО"; colour = new Color(0.4f, 0.9f, 1f); }
            else if (r.Blocked) { text = "БЛОК " + r.Amount.ToString("0.#"); colour = new Color(0.75f, 0.78f, 0.82f); }
            else if (r.Location == HitLocation.Head) { text = r.Amount.ToString("0.#") + "!"; colour = new Color(1f, 0.85f, 0.2f); }
            else { text = r.Amount.ToString("0.#"); colour = Color.white; }
            if (r.GuardBroken) text += " ПРОБИТ";
            if (r.Killed) { text += " ✕"; colour = new Color(1f, 0.35f, 0.3f); }
            popups.Add(new Popup { position = p, text = text, colour = colour, born = Time.unscaledTime, size = r.Killed || r.Location == HitLocation.Head ? 22 : 18 });
            markers.Add(new Marker { position = p, text = r.Location + " x" + r.LocationMultiplier.ToString("0.##"), colour = colour, born = Time.unscaledTime });
            if (!r.Parried) { Hits++; DamageDealt += r.Amount; }
            AddLog(NameOf(r.AttackerId) + " → " + NameOf(r.TargetId) + "  " + r.Source + " " + r.WeaponId + "  " + r.Location + "  " + r.Amount.ToString("0.#")
                + " (x" + r.LocationMultiplier.ToString("0.##") + (r.StepMultiplier != 1f ? ", шаг x" + r.StepMultiplier.ToString("0.##") : "")
                + (r.ArmorRating > 0f ? ", броня " + r.ArmorRating.ToString("0") : "") + ")"
                + (r.Parried ? " парировано" : r.Blocked ? " блок -" + (r.BlockReduction * 100f).ToString("0") + "%" : "") + (r.Killed ? " убит" : ""));
        }

        private void OnLaunch(CombatLaunchReport r)
        {
            var f = new Flight { serial = r.Serial, born = Time.unscaledTime };
            Vector3 p = r.Origin, v = r.Direction.normalized * r.Speed;
            const float dt = 1f / 60f;
            float maxTime = r.MaxFlightTime > 0f ? r.MaxFlightTime : 4f, travelled = 0f;
            f.path.Add(p);
            for (float t = 0f; t < maxTime && f.path.Count < 600; t += dt)
            {
                v += Vector3.down * (Mathf.Abs(r.Gravity) * dt);
                Vector3 step = v * dt;
                p += step;
                travelled += step.magnitude;
                f.path.Add(p);
                if (r.Range > 0f && travelled >= r.Range) break;
            }
            flights.Add(f);
            if (flights.Count > 24) flights.RemoveAt(0);
            AddLog(NameOf(r.InstigatorId) + " выстрел " + r.WeaponId + "  " + r.Speed.ToString("0") + " м/с, заряд " + r.Charge.ToString("0.##"));
        }

        private void OnFlightEnd(CombatFlightEnd e)
        {
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                Flight f = flights[i];
                if (f.serial != e.Serial || f.ended) continue;
                f.ended = true; f.end = e.Position; f.hit = e.TargetId != 0;
                // the predicted arc stops where the authority stopped the flight
                int nearest = 0; float best = float.MaxValue;
                for (int k = 0; k < f.path.Count; k++)
                {
                    float d = (f.path[k] - e.Position).sqrMagnitude;
                    if (d < best) { best = d; nearest = k; }
                }
                if (nearest + 1 < f.path.Count) f.path.RemoveRange(nearest + 1, f.path.Count - nearest - 1);
                f.path.Add(e.Position);
                AddLog("полёт окончен: " + (e.TargetId != 0 ? "попал в " + NameOf(e.TargetId) : "мимо") + ", в воздухе " + e.AirTime.ToString("0.00") + " с");
                return;
            }
        }

        private void OnGuard(int playerId, Vector3 point, bool parried)
        {
            markers.Add(new Marker { position = point, text = parried ? "парирование" : "блок", colour = parried ? new Color(0.4f, 0.9f, 1f) : new Color(0.75f, 0.78f, 0.82f), born = Time.unscaledTime });
        }

        private static readonly List<HitShape> ShapeBuffer = new List<HitShape>(24);

        private static Color ZoneColour(HitLocation location)
        {
            switch (location)
            {
                case HitLocation.Head: return new Color(1f, 0.25f, 0.25f, 0.9f);
                case HitLocation.Body: return new Color(1f, 0.85f, 0.2f, 0.8f);
                case HitLocation.Arms: case HitLocation.Hands: return new Color(0.35f, 0.9f, 0.4f, 0.8f);
                default: return new Color(0.35f, 0.65f, 1f, 0.8f);
            }
        }

        public void Tick()
        {
            if (!Active) return;
            float now = Time.unscaledTime;
            var raid = SliceLauncher.Presented;
            if (raid) ReadRaid(raid);
            else TickPreview(now);

            // hit and guard markers, damage numbers
            for (int i = markers.Count - 1; i >= 0; i--)
            {
                Marker m = markers[i];
                float age = now - m.born;
                if (age > 5f) { markers.RemoveAt(i); continue; }
                Color c = m.colour; c.a = Mathf.Clamp01(1.3f - age / 5f);
                if (!NumbersOnly) TestKitDraw.Cross(m.position, 0.08f, c, true);
                if (age < 2.5f) TestKitDraw.Label(m.position + Vector3.down * 0.12f, m.text, c, 11);
            }
            for (int i = popups.Count - 1; i >= 0; i--)
            {
                Popup p = popups[i];
                float age = now - p.born;
                if (age > 1.6f) { popups.RemoveAt(i); continue; }
                Color c = p.colour; c.a = Mathf.Clamp01(1.6f - age);
                TestKitDraw.Label(p.position + Vector3.up * (0.25f + age * 0.7f), p.text, c, p.size);
            }
            if (markers.Count > 60) markers.RemoveRange(0, markers.Count - 60);
        }

        private void TickPreview(float now)
        {
            if (ledgerWorld != null) ReleaseLedger();
            if (now >= lookupAt)
            {
                lookupAt = now + 1f;
                LocalCombatAuthority found = authority != null ? authority : Object.FindFirstObjectByType<LocalCombatAuthority>();
                if (found != authority) Hook(found);
                enemies = Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None);
                players = Object.FindObjectsByType<PlayerRig>(FindObjectsSortMode.None);
            }

            // blade trails of every player rig: the weapon rig's own pose, frame by frame
            if (NumbersOnly) trails.Clear();
            else foreach (PlayerRig r in players)
            {
                if (r == null || r.Loadout == null) continue;
                WeaponVisualRig rigVisual = (WeaponVisualRig)r.Loadout.Visual;
                if (rigVisual == null || !rigVisual.IsSwinging) continue;
                if (!trails.TryGetValue(r.CombatId, out Trail trail)) { trail = new Trail(); trails[r.CombatId] = trail; }
                if (now - trail.last > 0.25f) { trail.bases.Clear(); trail.tips.Clear(); trail.active.Clear(); }
                if (trail.bases.Count < 400) { trail.bases.Add(rigVisual.BladeBase); trail.tips.Add(rigVisual.BladeTip); trail.active.Add(rigVisual.InActivePhase); }
                trail.last = now;
            }
            Expired.Clear();
            foreach (KeyValuePair<int, Trail> kv in trails)
            {
                Trail trail = kv.Value;
                float age = now - trail.last;
                if (age > 2.5f) { Expired.Add(kv.Key); continue; }
                float alpha = Mathf.Clamp01(1f - age / 2.5f);
                for (int k = 0; k < trail.bases.Count; k++)
                {
                    Color c = trail.active[k] ? new Color(1f, 0.35f, 0.15f, alpha) : new Color(1f, 0.85f, 0.3f, alpha * 0.55f);
                    if (k % 2 == 0) TestKitDraw.Line(trail.bases[k], trail.tips[k], c);
                    if (k > 0) TestKitDraw.Line(trail.tips[k - 1], trail.tips[k], c);
                }
            }
            foreach (int id in Expired) trails.Remove(id);

            // monsters: the committed arc of the attack that is winding up or running
            foreach (EnemyAgent e in enemies)
            {
                if (NumbersOnly) break;
                if (e == null || e.IsDead || e.Data == null) continue;
                bool swinging = authority != null && authority.IsSwingInProgress(e.CombatId);
                if (!e.IsWindingUp && !swinging) continue;
                SwingPatternData pattern = e.AttackPattern;
                WeaponData weapon = e.Data.attackWeapon;
                if (pattern == null || weapon == null || !e.TryGetAimPose(out Vector3 eye, out float yaw, out float pitch)) continue;
                BladeWarning warning = BladeWarning.Describe(pattern, weapon, eye, yaw, pitch, null, 16);
                if (!warning.IsValid) continue;
                Color c = swinging ? new Color(1f, 0.2f, 0.75f, 0.95f) : new Color(1f, 0.2f, 0.75f, 0.4f);
                Vector3 previousTip = Vector3.zero;
                for (int s = 0; s < warning.SampleCount; s++)
                {
                    warning.SegmentAt(s, out Vector3 a, out Vector3 b);
                    TestKitDraw.Line(a, b, c);
                    if (s > 0) TestKitDraw.Line(previousTip, b, c);
                    previousTip = b;
                }
            }

            // monster damage zones: the hit shapes the authority sweeps against, as they are this frame
            // (the Oathbroken Knight's follow its bones; other monsters keep the standard humanoid layout)
            Camera view = Camera.main;
            foreach (EnemyAgent e in enemies)
            {
                if (NumbersOnly) break;
                if (e == null || e.IsDead || (view != null && (e.transform.position - view.transform.position).sqrMagnitude > 225f)) continue;
                ShapeBuffer.Clear();
                e.CollectHitShapes(ShapeBuffer);
                foreach (HitShape shape in ShapeBuffer)
                    TestKitDraw.Capsule(shape.A, shape.B, shape.Radius, ZoneColour(shape.Location));
            }

            // projectile flights
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                Flight f = flights[i];
                float age = now - f.born;
                if (age > 8f) { flights.RemoveAt(i); continue; }
                float alpha = Mathf.Clamp01(1.2f - age / 8f);
                Color c = f.ended ? (f.hit ? new Color(0.3f, 1f, 0.4f, alpha) : new Color(0.6f, 0.7f, 1f, alpha)) : new Color(1f, 1f, 1f, alpha * 0.6f);
                if (NumbersOnly) continue;
                for (int k = 1; k < f.path.Count; k++) TestKitDraw.Line(f.path[k - 1], f.path[k], c);
                if (f.ended) TestKitDraw.Cross(f.end, 0.15f, c, true);
            }
        }
    }
}
#endif
