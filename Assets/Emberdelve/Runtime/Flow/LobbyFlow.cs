using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Rules;
using Emberdelve.Skills;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberdelve.Flow
{
    /// <summary>Coordinates the lobby handoff without retaining a profile across class or scene changes.</summary>
    internal sealed class LobbyFlow : ILobbyFlow
    {
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install() => LobbyAccess.Flow = new LobbyFlow();

        public RoyalePartyMode? Mode => RunContext.SelectedRoyaleMode;
        public RunResult LastResult => RunContext.LastResult;
        public bool HasResult => RunContext.HasResult;
        public void SelectMode(RoyalePartyMode mode) => RunContext.SelectRoyaleMode(mode);
        public void SelectClass(CharacterClassData character) => RunContext.SelectClass(character);

        public void ReadSkills(CharacterClassData character, out SkillData[] active, out SkillData[] passive) =>
            SkillLoadoutStore.Get(character, out active, out passive);
        public void SaveSkills(CharacterClassData character, SkillData[] active, SkillData[] passive) =>
            SkillLoadoutStore.Save(character, active, passive);
        public void ResetSkills(CharacterClassData character) => SkillLoadoutStore.Reset(character);

        public bool TryPrepare(GameConfig config, CharacterClassData character, out IPreparation profile, out string reason)
        {
            profile = null;
            if (character == null) { reason = "Choose a class first"; return false; }
            if (!OfflineProfileSession.Select(config, character, out reason)) return false;
            profile = OfflineProfileSession.Current;
            return true;
        }

        public bool TryDepart(CharacterClassData character, out string reason)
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

            SelectClass(SkillLoadoutStore.Apply(character));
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
