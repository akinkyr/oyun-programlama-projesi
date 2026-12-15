using UnityEngine;
using UnityEngine.UI;
using BombTag.Game;
using BombTag.Sim;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace BombTag.UI
{
    /// <summary>
    /// In-match pause overlay matching the fighting-game HUD/Menu aesthetic.
    /// Toggled with ESC (or P) or the HUD's PAUSE button during live play, round-end, or watch-training.
    /// Freezes simulation, animations, VFX, and gameplay audio while keeping UI SFX responsive.
    /// </summary>
    public sealed class PauseView : MonoBehaviour
    {
        const string VolumePrefKey = "BombTag.MasterVolume";
        static readonly float[] VolumeSteps = { 1f, 0.75f, 0.5f, 0.25f, 0f };

        static readonly Color Orange = new Color(0.95f, 0.45f, 0.12f, 0.97f);
        static readonly Color Cyan = new Color(0.10f, 0.55f, 0.80f, 0.97f);
        static readonly Color Gold = new Color(1f, 0.80f, 0.20f);
        static readonly Color Navy = new Color(0.10f, 0.13f, 0.22f, 0.96f);
        static readonly Color Crimson = new Color(0.36f, 0.11f, 0.14f, 0.96f);

        Canvas canvas;
        RectTransform card;
        MatchManager match;
        MenuAudio audioFx;

        Text subtitleText;
        Button restartBtn;
        Text volumeLabel;
        Text iconsLabel;
        int volumeIndex;
        float openAnim;

        public void Initialise(MatchManager manager)
        {
            match = manager;
            audioFx = gameObject.AddComponent<MenuAudio>();
            LoadSavedVolume();
            BuildUi();

            match.PausedChanged += OnPausedChanged;
            match.StateChanged += OnStateChanged;
            canvas.enabled = false;
        }

        void OnDestroy()
        {
            if (match != null)
            {
                match.PausedChanged -= OnPausedChanged;
                match.StateChanged -= OnStateChanged;
            }
        }

        void LoadSavedVolume()
        {
            float saved = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePrefKey, 1f));
            int best = 0;
            float bestDiff = float.MaxValue;
            for (int i = 0; i < VolumeSteps.Length; i++)
            {
                float d = Mathf.Abs(VolumeSteps[i] - saved);
                if (d < bestDiff) { bestDiff = d; best = i; }
            }
            volumeIndex = best;
            AudioListener.volume = VolumeSteps[volumeIndex];
        }

        void BuildUi()
        {
            canvas = UiHelpers.CreateOverlayCanvas(transform, "PauseCanvas", 20);

            var backdrop = UiHelpers.CreatePanel(canvas.transform, "Backdrop", new Color(0.015f, 0.02f, 0.045f, 0.82f));
            Stretch(backdrop);

            card = UiHelpers.CreatePanel(canvas.transform, "PauseCard", new Color(0.05f, 0.065f, 0.12f, 0.97f));
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.anchoredPosition = Vector2.zero;
            card.sizeDelta = new Vector2(680f, 650f);
            var cardShadow = card.gameObject.AddComponent<Shadow>();
            cardShadow.effectColor = new Color(0f, 0f, 0f, 0.75f);
            cardShadow.effectDistance = new Vector2(0f, -10f);

            // Top fighting-game accent bar
            var topAccent = UiHelpers.CreatePanel(card, "TopAccent", Orange);
            topAccent.anchorMin = new Vector2(0f, 1f);
            topAccent.anchorMax = new Vector2(1f, 1f);
            topAccent.pivot = new Vector2(0.5f, 1f);
            topAccent.anchoredPosition = Vector2.zero;
            topAccent.sizeDelta = new Vector2(0f, 8f);

            var title = UiHelpers.CreateText(card, "Title", "PAUSED", 86, TextAnchor.MiddleCenter, Gold);
            title.fontStyle = FontStyle.BoldAndItalic;
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiHelpers.Punch(title, 4f);
            Place(title.rectTransform, new Vector2(0f, 240f), new Vector2(600f, 96f));

            subtitleText = UiHelpers.CreateText(card, "Subtitle", "", 22, TextAnchor.MiddleCenter, new Color(0.76f, 0.84f, 0.96f));
            subtitleText.fontStyle = FontStyle.Bold;
            Place(subtitleText.rectTransform, new Vector2(0f, 178f), new Vector2(600f, 34f));

            var wide = new Vector2(540f, 76f);
            var medium = new Vector2(540f, 64f);
            var half = new Vector2(262f, 62f);

            PauseButton(card, "ResumeBtn", "RESUME  <size=18>(ESC)</size>", new Vector2(0f, 102f), wide, Orange,
                () => { audioFx.PlayConfirm(); match.SetPaused(false); }, out _);

            restartBtn = PauseButton(card, "RestartBtn", "RESTART MATCH\n<size=16>the AI keeps learning</size>",
                new Vector2(0f, 14f), wide, Cyan,
                () => { audioFx.PlayConfirm(); match.ReplayMatch(); }, out _);

            PauseButton(card, "VolumeBtn", "", new Vector2(0f, -68f), medium, Navy,
                CycleVolume, out volumeLabel);

            PauseButton(card, "FullscreenBtn", "FULLSCREEN  <size=16>(F11)</size>", new Vector2(-139f, -142f), half, Navy,
                () => { audioFx.PlayClick(); UiHelpers.ToggleFullscreen(); }, out var fsText);
            fsText.fontSize = 22;

            PauseButton(card, "IconsBtn", "", new Vector2(139f, -142f), half, Navy,
                ToggleIcons, out iconsLabel);
            iconsLabel.fontSize = 21;

            PauseButton(card, "MainMenuBtn", "MAIN MENU", new Vector2(0f, -222f), medium, Crimson,
                () => { audioFx.PlayCancel(); match.ReturnToMenu(); }, out _);

            var hint = UiHelpers.CreateText(
                card, "ControlsHint",
                "WASD / Arrows = Move   |   Mouse = Aim   |   Q / E / R = Abilities   |   ESC / P = Resume",
                16, TextAnchor.MiddleCenter, new Color(0.55f, 0.63f, 0.75f));
            Place(hint.rectTransform, new Vector2(0f, -290f), new Vector2(620f, 30f));

            RefreshLabels();
        }

        static Button PauseButton(
            Transform parent,
            string name,
            string label,
            Vector2 pos,
            Vector2 size,
            Color color,
            System.Action onClick,
            out Text text)
        {
            var btn = UiHelpers.CreateButton(parent, name, label, pos, size, color, onClick, out text);
            text.fontStyle = FontStyle.Bold;
            text.fontSize = 26;
            text.supportRichText = true;
            UiHelpers.Punch(text, 1.5f);
            return btn;
        }

        void CycleVolume()
        {
            volumeIndex = (volumeIndex + 1) % VolumeSteps.Length;
            float v = VolumeSteps[volumeIndex];
            AudioListener.volume = v;
            PlayerPrefs.SetFloat(VolumePrefKey, v);
            audioFx.PlayClick();
            RefreshLabels();
        }

        void ToggleIcons()
        {
            AbilityIcons.ToggleStyle();
            audioFx.PlayClick();
            RefreshLabels();
        }

        void RefreshLabels()
        {
            if (volumeLabel != null)
            {
                int pct = Mathf.RoundToInt(VolumeSteps[volumeIndex] * 100f);
                volumeLabel.text = pct == 0 ? "SOUND:  MUTED" : $"SOUND VOLUME:  {pct}%";
            }
            if (iconsLabel != null)
            {
                string style = AbilityIcons.Style == AbilityIconStyle.Pixel ? "PIXEL" : "SMOOTH";
                iconsLabel.text = $"ICONS: {style}  <size=15>(F2)</size>";
            }
            if (subtitleText != null && match != null)
            {
                if (match.State == MatchState.ParallelTraining)
                {
                    subtitleText.text = "BOT vs BOT FAST TRAINING";
                }
                else
                {
                    string mode = match.LastIsDuel ? "1v1 DUEL" : "4-PLAYER FFA";
                    string ai = match.LastUsedPretrained ? "TRAINED AI" : "UNTRAINED AI";
                    subtitleText.text = $"ROUND {Mathf.Max(1, match.CurrentRound)} / {Rules.RoundsPerMatch}   |   {mode}   |   {ai}";
                }
            }
            if (restartBtn != null && match != null)
                restartBtn.gameObject.SetActive(match.State != MatchState.ParallelTraining && match.CurrentSim != null);
        }

        void OnPausedChanged(bool paused)
        {
            canvas.enabled = paused;
            if (paused)
            {
                openAnim = 0f;
                card.localScale = Vector3.one * 0.92f;
                RefreshLabels();
            }
        }

        void OnStateChanged(MatchState state)
        {
            if (!match.IsPaused) canvas.enabled = false;
        }

        void Update()
        {
            if (match == null) return;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    if (match.IsPaused)
                    {
                        audioFx.PlayCancel();
                        match.SetPaused(false);
                        return;
                    }
                    if (match.CanPause)
                    {
                        audioFx.PlayClick();
                        match.SetPaused(true);
                        return;
                    }
                    if (match.State == MatchState.MatchEnd)
                    {
                        audioFx.PlayCancel();
                        match.ReturnToMenu();
                        return;
                    }
                }
                else if (kb.pKey.wasPressedThisFrame && (match.IsPaused || match.CanPause))
                {
                    if (match.IsPaused) audioFx.PlayCancel();
                    else audioFx.PlayClick();
                    match.TogglePause();
                    return;
                }
            }
#endif

            if (!canvas.enabled) return;

            if (openAnim < 1f)
            {
                openAnim = Mathf.MoveTowards(openAnim, 1f, Time.unscaledDeltaTime / 0.11f);
                float ease = 1f - (1f - openAnim) * (1f - openAnim);
                card.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, ease);
            }

            // Keep icon style label in sync if F2 was pressed while paused.
            RefreshLabels();
        }

        static void Place(RectTransform rt, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
        }
    }
}
