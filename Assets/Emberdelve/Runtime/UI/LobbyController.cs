using UnityEngine;
using UnityEngine.SceneManagement;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.UI;
using Emberdelve.Rules;

namespace Emberdelve.Flow
{
    /// <summary>
    /// Safe-room flow: pick a class, record it in RunContext, load the dungeon.
    /// In a networked build this is where the session service would hand the client an agreed
    /// RunContext instead of the player choosing locally.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LobbyController : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private GameConfig config;
        [SerializeField] private CharacterClassData[] classes = new CharacterClassData[0];

        private readonly LobbyScreenView _view = new LobbyScreenView();
        private CharacterClassData _selected;

        public CharacterClassData Selected => _selected;

        private void Awake()
        {
            if (config != null) config.EnsureValid();
        }

        private void Start()
        {
            // An active network session owns its scene and input.
            if (NetLobbyBridge.HasNetworkSession)
            {
                Debug.Log("[Emberdelve][Lobby] skipped: network session active");
                return;
            }

            Time.timeScale = 1f;

            Canvas canvas = UiFactory.EnsureCanvas("Emberdelve_Lobby", 20);
            RunContext.SelectRoyaleMode(RunContext.SelectedRoyaleMode ?? RoyalePartyMode.Solo);
            _view.Build(canvas, classes, HandleSelect, HandleStart, RunContext.LastResult, RunContext.HasResult, HandleMode, HandleSkills);

            if (classes != null && classes.Length > 0) HandleSelect(classes[0]);

            // U3A5: the minimal Online panel (Host / Join + address). It builds nothing when networking is not in the build.
            // Normally the lobby scene carries the component (EmberdelveLobbyBuilder); an older saved scene gets one here.
            LobbyOnlinePanel online = GetComponent<LobbyOnlinePanel>();
            if (online == null) online = gameObject.AddComponent<LobbyOnlinePanel>();
            online.Build(canvas, () => _selected);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            GameEvents.RaiseRunState(RunState.Lobby);
            Debug.Log("[Emberdelve][Lobby] ready classes=" + (classes != null ? classes.Length : 0) + " online=" + NetLobbyBridge.IsAvailable);
        }

        private void HandleMode(RoyalePartyMode mode)
        {
            if (NetLobbyBridge.ConnectingOrConnected) return;
            RunContext.SelectRoyaleMode(mode); _view.SetMode(mode);
        }

        private void HandleSelect(CharacterClassData classData)
        {
            if (classData == null) return;

            _selected = classData;
            RunContext.SelectClass(classData);
            _view.SetSelected(classData);
            GameEvents.RaiseToast($"{classData.displayName} selected");
        }

        private void HandleSkills()
        {
            if (_selected == null) { GameEvents.RaiseToast("Choose a class first"); return; }
            SkillLoadoutScreen screen = GetComponent<SkillLoadoutScreen>();
            if (screen == null) screen = gameObject.AddComponent<SkillLoadoutScreen>();
            screen.Open(_selected, null);
        }

        private void HandleStart()
        {
            RaidPreparationScreen preparation = GetComponent<RaidPreparationScreen>();
            if (preparation == null) preparation = gameObject.AddComponent<RaidPreparationScreen>();
            preparation.Open(config, _selected, StartOfflineRun);
        }

        private void StartOfflineRun()
        {
            if (_selected == null)
            {
                GameEvents.RaiseToast("Choose a class first");
                return;
            }

            // U3A5: while an online connection is starting or open, "Descend" would orphan it. Never true offline.
            if (NetLobbyBridge.ConnectingOrConnected || NetLobbyBridge.HasNetworkSession)
            {
                GameEvents.RaiseToast("Cancel the online connection first");
                return;
            }

            if (!NetLobbyBridge.TryGetRaidScene(out string scene, out string sceneError))
            {
                GameEvents.RaiseToast(sceneError);
                Debug.LogError("[Emberdelve][Lobby] cannot start raid: " + sceneError);
                return;
            }

            RunContext.SelectClass(Emberdelve.Skills.SkillLoadoutStore.Apply(_selected)); // the chosen skill kit rides on the class that enters the raid
            RunContext.SelectRoyaleMode(RunContext.SelectedRoyaleMode ?? RoyalePartyMode.Solo);
            RunContext.ClearNextRaidSeed();
            if (!Emberdelve.Items.OfflineProfileSession.DepartEcs(RunContext.SelectedRoyaleMode.HasValue, out string reason))
            {
                GameEvents.RaiseToast(reason);
                GetComponent<RaidPreparationScreen>()?.ShowFailure(reason);
                return;
            }
            Debug.Log("[Emberdelve][Lobby] starting Squire Royale offline mode=" + RunContext.SelectedRoyaleMode);
            try { SceneManager.LoadScene(scene); }
            catch (System.Exception)
            {
                Emberdelve.Items.OfflineProfileSession.CancelDeparture(out _);
                throw;
            }
        }
    }
}
