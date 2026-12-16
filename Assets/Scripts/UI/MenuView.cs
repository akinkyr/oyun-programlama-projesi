using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using BombTag.AI;
using BombTag.Game;
using BombTag.Sim;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace BombTag.UI
{
    /// <summary>
    /// Title screen: pick Trained or Untrained AI (plus 1v1 / 4-player mode, bot training, fullscreen, quit).
    /// Picking a mode opens the fighting-game style <see cref="CharacterSelectView"/>. Both screens sit in front of
    /// the 3D <see cref="MenuStage"/>, where the two fighters idle on their pedestals.
    /// </summary>
    public sealed class MenuView : MonoBehaviour
    {
        static readonly Color Orange = new Color(0.95f, 0.45f, 0.12f, 0.97f);
        static readonly Color Cyan = new Color(0.10f, 0.55f, 0.80f, 0.97f);
        static readonly Color Navy = new Color(0.10f, 0.13f, 0.22f, 0.95f);

        Canvas canvas;
        RectTransform titleGroup;
        MatchManager match;
        MenuStage stage;
        MenuAudio audioFx;
        CharacterSelectView select;
        Camera gameplayCamera;

        bool duelMode = true;
        bool usePretrained = true;
        int playerChar;
        int enemyChar;
        int personality;

        Text modeButtonLabel;
        Text envStatusLabel;
        GameObject loadingPanel;
        Text loadingText;

        public void Initialise(MatchManager manager)
        {
            match = manager;
            gameplayCamera = Camera.main;
            playerChar = match.LastPlayerCharIndex;
            enemyChar = Roster.All.Length > 1 ? (playerChar + 1) % Roster.All.Length : 0;
            EnsureEventSystem();

            audioFx = gameObject.AddComponent<MenuAudio>();
            stage = MenuStage.Create(transform);
            BuildUi();
            select = CharacterSelectView.Create(transform, stage, audioFx);
            select.FightStarted += OnFightStarted;
            select.Back += ShowTitle;

            match.StateChanged += OnStateChanged;
            match.StatusChanged += OnStatusChanged;
            RefreshEnvironmentStatus();
            Show();
        }

        void OnDestroy()
        {
            if (select != null)
            {
                select.FightStarted -= OnFightStarted;
                select.Back -= ShowTitle;
            }
            if (match != null)
            {
                match.StateChanged -= OnStateChanged;
                match.StatusChanged -= OnStatusChanged;
            }
        }

        void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem));
            go.transform.SetParent(transform, false);
#if ENABLE_INPUT_SYSTEM
            var mod = go.AddComponent<InputSystemUIInputModule>();
            mod.AssignDefaultActions();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
        }

        // ------------------------------------------------------------------ build

        void BuildUi()
        {
            canvas = UiHelpers.CreateOverlayCanvas(transform, "MenuCanvas", 10);
            titleGroup = new GameObject("Title", typeof(RectTransform)).GetComponent<RectTransform>();
            titleGroup.SetParent(canvas.transform, false);
            titleGroup.anchorMin = Vector2.zero;
            titleGroup.anchorMax = Vector2.one;
            titleGroup.offsetMin = titleGroup.offsetMax = Vector2.zero;
            var t = titleGroup.transform;

            // Darken the centre column so the buttons read over the stage; the fighters stay visible at the sides.
            var column = UiHelpers.CreatePanel(t, "Column", new Color(0.01f, 0.015f, 0.04f, 0.42f));
            column.anchorMin = new Vector2(0.5f, 0f);
            column.anchorMax = new Vector2(0.5f, 1f);
            column.sizeDelta = new Vector2(720f, 0f);

            var logoTex = Resources.Load<Texture2D>("Arena/Textures/banner_orange");
            if (logoTex != null)
            {
                var logo = new GameObject("Logo", typeof(RectTransform), typeof(RawImage));
                logo.transform.SetParent(t, false);
                logo.GetComponent<RawImage>().texture = logoTex;
                Place(logo.GetComponent<RectTransform>(), new Vector2(0f, 372f), new Vector2(880f, 220f));
            }
            else
            {
                var title = UiHelpers.CreateText(t, "Logo", "BOMB TAG", 120, TextAnchor.MiddleCenter, Color.white);
                Place(title.rectTransform, new Vector2(0f, 372f), new Vector2(880f, 200f));
            }

            var tagline = UiHelpers.CreateText(t, "Tagline", "Pass the bomb. Don't be holding it when it goes BOOM.",
                26, TextAnchor.MiddleCenter, new Color(0.85f, 0.88f, 0.96f));
            tagline.fontStyle = FontStyle.Italic;
            Place(tagline.rectTransform, new Vector2(0f, 236f), new Vector2(900f, 40f));

            var big = new Vector2(600f, 84f);
            TitleButton(t, "PlayTrained", "PLAY  VS  TRAINED AI\n<size=18>continues learning, never overwrites</size>",
                new Vector2(0f, 128f), big, Orange, () => OpenSelect(true));
            TitleButton(t, "PlayUntrained", "PLAY  VS  UNTRAINED AI\n<size=18>starts random, learns live as you play</size>",
                new Vector2(0f, 28f), big, Cyan, () => OpenSelect(false));
            modeButtonLabel = TitleButton(t, "ToggleMode", "", new Vector2(0f, -66f), new Vector2(600f, 62f), Navy, ToggleMode);
            TitleButton(t, "WatchTraining", "BOT vs BOT TRAINING\n<size=17>1v1 + 4P parallel arenas, x4 speed</size>",
                new Vector2(0f, -150f), new Vector2(600f, 72f), new Color(0.30f, 0.20f, 0.12f, 0.95f),
                () => match.StartWatchTraining(usePretrained: false, arenaCount: 16));
            TitleButton(t, "ToggleFullscreen", "FULLSCREEN  <size=16>(F11)</size>", new Vector2(-152f, -236f), new Vector2(296f, 58f), Navy,
                UiHelpers.ToggleFullscreen).fontSize = 24;
            TitleButton(t, "Quit", "QUIT", new Vector2(152f, -236f), new Vector2(296f, 58f), new Color(0.32f, 0.10f, 0.13f, 0.95f), QuitApp).fontSize = 24;

            envStatusLabel = UiHelpers.CreateText(t, "EnvStatus", "", 18, TextAnchor.MiddleCenter, new Color(0.62f, 0.70f, 0.82f));
            Place(envStatusLabel.rectTransform, new Vector2(0f, -430f), new Vector2(1500f, 60f));
            var controls = UiHelpers.CreateText(t, "Controls",
                "WASD / Arrows = Move   |   Mouse = Aim   |   Q / E / R (or 1 / 2 / 3) = Abilities   |   ESC = Pause",
                18, TextAnchor.MiddleCenter, new Color(0.55f, 0.62f, 0.72f));
            Place(controls.rectTransform, new Vector2(0f, -485f), new Vector2(1500f, 34f));

            // Loading overlay while mlagents-learn starts (outside the title group so it can show on its own).
            var lp = UiHelpers.CreatePanel(canvas.transform, "LoadingPanel", new Color(0.03f, 0.04f, 0.08f, 0.92f));
            lp.anchorMin = Vector2.zero;
            lp.anchorMax = Vector2.one;
            lp.offsetMin = Vector2.zero;
            lp.offsetMax = Vector2.zero;
            loadingPanel = lp.gameObject;
            loadingText = UiHelpers.CreateText(lp, "LoadingText", "Starting ML-Agents trainer...", 34, TextAnchor.MiddleCenter, Color.white);
            Place(loadingText.rectTransform, Vector2.zero, new Vector2(1100f, 120f));
            loadingPanel.SetActive(false);

            RefreshModeText();
        }

        Text TitleButton(Transform parent, string name, string label, Vector2 pos, Vector2 size, Color color, System.Action onClick)
        {
            UiHelpers.CreateButton(parent, name, label, pos, size, color, () => { audioFx.PlayClick(); onClick(); }, out var text);
            text.fontStyle = FontStyle.Bold;
            text.fontSize = 28;
            text.supportRichText = true;
            var o = text.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.6f);
            o.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }

        static void Place(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        // ------------------------------------------------------------------ flow

        void ToggleMode()
        {
            duelMode = !duelMode;
            RefreshModeText();
        }

        void RefreshModeText()
        {
            modeButtonLabel.text = "MODE:  " + (duelMode ? "1v1 DUEL" : "4-PLAYER FFA") + "   <size=18>(click to switch)</size>";
        }

        void OpenSelect(bool pretrained)
        {
            usePretrained = pretrained;
            titleGroup.gameObject.SetActive(false);
            string mode = (pretrained ? "VS TRAINED AI" : "VS UNTRAINED AI") + "   |   " +
                          (duelMode ? "1v1 DUEL" : "4-PLAYER  (+2 RANDOM BOTS)");
            select.Open(mode, playerChar, enemyChar, personality);
        }

        void ShowTitle()
        {
            titleGroup.gameObject.SetActive(true);
            ResetStageFighters();
        }

        void OnFightStarted(int player, int enemy, int personalityIndex)
        {
            playerChar = player;
            enemyChar = enemy;
            personality = personalityIndex;
            select.Close();
            match.StartPlayableMatch(player, usePretrained, duelMode, personalityIndex, enemy);
        }

        void ResetStageFighters()
        {
            stage.Left.Show(Roster.All[playerChar], 0f);
            stage.Right.Show(Roster.All[enemyChar], 0f);
        }

        void RefreshEnvironmentStatus()
        {
            bool hasOnnx = match != null && match.HasBundledOnnx;
#if UNITY_WEBGL && !UNITY_EDITOR
            envStatusLabel.text = $"WebGL Browser Build   |   Pre-trained PPO Models (ONNX): {(hasOnnx ? "READY" : "NONE")}";
#else
            string mlDir = TrainerLauncher.FindMLAgentsDir();
            bool hasExe = !string.IsNullOrEmpty(TrainerLauncher.FindMlAgentsExecutable(mlDir));
            bool hasCkpt = TrainerLauncher.HasPretrainedCheckpoint();

            bool isWin = Application.platform == RuntimePlatform.WindowsEditor ||
                         Application.platform == RuntimePlatform.WindowsPlayer;
            string setupHint = isWin ? "MLAgents\\setup_venv_windows.bat" : "MLAgents/setup_venv.sh";
            string trainHint = isWin ? "MLAgents\\train_fast_windows.bat" : "MLAgents/train_fast.sh";

            envStatusLabel.text =
                $"Local mlagents-learn: {(hasExe ? "READY" : "NOT FOUND (run " + setupHint + ")")}   |   " +
                $"Pre-trained Checkpoint: {(hasCkpt ? "READY" : "NOT TRAINED YET (run " + trainHint + ")")}   |   " +
                $"Fallback ONNX: {(hasOnnx ? "READY" : "NONE")}";
#endif
        }

        void OnStateChanged(MatchState state)
        {
            if (state == MatchState.Menu)
            {
                RefreshEnvironmentStatus();
                loadingPanel.SetActive(false);
                Show();
            }
            else if (state == MatchState.StartingTrainer)
            {
                canvas.enabled = true;
                titleGroup.gameObject.SetActive(false);
                loadingPanel.SetActive(true);
            }
            else
            {
                loadingPanel.SetActive(false);
                Hide();
            }
        }

        void OnStatusChanged(string msg)
        {
            if (loadingText != null) loadingText.text = msg;
        }

        public void Show()
        {
            canvas.enabled = true;
            select.Close();
            SetStageVisible(true);
            ShowTitle();
        }

        public void Hide()
        {
            canvas.enabled = false;
            select.Close();
            SetStageVisible(false);
        }

        void SetStageVisible(bool visible)
        {
            stage.SetVisible(visible);
            // The stage camera covers the screen; skip rendering the (empty) gameplay view meanwhile.
            if (gameplayCamera != null) gameplayCamera.enabled = !visible;
        }

        static void QuitApp()
        {
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}
