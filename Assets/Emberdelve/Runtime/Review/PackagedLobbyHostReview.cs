#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Globalization;
using System.Linq;
using Emberdelve.App;
using Emberdelve.Core;
using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Emberdelve.Review.PackagedRaidReview;

namespace Emberdelve.Review
{
    // Two independent players use the public lobby handoff and a fresh profile.
    // The caller starts role a first, then b. A retry is issued only back in the lobby.
    internal sealed class PackagedLobbyHostReview : MonoBehaviour
    {
        private const string Flag = "-ember-packaged-host-review", PortFlag = "-ember-packaged-host-port";
        private const string Retry = "-ember-packaged-duo-retry";
        private ushort port;
        private bool host, launched, entered, takeLoot, rendezvous;
        private bool met, collected, armed, driving;
        private int before, stepSlot;
        private uint target;
        private float tryUntil, togetherSince;
        private World controlled;
        private SliceControl saved;
        private int remaining;
        private float due, deadline;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Arm()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (!args.Contains(Flag)) return;
            try
            {
                string role = Arg(args,Flag);
                if ((role != "a" && role != "b") ||
                    !ushort.TryParse(Arg(args,PortFlag), NumberStyles.None, CultureInfo.InvariantCulture, out ushort value) || value < 49152 ||
                    args.Any(a => a.TrimStart('-').StartsWith("ember",StringComparison.OrdinalIgnoreCase) && a.StartsWith("-") &&
                        (a != "-ember-packaged-host-loot" || role != "a") && a != Flag && a != PortFlag && a != Retry && a != "--ember-profile-dir" && a != "-ember-packaged-rendezvous"))
                    throw new ArgumentException("Expected role a/b, isolated profile and IPv4 loopback port >= 49152");
                string profile = ClaimFreshProfile(Arg(args,"--ember-profile-dir"),role,true);
                var owner = new GameObject("PackagedLobbyHostReview");
                DontDestroyOnLoad(owner);
                var driver = owner.AddComponent<PackagedLobbyHostReview>();
                driver.port = value;
                driver.host = role == "a";
                driver.takeLoot = driver.host && args.Contains("-ember-packaged-host-loot");
                driver.rendezvous = args.Contains("-ember-packaged-rendezvous");
                driver.remaining = args.Contains(Retry) ? 2 : 1;
                driver.due = Time.unscaledTime + (driver.host ? 1f : 4f);
                driver.deadline = driver.due + 120f;
                Attach(owner,role);
                if (!Application.isBatchMode) PackagedRaidFrames.Attach(owner,profile);
            }
            catch (Exception e) { Debug.LogError("[PackagedLobbyHostReview] " + e.Message); }
        }

        private void Update()
        {
            if (Time.unscaledTime < due) return;
            bool lobby = SceneManager.GetActiveScene().name == "Lobby";
            if (!entered && Time.unscaledTime > deadline)
            {
                enabled = false;
                Debug.LogError("[PackagedLobbyHostReview] lobby handoff timed out");
                return;
            }
            if (launched && !lobby)
            {
                if (!entered)
                {
                    met = !rendezvous;
                    collected = !takeLoot;
                    armed = false;
                    togetherSince = tryUntil = 0;
                    target = 0;
                    deadline = Time.unscaledTime + 120f;
                }
                if (!met || !collected) DriveReview();
                entered = true;
                return;
            }
            if (launched && entered)
            {
                ReleaseControls();
                Debug.Log("[PackagedLobbyHostReview] returned to lobby: " + NetLobbyBridge.Phase);
                if (--remaining == 0 || NetLobbyBridge.Phase == NetLobbyPhase.Failed) { enabled = false; return; }
                launched = entered = false;
                due = Time.unscaledTime + (host ? 1f : 4f);
                deadline = due + 120f;
                return;
            }
            if (!lobby || launched || !NetLobbyBridge.IsAvailable || NetLobbyBridge.ConnectingOrConnected) return;
            launched = NetLobbyBridge.TryStart(host,"127.0.0.1",port,host ? "warrior" : "archer",out var error);
            if (!launched) { enabled = false; Debug.LogError("[PackagedLobbyHostReview] " + error); }
        }

        private void OnDisable() => ReleaseControls();

        private void ReleaseControls()
        {
            if (driving && controlled?.IsCreated == true)
            {
                var hud = controlled.GetExistingSystemManaged<Emberdelve.UI.HudBindSystem>();
                if (hud != null) hud.TakeFirstRevealed = false;
                using var input = controlled.EntityManager.CreateEntityQuery(typeof(SliceControl));
                if (input.TryGetSingleton<SliceControl>(out var state))
                {
                    saved.Aim = state.Next.Aim;
                    input.SetSingleton(saved);
                }
            }
            driving = false;
            controlled = null;
        }

        // Use the ordinary local input stream. The observer never moves a server entity,
        // grants an item, or opens a container for a client.
        private void DriveReview()
        {
            if (Time.unscaledTime >= deadline)
            {
                Debug.LogError("[PackagedLobbyHostReview] timed out waiting for " +
                    (!met ? "a visible partner" : "a confirmed loot transfer"));
                enabled = false;
                return;
            }
            var game = SliceLauncher.Presented;
            if (!game || game.FindLocalActor(out var actor) != 1) return;
            var world = game.PresentedClient;
            var em = world.EntityManager;
            if (!em.HasComponent<RaidSnapshot>(actor) || !em.HasComponent<PartyMember>(actor)) return;
            var status = em.GetComponentData<RaidSnapshot>(actor);
            if (status.Finished || status.Phase != RaidPhase.Running)
            {
                ReleaseControls();
                return;
            }
            if (controlled != world) ReleaseControls();
            using var input = em.CreateEntityQuery(typeof(SliceControl));
            if (!input.TryGetSingleton<SliceControl>(out var controls)) return;
            if (!driving)
            {
                controlled = world;
                saved = controls;
                driving = true;
                stepSlot = em.GetComponentData<PartyMember>(actor).Slot;
                controls.Next = new PlayerCommand { Aim = em.GetComponentData<LookAngles>(actor).Degrees };
                if (stepSlot == 1) controls.Next.Aim.x -= 180;
            }
            controls.Automated = true;
            controls.Next.Interact = false;
            controls.Next.Move = default;
            float3 position = em.GetComponentData<LocalTransform>(actor).Position;
            if (!met)
            {
                using var peers = em.CreateEntityQuery(typeof(PartyMember),typeof(LocalTransform),typeof(GhostOwner),typeof(Health));
                using var list = peers.ToEntityArray(Allocator.Temp);
                bool inFrame = false;
                foreach (var other in list)
                {
                    if (other == actor || em.GetComponentData<GhostOwner>(other).NetworkId <= 0 ||
                        em.GetComponentData<PartyMember>(other).Slot != 1-stepSlot || em.GetComponentData<Health>(other).Value <= 0)
                        continue;
                    float3 at = em.GetComponentData<LocalTransform>(other).Position;
                    float distance = AimAt(ref controls,at-position,2.7f,0);
                    if (game.Camera && distance <= 4 && em.HasComponent<ViewId>(other))
                    {
                        Vector3 screen = game.Camera.WorldToViewportPoint((Vector3)at + Vector3.up);
                        inFrame = screen.z > 0 && screen.x > 0 && screen.x < 1 && screen.y > 0 && screen.y < 1;
                    }
                    break;
                }
                if (!inFrame) togetherSince = 0;
                else if (togetherSince == 0) togetherSince = Time.unscaledTime;
                else if (Time.unscaledTime - togetherSince >= 1.5f)
                {
                    met = true;
                    Debug.Log("[PackagedLobbyHostReview] partner projected inside the local camera");
                }
            }
            else if (!collected && em.HasComponent<ContainerAccess>(actor) && em.HasBuffer<NearbyLoot>(actor))
            {
                var access = em.GetComponentData<ContainerAccess>(actor);
                var hud = world.GetExistingSystemManaged<Emberdelve.UI.HudBindSystem>();
                if (armed)
                {
                    if (hud != null && !hud.TakeFirstRevealed && Units(em,actor) > before)
                    {
                        collected = true;
                        Debug.Log("[PackagedLobbyHostReview] owner bag increased after Take from " + target);
                    }
                }
                else if (access.Number != 0 && access.Number == target && hud != null)
                {
                    controls.BagOpen = true;
                    if (em.HasBuffer<SearchProgress>(actor) && em.GetBuffer<SearchProgress>(actor).Length != 0)
                    {
                        before = Units(em,actor);
                        hud.TakeFirstRevealed = true;
                        armed = true;
                    }
                    else if (Time.unscaledTime >= tryUntil) { controls.BagOpen = false; target = 0; }
                }
                else
                {
                    controls.BagOpen = false;
                    var nearby = em.GetBuffer<NearbyLoot>(actor);
                    float best = float.MaxValue;
                    NearbyLoot choice = default;
                    bool expired = Time.unscaledTime >= tryUntil;
                    foreach (var marker in nearby)
                    {
                        if (marker.Number == 0 || (expired && marker.Number == target)) continue;
                        float distance = math.distancesq(position,marker.Position);
                        if (!expired && marker.Number == target) { choice = marker; break; }
                        if (distance < best) { choice = marker; best = distance; }
                    }
                    if (choice.Number != target)
                    {
                        target = choice.Number;
                        tryUntil = Time.unscaledTime + 9f;
                    }
                    if (target != 0)
                    {
                        float3 delta = choice.Position-position;
                        float pitch = math.degrees(math.atan2(1.55f-delta.y,math.max(.25f,math.length(delta.xz))));
                        controls.Next.Interact = AimAt(ref controls,delta,1.35f,pitch) <= 1.65f;
                    }
                }
            }
            input.SetSingleton(controls);
            if (met && collected) ReleaseControls();
        }

        private float AimAt(ref SliceControl controls, float3 direction, float stop, float pitch)
        {
            float yaw = math.degrees(math.atan2(direction.x,direction.z));
            controls.Next.Aim = new float2(yaw - (stepSlot == 1 ? 180 : 0),pitch);
            float distance = math.length(direction.xz);
            if (distance > stop) controls.Next.Move.y = math.clamp((distance-stop)*2,.25f,1);
            return distance;
        }

        private static int Units(EntityManager em, Entity actor)
        {
            int units = 0;
            foreach (var item in em.GetBuffer<InventoryItem>(actor)) units += item.Count;
            return units;
        }
    }
}
#endif
