#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Globalization;
using Emberdelve.App;
using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using ConnectionState = Emberdelve.Components.ConnectionState;

namespace Emberdelve.Review
{
    // Development-only observer. Only the server can see all connections.
    // The local client records the owner projection, never someone else's bag.
    internal sealed class PackagedRaidReview : MonoBehaviour
    {
        private SliceLauncher game;
        private string role, last;
        private float deadline, due;
        private bool admitted;
        private ulong receipt;

        private static readonly string[] Mirrors =
        {
            @"C:\Users\yrapa\OneDrive\Desktop\Unity_DakaDaka\DakaDaka_ci",
            @"D:\DakaDaka_mirrors\ci2", @"D:\DakaDaka_mirrors\ci3", @"D:\DakaDaka_mirrors\review"
        };

        internal static string Arg(string[] args, string name)
        {
            int index = Array.LastIndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index+1] : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Arm()
        {
            string[] args = Environment.GetCommandLineArgs();
            bool observer = args.Contains("-ember-packaged-raid-observer");
            var user = Arg(args,"-ember-packaged-raid-review");
            if (!observer && user == null) return;
            string endpoint = Arg(args,observer ? "-ember-ecs-server" : "-ember-lobby-autojoin");
            if (observer == (user != null) || (!observer && user != "a" && user != "b") ||
                endpoint == null || !endpoint.StartsWith("127.0.0.1:", StringComparison.Ordinal) ||
                !ushort.TryParse(endpoint.Substring(10), NumberStyles.None, CultureInfo.InvariantCulture, out ushort port) || port == 0 ||
                args.Contains("-ember-ecs-host") || args.Contains("-ember-ecs-client") ||
                args.Contains("-ember-packaged-host-review") || args.Contains("-ember-lobby-autojoin") == observer ||
                args.Contains("-ember-ecs-server") != observer)
            {
                Debug.LogError("[PackagedRaidReview] Expected an isolated loopback server or lobby client");
                return;
            }
            try
            {
                string name = observer ? "server" : user;
                string profile = ClaimFreshProfile(Arg(args,"--ember-profile-dir"), name);
                var owner = new GameObject("PackagedRaidReview");
                DontDestroyOnLoad(owner);
                Attach(owner,name);
                if (!observer && !Application.isBatchMode && args.Contains("-ember-packaged-frames")) PackagedRaidFrames.Attach(owner,profile);
            }
            catch (Exception e) { Debug.LogError("[PackagedRaidReview] " + e.Message); }
        }

        internal static void Attach(GameObject owner, string name)
        {
            var review = owner.AddComponent<PackagedRaidReview>();
            review.role = name;
            review.deadline = Time.unscaledTime + 120f;
        }

        private void Update()
        {
            if (!game)
            {
                if (Time.unscaledTime < due) return;
                due = Time.unscaledTime + .25f;
                game = FindFirstObjectByType<SliceLauncher>();
                if (!game)
                {
                    if (Time.unscaledTime >= deadline && !admitted)
                    {
                        Debug.LogError("[PackagedRaidReview] session unavailable");
                        enabled = false;
                    }
                    return;
                }
                admitted = false;
                last = null;
                receipt = 0;
                deadline = Time.unscaledTime + 120f;
            }
            if (!game.Running)
            {
                if (!admitted && Time.unscaledTime >= deadline)
                {
                    Debug.LogError("[PackagedRaidReview] world startup timed out");
                    enabled = false;
                }
                return;
            }
            if (game.Result.Number != 0 && game.Result.Number != receipt)
            {
                receipt = game.Result.Number;
                Log($"receipt={receipt} player={game.Result.Player} outcome={game.Result.Outcome} floor={game.Result.Floor} stacks={game.Result.Stacks} units={game.Result.Units}");
            }
            if (Time.unscaledTime < due) return;
            due = Time.unscaledTime + .25f;
            string status = "";
            if (game.Server?.IsCreated == true)
            {
                var em = game.Server.EntityManager;
                using var peers = em.CreateEntityQuery(typeof(ConnectionState),typeof(NetworkStreamInGame));
                using var bags = em.CreateEntityQuery(typeof(ContainerInfo),typeof(InventoryItem));
                using var sent = em.CreateEntityQuery(typeof(ResultSent));
                using var accepted = em.CreateEntityQuery(typeof(ResultAccepted));
                int count = peers.CalculateEntityCount();
                admitted |= count > 0;
                status = $"members={count} containers={bags.CalculateEntityCount()} results={sent.CalculateEntityCount()} acknowledged={accepted.CalculateEntityCount()}";
            }
            var client = game.PresentedClient;
            if (client != null)
            {
                var em = client.EntityManager;
                using var local = em.CreateEntityQuery(typeof(GhostOwnerIsLocal),typeof(RaidSnapshot),typeof(InventoryVersion));
                if (local.TryGetSingleton<RaidSnapshot>(out var raid))
                {
                    admitted = true;
                    Entity actor = local.GetSingletonEntity();
                    using var clock = em.CreateEntityQuery(typeof(NetworkTime));
                    int seconds = clock.TryGetSingleton<NetworkTime>(out var now) ? raid.SecondsLeft(now.ServerTick) : -1;
                    status += $" floor={raid.Floor} phase={raid.Phase} seconds={seconds} alive={raid.Alive} bag={local.GetSingleton<InventoryVersion>().Value}";
                    if (em.HasComponent<ContainerAccess>(actor))
                    {
                        var seen = em.GetComponentData<ContainerAccess>(actor);
                        if (seen.Number != 0) status += $" opened={seen.Kind} number={seen.Number} revision={seen.Version}";
                    }
                }
            }
            if (status.Length > 0 && status != last) { last = status; Log(status); }
            if (!admitted && Time.unscaledTime >= deadline)
            {
                Debug.LogError("[PackagedRaidReview] admission timed out");
                enabled = false;
            }
        }

        private void Log(string value) => Debug.Log($"[PackagedRaidReview][{role}] {value}");

        internal static string ClaimFreshProfile(string profile, string role, bool fromLobby = false)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer)
                throw new IOException("the packaged review is scoped to the Windows mirrors");
            if (string.IsNullOrEmpty(profile) || !Path.IsPathRooted(profile) || profile.Length < 4 || profile[1] != ':' ||
                (profile[2] != '\\' && profile[2] != '/'))
                throw new IOException("an absolute --ember-profile-dir is required");
            if (fromLobby) role = "host-" + role;
            string full = Path.GetFullPath(profile).TrimEnd('\\', '/');
            string run = Path.GetDirectoryName(full);
            string acceptance = run != null ? Path.GetDirectoryName(run) : null;
            if (!Mirrors.Any(mirror => string.Equals(acceptance, Path.Combine(mirror, "Logs", "acceptance"), StringComparison.OrdinalIgnoreCase)) ||
                Path.GetFileName(full) != "profile-" + role || !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(run), @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,80}\z"))
                throw new IOException("profile must be an authorized mirror/Logs/acceptance/<run>/profile-" + role);
            for (string part = full; !string.IsNullOrEmpty(part); part = Path.GetDirectoryName(part))
                if (Directory.Exists(part) && (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("profile path contains a reparse point");
            Directory.CreateDirectory(full);
            if (Directory.EnumerateFileSystemEntries(full).Any()) throw new IOException("profile is not fresh");
            using (var claim = new FileStream(Path.Combine(full, fromLobby ? ".packaged-host-review" : ".packaged-raid-review"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(claim)) writer.WriteLine(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            return full;
        }
    }
}
#endif
