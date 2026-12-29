using System;
using System.Collections.Generic;
using System.Linq;
using Emberdelve.App;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Items;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberdelve.Flow
{
    // Adapter to the existing profile lease and schema. Never stage a loadout supplied by a remote client.
    public sealed class EcsRaidProfile : IRaidProfile
    {
        private readonly OfflineProfile profile;
        private readonly string raid;
        private readonly LoadoutSnapshot entry;
        private readonly OfflineAmmunition ammo;
        private readonly bool lobby;
        private readonly ItemIdentityIssuer issuer = ItemIdentityIssuer.CreateLocalTrusted();
        private LoadoutSnapshot returning;
        private OfflineAmmunition reserves;
        private ulong committed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bind()
        {
            pending = null;
            PlayerView.ReadSceneMode = () => SliceLauncher.SceneMode;
            SliceLauncher.TakeLobbyConnection = ConsumeConnection;
            NetLobbyBridge.Register(StartOnline,null);
            View.SlicePresentation.CreateMonster = AI.EnemyVisualDriver.CreateMonster;
            View.RaidGateViewSystem.AttachBoundary = target => target.AddComponent<RoyaleZoneBoundary>().Apply;
            View.RoomViewSystem.LoadModules = (resource,ready) =>
            {
                var catalog = ready as Level.DungeonModuleCatalog;
                if (!catalog) catalog = Resources.Load<Level.DungeonModuleCatalog>(resource);
                return catalog ? Array.ConvertAll(catalog.Modules, room => room.gameObject) : null;
            };
            View.ChestViewSystem.PickupPrefab = key =>
            {
                var catalog = ItemVisualCatalog.Load();
                return catalog && catalog.TryGet(key,out var definition) ? definition.worldPrefab : null;
            };
            SliceLauncher.OpenProfile = launcher =>
            {
                if (!OfflineProfileSession.HasRaid || OfflineProfileSession.Current == null) return null;
                launcher.LobbyClosed += error =>
                {
                    if (!string.IsNullOrEmpty(error)) NetLobbyBridge.Report(NetLobbyPhase.Failed,error);
                };
                var profile = OfflineProfileSession.Current;
                launcher.LocalKit = profile.ClassId == "archer" ? SliceLoadout.Archer : SliceLoadout.Warrior;
                launcher.LocalSkills = SelectedSkills(launcher);
                launcher.LootSeed = launcher.FloorSeedValue = unchecked((int)RunContext.ResolveRaidSeed(out _));
                return new EcsRaidProfile(profile,OfflineProfileSession.Departing,OfflineProfileSession.DepartingAmmo,true);
            };
        }

        // One scene transition owns one connection. An online run never opens the
        // local profile or sends its inventory to a remote server.
        private static Action<SliceLauncher> pending;

        private static uint SelectedSkills(SliceLauncher game)
        {
            // Isolated automated players do not read the user's local preferences.
            if (Application.isBatchMode) return 0;
            var hero = game.LocalKit == SliceLoadout.Archer ? game.ArcherClass : game.WarriorClass;
            return Skills.SkillLoadoutStore.RaidKit(hero as CharacterClassData);
        }

        private static string StartOnline(bool host, string address, int port, string classId, string slot)
        {
            if (pending != null || OfflineProfileSession.HasRaid || NetLobbyBridge.HasNetworkSession)
                return "another raid is active";
            if (port < 1 || port > ushort.MaxValue || !Net.Rules.NetEndpoint.TryParse(address,out var ip,out _,out _)
                || ip != address || (!host && ip == "0.0.0.0")) return "invalid raid endpoint";
            if (classId != "warrior" && classId != "archer") return "choose a supported class";
            pending = game =>
            {
                game.Mode = host ? LaunchMode.Host : LaunchMode.Client;
                game.HostAddress = host ? "127.0.0.1" : ip;
                game.ListenExternal = host && ip == "0.0.0.0";
                game.Port = (ushort)port;
                game.Players = 1;
                game.LocalKit = classId == "archer" ? SliceLoadout.Archer : SliceLoadout.Warrior;
                game.LocalSkills = SelectedSkills(game);
                if (host) game.LootSeed = game.FloorSeedValue = unchecked((int)RunContext.ResolveRaidSeed(out _));
                game.ReturnToLobby = true;
                game.LobbyConnected = () => NetLobbyBridge.Report(NetLobbyPhase.Connected,host ? "hosting" : "connected");
                game.LobbyClosed = error => NetLobbyBridge.Report(string.IsNullOrEmpty(error) ?
                    NetLobbyPhase.Left : NetLobbyPhase.Failed,error ?? "raid ended");
            };
            try { SceneManager.LoadScene(SliceLauncher.SceneName); }
            catch { pending = null; throw; }
            return "";
        }

        private static bool ConsumeConnection(SliceLauncher game)
        {
            var start = pending;
            pending = null;
            if (start == null) return false;
            start(game);
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void NetworkEntry()
        {
            var args = Environment.GetCommandLineArgs();
            if (SceneManager.GetActiveScene().name != SliceLauncher.SceneName &&
                args.Any(a => a == "-ember-ecs-server" || a == "-ember-ecs-client" || a == "-ember-ecs-host"))
                SceneManager.LoadScene(SliceLauncher.SceneName);
        }

        public EcsRaidProfile(OfflineProfile current, LoadoutSnapshot loadout, OfflineAmmunition ammunition, bool fromLobby = false)
        {
            profile = current;
            raid = current.ActiveRaid;
            entry = loadout;
            ammo = ammunition;
            lobby = fromLobby;
        }

        public bool Stage(EntityManager server, Entity connection, int preset, out string error)
        {
            error = "No active offline lease";
            if (string.IsNullOrEmpty(raid) || profile.ActiveRaid != raid || entry == null || ammo == null) return false;
            if (!EcsLoadoutSnapshot.TryStage(server,connection,preset,entry.ToJson(),profile.Catalog,null,out error,ammo)) return false;
            var kit = server.GetComponentData<EntryLoadout>(connection);
            kit.PreparedAmmo = true;
            foreach (var weapon in profile.AmmoWeapons)
            {
                int count = ammo.CarriedCount(weapon.weaponId);
                if (weapon.rangedGuardShape == RangedGuardShape.Crossbow) kit.CrossbowReserve = count;
                else kit.BowReserve = count;
            }
            foreach (var row in entry.equipment.entries)
            {
                if (row.slot != EquipmentSlots.MainHandOf(kit.Set).ToString()) continue;
                if (!profile.Catalog.TryResolveItem(row.item.itemId,out var definition,out error)) return false;
                var weapon = definition.grantedWeapon;
                if (!weapon || !weapon.IsRanged) continue;
                kit.Loaded = ammo.LoadedCount(row.item.uid);
                kit.Reserve = ammo.CarriedCount(weapon.weaponId);
            }
            server.SetComponentData(connection,kit);
            return true;
        }

        public void Abort(bool admitted)
        {
            if (committed != 0 || profile.ActiveRaid != raid) return;
            if (lobby)
            {
                if (admitted) OfflineProfileSession.Settle(raid,null,new OfflineAmmunition(),out _);
                else OfflineProfileSession.CancelDeparture(out _);
            }
            else profile.FinishRaid(raid,admitted ? null : entry,admitted ? new OfflineAmmunition() : ammo,out _,!admitted);
        }

        public bool Finish(EntityManager server, Entity connection, RunResultData result, out string error)
        {
            error = "Unknown raid result";
            if (result.Number == 0) return false;
            if (committed != 0) return committed == result.Number;
            if (profile.ActiveRaid != raid || !server.WorldUnmanaged.IsServer() ||
                !server.HasComponent<ResultSent>(connection)) return false;
            var snapshot = server.GetComponentData<ResultSent>(connection);
            if (snapshot.Result.Number != result.Number || snapshot.Result.Player != result.Player) return false;
            result = snapshot.Result;
            bool extracted = result.Outcome == RaidPhase.Extracted;
            if (reserves == null)
            {
                if (extracted)
                {
                    if (!Restore(server,connection,snapshot,out var cargo,out var ammoOut,out error)) return false;
                    returning = cargo;
                    reserves = ammoOut;
                }
                else reserves = new OfflineAmmunition();
            }
            bool saved = lobby ? OfflineProfileSession.Settle(raid,returning,reserves,out error)
                : profile.FinishRaid(raid,returning,reserves,out error);
            if (!saved) return false;
            committed = result.Number;
            if (lobby)
            {
                float value = 0;
                if (extracted)
                    foreach (var row in returning.bag.entries)
                        if (profile.Catalog.TryResolveItem(row.item.itemId,out var item,out _))
                            value += item.value*row.item.quantity;
                RunContext.CompleteRun(new RunResult(extracted ? RunState.Extracted : RunState.Dead,
                    RunContext.SelectedClass.displayName,value,result.Units,0,result.ElapsedTicks/(float)SliceRoom.Hz,result.Player));
            }
            return true;
        }

        private bool Restore(EntityManager em, Entity connection, ResultSent result,
            out LoadoutSnapshot kit, out OfflineAmmunition returned, out string error)
        {
            kit = OfflineProfile.EmptyLoadout();
            returned = new OfflineAmmunition();
            foreach (var weapon in profile.AmmoWeapons)
                returned.SetReserve(weapon.weaponId, weapon.rangedGuardShape == RangedGuardShape.Crossbow ? result.CrossbowReserve : result.BowReserve, false);
            error = null;
            var bag = new List<ContainerEntry>();
            var gear = new List<ContainerEntry>();
            var properties = em.GetBuffer<ExtractedStat>(connection,true);
            using var query = em.CreateEntityQuery(typeof(ItemRecipes));
            var recipes = query.GetSingleton<ItemRecipes>();
            foreach (var row in em.GetBuffer<ExtractedStack>(connection,true))
            {
                var stack = row.Value;
                string key = recipes.Book.Value.Lookup(stack.Item).Key.ToString();
                if (!profile.Catalog.TryResolveItem(key,out var definition,out error)) return false;
                var snapshot = new ItemSnapshot { uid = "", itemId = key, quantity = stack.Count, affixes = Array.Empty<AffixSnapshot>() };
                if (definition.IsEquippable)
                {
                    if (stack.ProfileHigh != 0 || stack.ProfileLow != 0)
                        snapshot.uid = stack.ProfileHigh.ToString("x16")+stack.ProfileLow.ToString("x16");
                    else
                    {
                        if (!issuer.TryMintUid(out var uid,out error)) return false;
                        snapshot.uid = ItemIdentityRules.CanonicalUid(uid);
                    }
                    snapshot.rarity = stack.Rarity;
                    var affixes = new List<AffixSnapshot>();
                    foreach (var property in properties)
                    {
                        var p = property.Value;
                        if (p.Uid != stack.Uid) continue;
                        var source = profile.Catalog.Affixes.SingleOrDefault(a => a && Key(a.id) == p.Property && (int)a.statKey == p.Stat);
                        if (!source) { error = "Unknown extracted modifier"; return false; }
                        affixes.Add(new AffixSnapshot(source.id,AffixStatKeys.Key(source.statKey),p.Value));
                    }
                    snapshot.affixes = affixes.ToArray();
                }
                if (definition.grantedWeapon && definition.grantedWeapon.IsRanged)
                    returned.SetLoaded(snapshot.uid, definition.grantedWeapon.weaponId, stack.Magazine);
                if (stack.X == -1)
                {
                    var slot = (EquipmentSlot)stack.Y;
                    if (slot == EquipmentSlot.AltWeapon && result.WeaponSet == 1) kit.weaponSet = 1;
                    gear.Add(new ContainerEntry { slot = slot.ToString(), item = snapshot });
                }
                else
                {
                    bag.Add(new ContainerEntry { x = stack.X, y = stack.Y, item = snapshot });
                    if (stack.X >= kit.bag.width) kit.belt[stack.X-kit.bag.width] =
                        string.IsNullOrEmpty(snapshot.uid) ? "i:"+key : "u:"+snapshot.uid;
                }
            }
            kit.bag.entries = bag.ToArray();
            kit.equipment.entries = gear.ToArray();
            kit.Seal();
            return true;
        }

        private static uint Key(string id)
        {
            uint hash = 2166136261;
            foreach (char c in id) hash = unchecked((hash ^ c)*16777619);
            return hash;
        }
    }
}
