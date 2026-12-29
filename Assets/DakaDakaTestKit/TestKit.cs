#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.IO;
using System.Text;
using Emberdelve.Player;
using Emberdelve.App;
using Emberdelve.Components;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DakaDaka.TestKit
{
    /// <summary>
    /// The test kit: one object that exists in every scene of an Editor or development-build session and does
    /// nothing until a function key is pressed. Three modes, each switched on and off by its own key and free to
    /// be combined: free (F2), combat (F3), debug (F4). Three views in any mode: first person (F5), third person
    /// (F6), free camera (F7). F1 opens the panel with every key.
    /// It is never created in batch mode, so the automated gates and builds run without it.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class TestKit : MonoBehaviour
    {
        public const string EnabledKey = "DakaDaka.TestKit.Enabled";
        public static TestKit Instance { get; private set; }

        private readonly TestKitCameras cameras = new TestKitCameras();
        private readonly TestKitFree free = new TestKitFree();
        private readonly TestKitCombat combat = new TestKitCombat();
        private readonly TestKitDebugView debug = new TestKitDebugView();
        private readonly StringBuilder text = new StringBuilder(2048);
        private PlayerRig local;
        private SliceLauncher raid;
        private bool panel;
        private float lookupAt, hintUntil, toastUntil, fpsSmoothed = 60f;
        private string toast = "";
        // Keys seen by the IMGUI event stream. The kit reads the Input System keyboard first; this second source
        // keeps the keys alive when that device does not deliver them to the game.
        private readonly HashSet<KeyCode> guiKeys = new HashSet<KeyCode>();
        private readonly Dictionary<KeyCode, float> handledAt = new Dictionary<KeyCode, float>();
        private bool guiAlt, guiShift;
        private GUIStyle panelStyle, labelStyle, toastStyle;

        public TestKitCameras Cameras => cameras;
        public TestKitFree Free => free;
        public TestKitCombat Combat => combat;
        public TestKitDebugView Debugging => debug;
        public bool PanelOpen => panel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Instance != null || Application.isBatchMode) return;
            if (PlayerPrefs.GetInt(EnabledKey, 1) == 0) return;
            if (System.Environment.GetEnvironmentVariable("DAKADAKA_TESTKIT") == "off") return;
            var go = new GameObject("DakaDaka_TestKit");
            DontDestroyOnLoad(go);
            go.AddComponent<TestKit>();
            Debug.Log("[TestKit] готов. Панель: F1 или ` (клавиша слева от 1). Запасные клавиши и меню DakaDaka/Test Kit — на случай, если ряд F не доходит до игры.");
#endif
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            hintUntil = Time.unscaledTime + 6f;
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            free.SetActive(false);
            combat.SetActive(false);
            debug.SetActive(false);
            cameras.Dispose();
            Instance = null;
        }

        public void Say(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            toast = message;
            toastUntil = Time.unscaledTime + 3f;
        }

        // The same switches the keys use, for tools and automated checks.
        public void SetFree(bool on) { free.SetActive(on); }
        public void SetCombat(bool on) { combat.SetActive(on); }
        public void SetDebug(bool on) { debug.SetActive(on); }
        public string SetView(TestKitView view) { return cameras.Set(view); }
        public void ShowPanel(bool open) { panel = open; }
        public void TogglePanel() { panel = !panel; }
        public void ToggleFree() { free.SetActive(!free.Active); Say(free.Active ? "Свободный режим: вкл" : "Свободный режим: выкл"); }
        /// <summary>Combat mode shows damage numbers only, and the monsters' red attack telegraph is hidden.</summary>
        public void SetDamageNumbersOnly(bool on)
        {
            combat.NumbersOnly = on;
            Emberdelve.AI.EnemyAgent.DrawAttackLine = !on;
        }
        public void ToggleCombat() { combat.SetActive(!combat.Active); Say(combat.Active ? "Режим боя: вкл" : "Режим боя: выкл"); }
        public void ToggleDebug() { debug.SetActive(!debug.Active); Say(debug.Active ? "Режим отладки: вкл" : "Режим отладки: выкл"); }
        public void ToggleGod() { Say(free.ToggleHealth()); }
        public void CycleView() { Say(cameras.Set((TestKitView)(((int)cameras.View + 1) % 3))); }
        public void NextRender() { if (!debug.Active) debug.SetActive(true); Say(debug.CycleRender()); }
        public void NextColliders() { if (!debug.Active) debug.SetActive(true); Say(debug.CycleColliders()); }

        private void FindLocalPlayer()
        {
            var active = SliceLauncher.Presented;
            if (active)
            {
                if (raid != active)
                {
                    local = null;
                    cameras.BindRaid(active);
                    free.BindRaid(active);
                    raid = active;
                }
                return;
            }
            if (!ReferenceEquals(raid,null))
            {
                cameras.BindRaid(null);
                free.BindRaid(null);
                raid = null;
                lookupAt = 0;
            }
            if (Time.unscaledTime < lookupAt) return;
            lookupAt = Time.unscaledTime + 1f;
            if (local != null && local.isActiveAndEnabled) return;
            PlayerRig best = null;
            foreach (PlayerRig r in FindObjectsByType<PlayerRig>(FindObjectsSortMode.None))
                if (r.IsLocallyControlled) { best = r; break; }
            local = best;
            cameras.Bind(local);
            free.Bind(local);
        }

        private void Update()
        {
            TestKitDraw.ClearLabels();
            FindLocalPlayer();
            fpsSmoothed = Mathf.Lerp(fpsSmoothed, 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime), 0.05f);
            Hotkeys(Keyboard.current);

            free.Tick(cameras.Active, cameras.View == TestKitView.FreeCamera);
            combat.Tick();
            debug.Tick(cameras.Active);
        }

        /// <summary>True once per press, whether the Input System or the IMGUI event stream reported it.</summary>
        private bool Down(Keyboard keys, Key key, KeyCode code)
        {
            bool pressed = (keys != null && keys[key].wasPressedThisFrame) || guiKeys.Contains(code);
            if (!pressed) return false;
            float now = Time.unscaledTime;
            if (handledAt.TryGetValue(code, out float last) && now - last < 0.2f) return false;   // the same press from the other source
            handledAt[code] = now;
            return true;
        }

        private void Hotkeys(Keyboard keys)
        {
            bool shift = guiShift || (keys != null && (keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed));
            bool alt = guiAlt || (keys != null && (keys.leftAltKey.isPressed || keys.rightAltKey.isPressed));

            // function row, and the same switches on keys every keyboard has: ` and Alt + letter
            if (Down(keys, Key.F1, KeyCode.F1) || Down(keys, Key.Backquote, KeyCode.BackQuote)) TogglePanel();
            if (Down(keys, Key.F2, KeyCode.F2) || (alt && Down(keys, Key.Z, KeyCode.Z))) ToggleFree();
            if (Down(keys, Key.F3, KeyCode.F3) || (alt && Down(keys, Key.X, KeyCode.X))) ToggleCombat();
            if (Down(keys, Key.F4, KeyCode.F4) || (alt && Down(keys, Key.V, KeyCode.V))) ToggleDebug();
            if (Down(keys, Key.F5, KeyCode.F5)) Say(cameras.Set(TestKitView.FirstPerson));
            if (Down(keys, Key.F6, KeyCode.F6)) Say(cameras.Set(TestKitView.ThirdPerson));
            if (Down(keys, Key.F7, KeyCode.F7)) Say(cameras.Set(TestKitView.FreeCamera));
            if (alt && Down(keys, Key.B, KeyCode.B)) CycleView();
            if (alt && Down(keys, Key.G, KeyCode.G)) ToggleGod();
            if (Down(keys, Key.F12, KeyCode.F12) || (alt && Down(keys, Key.P, KeyCode.P))) Say(Screenshot());
            else if (cameras.View == TestKitView.FreeCamera && Down(keys, Key.P, KeyCode.P)) Say(cameras.ToggleTimeFreeze());

            if (free.Active && !alt)
            {
                if (Down(keys, Key.N, KeyCode.N)) Say(free.ToggleNoclip());
                if (Down(keys, Key.K, KeyCode.K)) Say(free.ToggleFreeze());
                if (Down(keys, Key.T, KeyCode.T)) Say(free.Teleport(cameras.Active));
                if (Down(keys, Key.Backspace, KeyCode.Backspace)) Say(free.Respawn());
                if (Down(keys, Key.LeftBracket, KeyCode.LeftBracket)) Say(free.StepTime(-1));
                if (Down(keys, Key.RightBracket, KeyCode.RightBracket)) Say(free.StepTime(1));
            }
            if (combat.Active && !alt)
            {
                if (Down(keys, Key.C, KeyCode.C)) Say(combat.Clear());
                if (Down(keys, Key.H, KeyCode.H)) Say(combat.HealAll());
            }
            if (debug.Active)
            {
                if (Down(keys, Key.F9, KeyCode.F9) || (alt && Down(keys, Key.O, KeyCode.O))) Say(debug.CycleRender());
                if (Down(keys, Key.F10, KeyCode.F10) || (alt && Down(keys, Key.L, KeyCode.L))) Say(shift ? debug.ToggleSeeThrough() : debug.CycleColliders());
                if (Down(keys, Key.F11, KeyCode.F11) || (alt && Down(keys, Key.Semicolon, KeyCode.Semicolon))) Say(shift ? debug.RestoreColliders() : debug.ToggleTargetCollider(cameras.Active));
            }
            guiKeys.Clear();
            guiAlt = false;
            guiShift = false;
        }

        private void LateUpdate()
        {
            cameras.LateTick();
            TestKitDraw.Flush(cameras.Active);
        }

        private string Screenshot()
        {
            string folder = Application.isEditor ? Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/testkit-shots")) : Path.Combine(Application.persistentDataPath, "testkit-shots");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "shot-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".png");
            ScreenCapture.CaptureScreenshot(file);
            return "Снимок: " + file;
        }

        private static string OnOff(bool on) { return on ? "ВКЛ" : "выкл"; }

        private void BuildPanel()
        {
            text.Length = 0;
            text.Append("ИНСТРУМЕНТЫ ТЕСТА          ").Append(fpsSmoothed.ToString("0")).Append(" к/с\n");
            text.Append("F1 или ` панель   F12 или Alt+P снимок   F8 панель спавна игры\n");
            text.Append("запасные: Alt+Z свободный, Alt+X бой, Alt+V отладка, Alt+B камера\n");
            text.Append("Alt+G режим бога: ").Append(OnOff(free.KeepHealth)).Append("\n\n");
            text.Append("КАМЕРА: ").Append(cameras.View == TestKitView.FirstPerson ? "от первого лица" : cameras.View == TestKitView.ThirdPerson ? "от третьего лица" : "свободная").Append('\n');
            text.Append("  F5 первое лицо   F6 третье лицо   F7 свободная\n");
            if (cameras.View == TestKitView.ThirdPerson) text.Append("  колесо мыши — дистанция\n");
            if (cameras.View == TestKitView.FreeCamera)
                text.Append("  WASD, Q/E вниз/вверх, Shift x4, Ctrl x0.25\n  колесо — скорость (").Append(cameras.FreeSpeed.ToString("0.#")).Append(" м/с)   P стоп-кадр: ").Append(OnOff(cameras.TimeFrozen)).Append('\n');

            text.Append("\nF2  СВОБОДНЫЙ РЕЖИМ: ").Append(OnOff(free.Active)).Append('\n');
            if (free.Active)
            {
                text.Append("  N полёт сквозь стены: ").Append(OnOff(free.Noclip)).Append('\n');
                text.Append("  K стоп монстров: ").Append(OnOff(free.FreezeMonsters)).Append('\n');
                text.Append("  T перенос под прицел   Backspace на старт\n");
                text.Append("  [ ] скорость времени: x").Append(free.TimeScale.ToString("0.##")).Append('\n');
                free.Describe(text);
            }

            text.Append("\nF3  РЕЖИМ БОЯ: ").Append(OnOff(combat.Active)).Append('\n');
            if (combat.Active)
            {
                text.Append("  C очистить метки   H вылечить всех\n");
                if (!combat.HasAuthority) text.Append("  нет боевого арбитра в сцене: события недоступны\n");
                text.Append("  попаданий ").Append(combat.Hits).Append(", урона ").Append(combat.DamageDealt.ToString("0.#")).Append('\n');
                text.Append("  оранжевый — клинок игрока в ударе, жёлтый — замах\n  пурпурный — дуга атаки монстра, белый/зелёный — полёт снаряда\n");
                for (int i = 0; i < combat.Log.Count; i++) text.Append("  ").Append(combat.Log[i]).Append('\n');
            }

            text.Append("\nF4  РЕЖИМ ОТЛАДКИ: ").Append(OnOff(debug.Active)).Append('\n');
            if (debug.Active)
            {
                text.Append("  F9 (Alt+O) рендер: ").Append(RenderName(debug.Render)).Append('\n');
                text.Append("  F10 (Alt+L) коллайдеры: ").Append(ColliderName(debug.Colliders)).Append("   Shift+F10 сквозь стены: ").Append(OnOff(debug.SeeThrough)).Append('\n');
                text.Append("  F11 (Alt+;) выключить коллайдер под прицелом   Shift+F11 вернуть (").Append(debug.DisabledCount).Append(")\n");
                text.Append("  зелёный — уровень, голубой — игрок, красный — монстр,\n  жёлтый — триггер, пурпурный — выключен здесь\n");
                if (debug.Target.Length > 0) text.Append("  под прицелом: ").Append(debug.Target).Append('\n');
            }
        }

        private static string RenderName(TestKitRender r)
        {
            switch (r)
            {
                case TestKitRender.Wireframe: return "только каркас";
                case TestKitRender.ShadedWireframe: return "каркас поверх картинки";
                case TestKitRender.Untextured: return "без текстур";
                case TestKitRender.LightingOnly: return "только свет";
                case TestKitRender.Overdraw: return "перерисовка";
                default: return "обычный";
            }
        }

        private static string ColliderName(TestKitColliders c)
        {
            switch (c)
            {
                case TestKitColliders.Level: return "уровень";
                case TestKitColliders.Bodies: return "тела";
                case TestKitColliders.Triggers: return "триггеры";
                case TestKitColliders.All: return "все";
                default: return "скрыты";
            }
        }

        private void OnGUI()
        {
            if (panelStyle == null)
            {
                panelStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, richText = false, wordWrap = false, padding = new RectOffset(10, 10, 8, 8) };
                panelStyle.normal.textColor = new Color(0.93f, 0.93f, 0.9f);
                // nearly opaque: the panel sits over the game's own HUD text
                var backing = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                backing.SetPixel(0, 0, new Color(0.05f, 0.05f, 0.06f, 0.9f));
                backing.Apply();
                panelStyle.normal.background = backing;
                labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                toastStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontSize = 14, padding = new RectOffset(12, 12, 6, 6) };
                toastStyle.normal.textColor = Color.white;
            }
            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode != KeyCode.None)
            {
                guiKeys.Add(e.keyCode);
                guiAlt |= e.alt;
                guiShift |= e.shift;
            }
            float scale = Mathf.Max(1f, Screen.height / 900f);
            Matrix4x4 before = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale, h = Screen.height / scale;

            // world labels: damage numbers, hit locations
            Camera view = cameras.Active;
            if (view != null && Event.current.type == EventType.Repaint)
                for (int i = 0; i < TestKitDraw.Labels.Count; i++)
                {
                    TestKitDraw.WorldLabel l = TestKitDraw.Labels[i];
                    Vector3 sp = view.WorldToScreenPoint(l.position);
                    if (sp.z <= 0.05f) continue;
                    labelStyle.fontSize = l.size;
                    var rect = new Rect(sp.x / scale - 110f, (Screen.height - sp.y) / scale - 12f, 220f, 24f);
                    labelStyle.normal.textColor = new Color(0f, 0f, 0f, l.colour.a * 0.8f);
                    GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), l.text, labelStyle);
                    labelStyle.normal.textColor = l.colour;
                    GUI.Label(rect, l.text, labelStyle);
                }

            if (panel)
            {
                BuildPanel();
                var content = new GUIContent(text.ToString());
                Vector2 size = panelStyle.CalcSize(content);
                GUI.Box(new Rect(10f, 80f, Mathf.Max(360f, size.x), size.y), content, panelStyle);
            }
            else
            {
                // one quiet line, so a running mode is never forgotten
                text.Length = 0;
                if (free.KeepHealth) text.Append("бог  ");
                if (free.Active) text.Append("свободный  ");
                if (combat.Active) text.Append("бой  ");
                if (debug.Active) text.Append("отладка  ");
                if (cameras.View != TestKitView.FirstPerson) text.Append(cameras.View == TestKitView.ThirdPerson ? "3-е лицо  " : "своб. камера  ");
                // always there: if this line is not on the screen, the kit is not running in this session
                string line = text.Length > 0 ? "тест: " + text + "· F1 или `" : "F1 или ` — инструменты теста";
                var content = new GUIContent(line);
                Vector2 size = toastStyle.CalcSize(content);
                Color tint = GUI.color;
                if (text.Length == 0 && Time.unscaledTime >= hintUntil) GUI.color = new Color(1f, 1f, 1f, 0.45f);
                GUI.Box(new Rect(w - size.x - 10f, h - size.y - 10f, size.x, size.y), content, toastStyle);
                GUI.color = tint;
            }

            if (Time.unscaledTime < toastUntil)
            {
                var content = new GUIContent(toast);
                Vector2 size = toastStyle.CalcSize(content);
                GUI.Box(new Rect((w - size.x) * 0.5f, 46f, size.x, size.y), content, toastStyle);
            }
            GUI.matrix = before;
        }
    }

    // A client ghost is diagnostic only. Direct changes are restricted to the
    // authoritative character in a local raid with exactly one admitted connection.
    internal static class TestKitRaid
    {
        public static bool Offline(SliceLauncher raid) => raid && raid == SliceLauncher.Presented &&
            raid.Launch.Mode == LaunchMode.Offline && raid.Server?.IsCreated == true &&
            Emberdelve.Core.NetLobbyBridge.AllowsOfflineTools;

        public static bool TryOwner(SliceLauncher raid, out EntityManager em, out Entity actor)
        {
            em = default;
            actor = Entity.Null;
            if (!Offline(raid)) return false;
            em = raid.Server.EntityManager;
            using var peers = em.CreateEntityQuery(typeof(ConnectionState),typeof(Unity.NetCode.NetworkStreamInGame));
            if (!peers.TryGetSingleton<ConnectionState>(out var peer)) return false;
            actor = peer.Character;
            return em.Exists(actor) && em.HasComponent<LocalTransform>(actor) &&
                em.HasComponent<Health>(actor) && em.GetComponentData<Health>(actor).Value > 0 &&
                em.HasComponent<RaidSnapshot>(actor) && em.GetComponentData<RaidSnapshot>(actor).Phase == RaidPhase.Running;
        }

        public static bool Heal(EntityManager em, Entity actor)
        {
            var health = em.GetComponentData<Health>(actor);
            if (health.Value <= 0 || health.Value >= health.Max) return false;
            health.Value = health.Max;
            em.SetComponentData(actor,health);
            return true;
        }
    }
}
#endif
