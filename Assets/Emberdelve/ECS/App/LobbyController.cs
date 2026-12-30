using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.UI;
using Emberdelve.Rules;

namespace Emberdelve.Flow
{
    /// <summary>Displays the lobby and forwards class, mode and departure choices.</summary>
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
            if (LobbyAccess.Online.HasNetworkSession)
            {
                Debug.Log("[Emberdelve][Lobby] skipped: network session active");
                return;
            }

            Time.timeScale = 1f;

            Canvas canvas = UiFactory.EnsureCanvas("Emberdelve_Lobby", 20);
            LobbyAccess.Flow.SelectMode(LobbyAccess.Flow.Mode ?? RoyalePartyMode.Solo);
            _view.Build(canvas, classes, card => HandleSelect((CharacterClassData)card), HandleStart, LobbyAccess.Flow.LastResult, LobbyAccess.Flow.HasResult, HandleMode, HandleSkills);

            if (classes != null && classes.Length > 0) HandleSelect(classes[0]);

            // U3A5: the minimal Online panel (Host / Join + address). It builds nothing when networking is not in the build.
            // Normally the lobby scene carries the component (EmberdelveLobbyBuilder); an older saved scene gets one here.
            LobbyOnlinePanel online = GetComponent<LobbyOnlinePanel>();
            if (online == null) online = gameObject.AddComponent<LobbyOnlinePanel>();
            online.Build(canvas, () => _selected);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            LobbyNotifications.RunStateChanged?.Invoke(RunState.Lobby);
            Debug.Log("[Emberdelve][Lobby] ready classes=" + (classes != null ? classes.Length : 0) + " online=" + LobbyAccess.Online.IsAvailable);
        }

        private void HandleMode(RoyalePartyMode mode)
        {
            if (LobbyAccess.Online.ConnectingOrConnected) return;
            LobbyAccess.Flow.SelectMode(mode); _view.SetMode(mode);
        }

        private void HandleSelect(CharacterClassData classData)
        {
            if (classData == null) return;

            _selected = classData;
            LobbyAccess.Flow.SelectClass(classData);
            _view.SetSelected(classData);
            LobbyNotifications.Toast?.Invoke($"{classData.displayName} selected");
        }

        private void HandleSkills()
        {
            if (_selected == null) { LobbyNotifications.Toast?.Invoke("Choose a class first"); return; }
            SkillLoadoutScreen screen = GetComponent<SkillLoadoutScreen>();
            if (screen == null) screen = gameObject.AddComponent<SkillLoadoutScreen>();
            screen.Open(_selected, null);
        }

        private void HandleStart()
        {
            RaidPreparationScreen preparation = GetComponent<RaidPreparationScreen>();
            if (preparation == null) preparation = gameObject.AddComponent<RaidPreparationScreen>();
            preparation.Open(config.itemCatalog, _selected, StartOfflineRun);
        }

        private void StartOfflineRun()
        {
            if (!LobbyAccess.Flow.TryDepart(_selected, out string reason))
            {
                LobbyNotifications.Toast?.Invoke(reason);
                GetComponent<RaidPreparationScreen>()?.ShowFailure(reason);
            }
        }
    }
}
