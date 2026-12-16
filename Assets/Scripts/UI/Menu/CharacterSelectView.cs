using System;
using UnityEngine;
using UnityEngine.UI;
using BombTag.AI;
using BombTag.Sim;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace BombTag.UI
{
    /// <summary>
    /// Fighting-game style character select: your fighter on the left, the enemy on the right. Each side browses
    /// with arrows and locks in with its round READY button (press again to cancel). When both are locked in,
    /// a 5 s countdown runs (any cancel stops it; locking in again restarts it from 5), then "FIGHT!" and the match.
    /// The 3D fighters live on <see cref="MenuStage"/>; this is the uGUI overlay.
    /// </summary>
    public sealed class CharacterSelectView : MonoBehaviour
    {
        const float CountdownSeconds = 5f;
        const float FightHold = 0.95f;

        static readonly Color Orange = new Color(1f, 0.58f, 0.18f);
        static readonly Color Cyan = new Color(0.35f, 0.88f, 1f);
        static readonly Color Gold = new Color(1f, 0.80f, 0.20f);
        static readonly Color Ink = new Color(0.03f, 0.04f, 0.08f, 0.95f);

        sealed class Side
        {
            public bool IsPlayer;
            public Color Team;
            public int CharIndex;
            public bool Confirmed;
            public MenuFighter Fighter;
            public Text Name, Description, Personality;
            public Image[] AbilityIcons;
            public Text[] AbilityNames;
            public Button Prev, Next, PersonalityPrev, PersonalityNext, Ready;
            public Image ReadyFill, ReadyRing;
            public Text ReadyLabel, ReadyHint;
            public float Pop;
        }

        Canvas canvas;
        MenuStage stage;
        MenuAudio audioFx;
        Side player, enemy;
        int personality;
        Text title, subtitle, vs, countdown, fight, hint;

        bool counting;
        float countdownLeft;
        int lastShownNumber;
        float fightTimer = -1f;
        float numberPop;

        /// <summary>(playerChar, enemyChar, personality) once "FIGHT!" has played.</summary>
        public event Action<int, int, int> FightStarted;
        public event Action Back;

        public static CharacterSelectView Create(Transform parent, MenuStage stage, MenuAudio audio)
        {
            var go = new GameObject("CharacterSelectView");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<CharacterSelectView>();
            view.stage = stage;
            view.audioFx = audio;
            view.Build();
            view.canvas.enabled = false;
            return view;
        }

        public bool Visible => canvas != null && canvas.enabled;

        /// <summary>Opens the screen with the last choices; both sides start unconfirmed.</summary>
        public void Open(string modeText, int playerChar, int enemyChar, int personalityIndex)
        {
            subtitle.text = modeText;
            player.CharIndex = Mathf.Clamp(playerChar, 0, Roster.All.Length - 1);
            enemy.CharIndex = Mathf.Clamp(enemyChar, 0, Roster.All.Length - 1);
            personality = Mathf.Clamp(personalityIndex, 0, BotPersonality.All.Length - 1);
            player.Confirmed = enemy.Confirmed = false;
            CancelCountdown();
            fightTimer = -1f;
            fight.gameObject.SetActive(false);
            ShowFighter(player, 0f);
            ShowFighter(enemy, 0f);
            Refresh();
            canvas.enabled = true;
        }

        public void Close()
        {
            canvas.enabled = false;
            CancelCountdown();
            fightTimer = -1f;
        }

        // ------------------------------------------------------------------ build

        void Build()
        {
            canvas = UiHelpers.CreateOverlayCanvas(transform, "SelectCanvas", 11);
            var root = canvas.transform;

            // Soft dark bands top and bottom so text reads over the stage.
            Band(root, "TopShade", 1f, 300f);
            Band(root, "BottomShade", 0f, 200f);

            title = Label(root, "Title", "CHOOSE YOUR FIGHTER", 46, new Vector2(0f, 492f), new Vector2(900f, 60f), Color.white, FontStyle.BoldAndItalic);
            subtitle = Label(root, "Mode", "", 22, new Vector2(0f, 447f), new Vector2(900f, 34f), new Color(0.75f, 0.8f, 0.9f), FontStyle.Bold);

            var back = UiHelpers.CreateButton(root, "Back", "<  BACK", Vector2.zero, new Vector2(170f, 52f), Ink, GoBack, out var backLabel);
            Anchor(back.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(110f, -50f));
            backLabel.fontStyle = FontStyle.Bold;

            vs = Label(root, "VS", "VS", 150, new Vector2(0f, -40f), new Vector2(500f, 200f), Gold, FontStyle.BoldAndItalic);
            Punch(vs, 4f);
            countdown = Label(root, "Countdown", "", 230, new Vector2(0f, -40f), new Vector2(500f, 280f), Gold, FontStyle.Bold);
            Punch(countdown, 5f);
            fight = Label(root, "Fight", "FIGHT!", 210, new Vector2(0f, 0f), new Vector2(1400f, 300f), new Color(1f, 0.35f, 0.15f), FontStyle.BoldAndItalic);
            Punch(fight, 6f);
            fight.gameObject.SetActive(false);
            hint = Label(root, "Hint", "", 26, new Vector2(0f, -470f), new Vector2(700f, 40f), new Color(0.85f, 0.88f, 0.95f), FontStyle.Bold);

            player = BuildSide(root, true, -560f, Orange, stage.Left);
            enemy = BuildSide(root, false, 560f, Cyan, stage.Right);
        }

        Side BuildSide(Transform root, bool isPlayer, float x, Color team, MenuFighter fighter)
        {
            var s = new Side { IsPlayer = isPlayer, Team = team, Fighter = fighter };
            float dir = isPlayer ? -1f : 1f;

            // Enemy: the tag shares its line with the bot personality picker (‹ AGGRESSIVE ›).
            Label(root, "Tag", isPlayer ? "PLAYER" : "ENEMY  BOT", 26, new Vector2(isPlayer ? x : x - 120f, 440f), new Vector2(300f, 36f), team, FontStyle.Bold);
            s.Name = Label(root, "Name", "", 76, new Vector2(x, 388f), new Vector2(640f, 90f), Color.white, FontStyle.BoldAndItalic);
            Punch(s.Name, 3f);
            s.Description = Label(root, "Description", "", 24, new Vector2(x, 336f), new Vector2(640f, 34f), new Color(0.8f, 0.85f, 0.95f), FontStyle.Normal);

            // Ability chips: icon + name.
            s.AbilityIcons = new Image[3];
            s.AbilityNames = new Text[3];
            for (int i = 0; i < 3; i++)
            {
                float cx = x + (i - 1) * 195f;
                var chip = UiHelpers.CreatePanel(root, "Ability" + i, new Color(0f, 0f, 0f, 0.45f));
                Anchor(chip, new Vector2(0.5f, 0.5f), new Vector2(cx, 280f), new Vector2(185f, 52f));
                var icon = UiHelpers.CreatePanel(chip, "Icon", Color.white);
                Anchor(icon, new Vector2(0f, 0.5f), new Vector2(28f, 0f), new Vector2(46f, 46f));
                s.AbilityIcons[i] = icon.GetComponent<Image>();
                s.AbilityNames[i] = Label(chip, "Name", "", 21, new Vector2(24f, 0f), new Vector2(120f, 40f), Color.white, FontStyle.Bold);
                s.AbilityNames[i].alignment = TextAnchor.MiddleLeft;
            }

            if (!isPlayer)
            {
                s.Personality = Label(root, "Personality", "", 26, new Vector2(x + 110f, 440f), new Vector2(220f, 40f), Gold, FontStyle.Bold);
                s.PersonalityPrev = ArrowButton(root, "PersonalityPrev", true, new Vector2(x - 15f, 442f), 44, team, () => CyclePersonality(-1));
                s.PersonalityNext = ArrowButton(root, "PersonalityNext", false, new Vector2(x + 235f, 442f), 44, team, () => CyclePersonality(1));
            }

            s.Prev = ArrowButton(root, "Prev", true, new Vector2(x - 250f, -60f), 150, team, () => Browse(s, -1));
            s.Next = ArrowButton(root, "Next", false, new Vector2(x + 250f, -60f), 150, team, () => Browse(s, 1));

            // Round READY button.
            var ring = UiHelpers.CreatePanel(root, "ReadyRing", Gold);
            Anchor(ring, new Vector2(0.5f, 0.5f), new Vector2(x, -440f), new Vector2(150f, 150f));
            s.ReadyRing = ring.GetComponent<Image>();
            s.ReadyRing.sprite = UiHelpers.Circle();
            s.ReadyRing.raycastTarget = false;
            var fill = UiHelpers.CreatePanel(root, "Ready", Orange);
            Anchor(fill, new Vector2(0.5f, 0.5f), new Vector2(x, -440f), new Vector2(124f, 124f));
            s.ReadyFill = fill.GetComponent<Image>();
            s.ReadyFill.sprite = UiHelpers.Circle();
            s.Ready = fill.gameObject.AddComponent<Button>();
            s.Ready.targetGraphic = s.ReadyFill;
            s.Ready.onClick.AddListener(() => ToggleReady(s));
            s.ReadyLabel = Label(fill, "Label", "READY", 28, Vector2.zero, new Vector2(124f, 40f), Ink, FontStyle.Bold);
            s.ReadyHint = Label(root, "ReadyHint", "", 18, new Vector2(x + dir * -150f, -440f), new Vector2(140f, 60f), new Color(0.75f, 0.8f, 0.9f), FontStyle.Italic);
            return s;
        }

        // ------------------------------------------------------------------ actions

        void Browse(Side s, int step)
        {
            if (s.Confirmed || fightTimer >= 0f) return;
            int n = Roster.All.Length;
            s.CharIndex = ((s.CharIndex + step) % n + n) % n;
            ShowFighter(s, step);
            audioFx.PlaySwoosh(s.IsPlayer ? -0.4f : 0.4f);
            Refresh();
        }

        void CyclePersonality(int step)
        {
            if (enemy.Confirmed || fightTimer >= 0f) return;
            int n = BotPersonality.All.Length;
            personality = ((personality + step) % n + n) % n;
            enemy.Pop = 1f;
            audioFx.PlayClick();
            Refresh();
        }

        void ToggleReady(Side s)
        {
            if (fightTimer >= 0f) return;
            s.Confirmed = !s.Confirmed;
            s.Fighter.SetConfirmed(s.Confirmed);
            s.Pop = 1f;
            float pan = s.IsPlayer ? -0.35f : 0.35f;
            if (s.Confirmed) audioFx.PlayConfirm(pan); else audioFx.PlayCancel(pan);
            audioFx.PlayVoice(BombTag.Game.CharacterVoices.Pick(Roster.All[s.CharIndex].Id,
                s.Confirmed ? BombTag.Game.VoiceCategory.Choose : BombTag.Game.VoiceCategory.Unchoose), pan);

            if (player.Confirmed && enemy.Confirmed) StartCountdown();
            else CancelCountdown();
            Refresh();
        }

        void ShowFighter(Side s, float slideFrom)
        {
            // The player slides in from the left edge of the screen, the enemy from the right.
            float from = slideFrom == 0f ? 0f : (s.IsPlayer ? -1f : 1f);
            s.Fighter.Show(Roster.All[s.CharIndex], from);
            s.Pop = 1f;
        }

        void GoBack()
        {
            if (fightTimer >= 0f) return;
            audioFx.PlayCancel();
            if (player.Confirmed) player.Fighter.SetConfirmed(false);
            if (enemy.Confirmed) enemy.Fighter.SetConfirmed(false);
            Close();
            Back?.Invoke();
        }

        void StartCountdown()
        {
            counting = true;
            countdownLeft = CountdownSeconds;
            lastShownNumber = 0;
        }

        void CancelCountdown()
        {
            counting = false;
            if (countdown != null) countdown.gameObject.SetActive(false);
            if (vs != null) vs.gameObject.SetActive(true);
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (!Visible) return;
            float dt = Time.unscaledDeltaTime;

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                if (Keyboard.current.escapeKey.wasPressedThisFrame) GoBack();
                else if (Keyboard.current.f2Key.wasPressedThisFrame)
                {
                    AbilityIcons.ToggleStyle();
                    audioFx.PlayClick();
                    Refresh();
                }
            }
#endif

            if (counting)
            {
                countdownLeft -= dt;
                int number = Mathf.CeilToInt(countdownLeft);
                if (countdownLeft <= 0f)
                {
                    counting = false;
                    countdown.gameObject.SetActive(false);
                    vs.gameObject.SetActive(false);
                    fight.gameObject.SetActive(true);
                    fightTimer = 0f;
                    audioFx.PlayFight();
                    Refresh();
                }
                else if (number != lastShownNumber)
                {
                    lastShownNumber = number;
                    vs.gameObject.SetActive(false);
                    countdown.gameObject.SetActive(true);
                    countdown.text = number.ToString();
                    numberPop = 1f;
                    audioFx.PlayTick(number == 1 ? 1.25f : 1f);
                    Refresh();
                }
            }

            if (fightTimer >= 0f)
            {
                fightTimer += dt;
                // Slam in from huge, with a little shake.
                float k = Mathf.Clamp01(fightTimer / 0.18f);
                float scale = Mathf.Lerp(3.2f, 1f, 1f - (1f - k) * (1f - k));
                fight.rectTransform.localScale = Vector3.one * scale;
                float shake = Mathf.Max(0f, 0.35f - fightTimer) * 40f;
                fight.rectTransform.anchoredPosition = new Vector2(UnityEngine.Random.Range(-shake, shake), UnityEngine.Random.Range(-shake, shake));
                var c = fight.color;
                c.a = Mathf.Clamp01(fightTimer / 0.08f);
                fight.color = c;
                if (fightTimer >= FightHold)
                {
                    fightTimer = -1f;
                    FightStarted?.Invoke(player.CharIndex, enemy.CharIndex, personality);
                }
            }

            numberPop = Mathf.MoveTowards(numberPop, 0f, dt * 2.5f);
            countdown.rectTransform.localScale = Vector3.one * (1f + 0.5f * numberPop * numberPop);
            var cc = countdown.color;
            cc.a = 0.35f + 0.65f * Mathf.Clamp01(1.2f - (1f - numberPop) * 0.6f);
            countdown.color = cc;

            vs.rectTransform.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin(Time.unscaledTime * 3f));

            AnimateSide(player, dt);
            AnimateSide(enemy, dt);
        }

        void AnimateSide(Side s, float dt)
        {
            s.Pop = Mathf.MoveTowards(s.Pop, 0f, dt * 4f);
            float pop = 1f + 0.18f * s.Pop * s.Pop;
            s.Name.rectTransform.localScale = Vector3.one * pop;
            s.ReadyFill.rectTransform.localScale = Vector3.one * (1f + 0.12f * s.Pop);

            // Locked in: gold ring pulses. Waiting: the ring breathes softly to invite a click.
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (s.Confirmed ? 7f : 2.5f));
            float ringScale = s.Confirmed ? 1.04f + 0.06f * pulse : 0.96f + 0.03f * pulse;
            s.ReadyRing.rectTransform.localScale = Vector3.one * ringScale;
            var rc = s.Confirmed ? Gold : s.Team;
            rc.a = s.Confirmed ? 0.65f + 0.35f * pulse : 0.25f + 0.2f * pulse;
            s.ReadyRing.color = rc;
        }

        void Refresh()
        {
            RefreshSide(player);
            RefreshSide(enemy);
            if (enemy.Personality != null)
                enemy.Personality.text = BotPersonality.All[personality].DisplayTitle.ToUpperInvariant();

            bool both = player.Confirmed && enemy.Confirmed;
            hint.text = fightTimer >= 0f ? "" :
                both ? "GET READY!  (cancel to stop)" :
                player.Confirmed || enemy.Confirmed ? "LOCK IN THE OTHER FIGHTER" : "LOCK IN BOTH FIGHTERS TO START";
        }

        void RefreshSide(Side s)
        {
            var def = Roster.All[s.CharIndex];
            s.Name.text = def.Name.ToUpperInvariant();
            s.Name.color = s.Confirmed ? Gold : Color.white;
            s.Description.text = def.Description;
            for (int i = 0; i < 3; i++)
            {
                bool has = i < def.Abilities.Length;
                s.AbilityIcons[i].transform.parent.gameObject.SetActive(has);
                if (!has) continue;
                s.AbilityIcons[i].sprite = AbilityIcons.Get(def.Abilities[i].Kind);
                s.AbilityNames[i].text = (i == 0 ? "Q  " : i == 1 ? "E  " : "R  ") + def.Abilities[i].Name;
            }

            bool locked = s.Confirmed || fightTimer >= 0f;
            s.Prev.gameObject.SetActive(!locked);
            s.Next.gameObject.SetActive(!locked);
            if (s.PersonalityPrev != null)
            {
                s.PersonalityPrev.gameObject.SetActive(!locked);
                s.PersonalityNext.gameObject.SetActive(!locked);
            }
            s.ReadyFill.color = s.Confirmed ? Gold : s.Team;
            s.ReadyLabel.text = s.Confirmed ? "LOCKED" : "READY";
            s.ReadyHint.text = s.Confirmed && fightTimer < 0f ? "click to\ncancel" : "";
        }

        // ------------------------------------------------------------------ ui helpers

        static Text Label(Transform parent, string name, string text, int size, Vector2 pos, Vector2 box, Color color, FontStyle style)
        {
            var t = UiHelpers.CreateText(parent, name, text, size, TextAnchor.MiddleCenter, color);
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.raycastTarget = false;
            Anchor(t.rectTransform, new Vector2(0.5f, 0.5f), pos, box);
            var shadow = t.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(2f, -3f);
            return t;
        }

        static void Punch(Text t, float width) => UiHelpers.Punch(t, width);

        static Button ArrowButton(Transform parent, string name, bool left, Vector2 pos, int size, Color color, Action onClick)
        {
            // The arrow is a chevron sprite, not a font glyph: the web build's font has no such characters.
            var btn = UiHelpers.CreateButton(parent, name, "", pos, new Vector2(size * 0.8f, size * 1.1f), new Color(0f, 0f, 0f, 0f), onClick, out var label);
            label.enabled = false;

            var arrowGo = new GameObject("Arrow", typeof(RectTransform));
            arrowGo.transform.SetParent(btn.transform, false);
            var arrow = arrowGo.AddComponent<Image>();
            arrow.sprite = UiHelpers.Chevron();
            arrow.color = color;
            arrow.raycastTarget = false;
            var ar = arrow.rectTransform;
            ar.anchorMin = ar.anchorMax = new Vector2(0.5f, 0.5f);
            ar.sizeDelta = new Vector2(size * 0.62f, size * 0.62f);
            ar.localScale = new Vector3(left ? -1f : 1f, 1f, 1f);
            var outline = arrowGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.02f, 0.02f, 0.05f, 1f);
            outline.effectDistance = new Vector2(3f, -3f);

            var colors = btn.colors;
            colors.highlightedColor = new Color(1f, 1f, 1f, 1f);
            btn.colors = colors;
            btn.transition = Selectable.Transition.ColorTint;
            btn.targetGraphic = arrow;
            return btn;
        }

        static void Band(Transform parent, string name, float anchorY, float height)
        {
            var band = UiHelpers.CreatePanel(parent, name, Color.white);
            band.anchorMin = new Vector2(0f, anchorY);
            band.anchorMax = new Vector2(1f, anchorY);
            band.pivot = new Vector2(0.5f, anchorY);
            band.sizeDelta = new Vector2(0f, height);
            var img = band.GetComponent<Image>();
            img.sprite = UiHelpers.VerticalGradient(anchorY > 0.5f);
            img.color = new Color(0.01f, 0.015f, 0.035f, 0.85f);
            img.raycastTarget = false;
        }

        static void Anchor(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size = default)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            if (size != default) rt.sizeDelta = size;
        }
    }
}
