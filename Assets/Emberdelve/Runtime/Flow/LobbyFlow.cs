using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Rules;
using Emberdelve.Net.Rules;
using Emberdelve.Skills;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberdelve.Flow
{
    /// <summary>Coordinates the lobby handoff without retaining a profile across class or scene changes.</summary>
    internal sealed class LobbyFlow : ILobbyFlow, ILobbySession
    {
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            var flow = new LobbyFlow();
            LobbyAccess.Bind(flow, flow, hero => ((CharacterClassData)hero).characterVisual,
                id => Interaction.ItemPresentation.Icon(id),
                (GameObject prefab, Components.IArmorSource source, out RenderTexture texture) =>
                    Interaction.ItemPresentation.Portrait(prefab, source, out texture));
        }

        public bool IsAvailable => NetLobbyBridge.IsAvailable;
        public bool HasNetworkSession => NetLobbyBridge.HasNetworkSession;
        public bool ConnectingOrConnected => NetLobbyBridge.ConnectingOrConnected;
        public NetLobbyPhase Phase => NetLobbyBridge.Phase;
        public string Status => NetLobbyBridge.Status;
        public event System.Action Changed
        {
            add => NetLobbyBridge.Changed += value;
            remove => NetLobbyBridge.Changed -= value;
        }

        public bool NavigateResult(bool retry) => NetLobbyBridge.NavigateResult(retry);
        public void Cancel() => NetLobbyBridge.Cancel();
        public void StartPendingRetry() => NetLobbyBridge.StartPendingRetry();

        public void StartSession(bool host, string endpoint, string classId)
        {
            if (NetLobbyBridge.ConnectingOrConnected) return;

            if (!NetLobbyBridge.TryGetRaidScene(out string scene, out string sceneError))
            {
                NetLobbyBridge.Report(NetLobbyPhase.Failed, sceneError);
                GameEvents.RaiseToast(sceneError);
                return;
            }

            if (classId == null)
            {
                NetLobbyBridge.Report(NetLobbyPhase.Failed, "choose a class first");
                return;
            }

            if (!NetEndpoint.TryParse(endpoint, out string address, out int port, out string error))
            {
                NetLobbyBridge.Report(NetLobbyPhase.Failed, "invalid address: " + error);
                return;
            }

            Debug.Log("[Emberdelve][Lobby] online " + (host ? "host" : "join") + " map=" + (host ? scene : "server-selected") +
                " address=" + address + " port=" + port + " class=" + classId);
            NetLobbyBridge.TryStart(host, address, port, classId, out _);
        }

        public RoyalePartyMode? Mode => RunContext.SelectedRoyaleMode;
        public RunResult LastResult => RunContext.LastResult;
        public bool HasResult => RunContext.HasResult;
        public void SelectMode(RoyalePartyMode mode) => RunContext.SelectRoyaleMode(mode);
        public void Toast(string message) => GameEvents.RaiseToast(message);
        public void SelectClass(IClassCard character) => RunContext.SelectClass((CharacterClassData)character);

        public void ReadSkills(IClassCard character, out ISkillCard[] active, out ISkillCard[] passive)
        {
            SkillLoadoutStore.Get((CharacterClassData)character, out var a, out var p);
            active = a;
            passive = p;
        }

        public void SaveSkills(IClassCard character, ISkillCard[] active, ISkillCard[] passive) =>
            SkillLoadoutStore.Save((CharacterClassData)character, System.Array.ConvertAll(active, s => (SkillData)s),
                System.Array.ConvertAll(passive, s => (SkillData)s));

        public void ResetSkills(IClassCard character) => SkillLoadoutStore.Reset((CharacterClassData)character);

        public bool TryPrepare(IItemCards catalog, IClassCard character, out IPreparation profile, out string reason)
        {
            profile = null;
            if (character == null) { reason = "Choose a class first"; return false; }
            if (!OfflineProfileSession.Select((ItemCatalog)catalog, (CharacterClassData)character, out reason)) return false;
            profile = OfflineProfileSession.Current;
            return true;
        }

        public bool TryDepart(IClassCard character, out string reason)
        {
            if (character == null) { reason = "Choose a class first"; return false; }
            if (!NetLobbyBridge.AllowsOfflineTools)
            {
                reason = "Cancel the online connection first";
                return false;
            }
            if (!NetLobbyBridge.TryGetRaidScene(out string scene, out reason))
            {
                Debug.LogError("[Emberdelve][Lobby] cannot start raid: " + reason);
                return false;
            }

            SelectClass(SkillLoadoutStore.Apply((CharacterClassData)character));
            SelectMode(Mode ?? RoyalePartyMode.Solo);
            RunContext.ClearNextRaidSeed();
            if (!OfflineProfileSession.DepartEcs(Mode.HasValue, out reason)) return false;

            Debug.Log("[Emberdelve][Lobby] starting Squire Royale offline mode=" + Mode);
            try { SceneManager.LoadScene(scene); }
            catch (System.Exception)
            {
                OfflineProfileSession.CancelDeparture(out _);
                throw;
            }
            return true;
        }
    }
}
