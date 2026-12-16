using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using BombTag.AI;
using BombTag.Game;
using BombTag.Sim;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace BombTag.UI
{
    /// <summary>
    /// In-game HUD, fighting-game style (matches the menu):
    ///  - fighter cards along the top (you on the left, bots on the right) with round-win pips and the bomb icon
    ///  - centre clock: round, big timer (red + shaking in the last 10 s), fuse bar and who holds the bomb
    ///  - round intro ("ROUND 2" → "FIGHT!") and a "BOOM!" banner at round end
    ///  - bomb-holder alert: red pulsing screen edges that speed up as the fuse runs out
    ///  - Q/E/R ability slots with radial cooldowns, blind vignette, AI status pill, menu button, match result
    /// </summary>
    public sealed class HudView : MonoBehaviour
    {
        static readonly Color Orange = new Color(1f, 0.58f, 0.18f);
        static readonly Color Cyan = new Color(0.35f, 0.88f, 1f);
        static readonly Color Gold = new Color(1f, 0.80f, 0.20f);
        static readonly Color Danger = new Color(1f, 0.25f, 0.16f);
        static readonly Color Ink = new Color(0.03f, 0.04f, 0.08f, 0.82f);
        static readonly Color Navy = new Color(0.10f, 0.13f, 0.22f, 0.95f);

        const float IntroRoundTime = 0.85f;
        const float IntroFightTime = 0.75f;

        Canvas canvas;
        MatchManager match;
        AudioSource audioSource;
        AudioClip fightClip, tickClip;

        // Centre clock
        Text roundText, clockText, bombLine, alertText;
        Image bombLineIcon, fuseFill;
        RectTransform clockRoot;
        int lastClockSecond = -1;
        float clockPop;

        // Fighter cards
        sealed class Card
        {
            public RectTransform Root;
            public Image Frame, Accent, Badge, BombIcon;
            public Text Initial, Name, Sub;
            public readonly List<Image> Pips = new List<Image>();
            public RectTransform PipRow;
            public bool RightSide;
        }
        readonly List<Card> cards = new List<Card>();
        RectTransform cardLayer;
        ArenaSim cardsForSim;
        Sprite bombSprite;

        // Overlays
        RawImage blindOverlay, bombEdge;
        float bombPulsePhase;
        Text introText, bannerText, bannerSub;
        float introTimer = -1f, bannerTimer = -1f;

        Text statusBadge;
        GameObject resultPanel;
        Text resultTitle, resultSub, resultStandings;

        /// <summary>One Q/E/R ability slot: icon, radial cooldown sweep, countdown, key badge and name.</summary>
        sealed class AbilitySlotUi
        {
            public RectTransform Root;
            public Image Frame;
            public Image Icon;
            public Image CooldownSweep;
            public Image ReadyFlash;
            public Text CooldownText;
            public Text NameText;
            public bool WasReady = true;
            public float PopTime;     // counts down after the ability comes off cooldown
        }

        const float SlotSize = 96f;
        const float SlotSpacing = 120f;
        const float PopDuration = 0.35f;
        static readonly string[] SlotKeys = { "Q", "E", "R" };
        static readonly Color FrameReady = new Color(1f, 0.80f, 0.28f, 1f);
        static readonly Color FrameCooldown = new Color(0.30f, 0.33f, 0.40f, 1f);
        static readonly Color IconCooldownTint = new Color(0.55f, 0.55f, 0.58f, 1f);

        readonly AbilitySlotUi[] slots = new AbilitySlotUi[3];
        CharacterDef shownDef;
        AbilityIconStyle shownStyle;
        GameObject abilityBar;

        public void Initialise(MatchManager manager)
        {
            match = manager;
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            fightClip = Resources.Load<AudioClip>("MenuSounds/ui_fight");
            tickClip = Resources.Load<AudioClip>("MenuSounds/ui_tick");
            bombSprite = BombConfig.Load().bombSprite;
            BuildUi();

            match.StateChanged += OnStateChanged;
            match.StatusChanged += OnStatusChanged;
            match.RoundEnded += OnRoundEnded;
            match.MatchWon += OnMatchWon;
            canvas.enabled = false;
        }

        void OnDestroy()
        {
            if (match != null)
            {
                match.StateChanged -= OnStateChanged;
                match.StatusChanged -= OnStatusChanged;
                match.RoundEnded -= OnRoundEnded;
                match.MatchWon -= OnMatchWon;
            }
            if (blindOverlay != null && blindOverlay.texture != null) Destroy(blindOverlay.texture);
            if (bombEdge != null && bombEdge.texture != null) Destroy(bombEdge.texture);
        }

        // =====================================================================
        // Build
        // =====================================================================

        void BuildUi()
        {
            canvas = UiHelpers.CreateOverlayCanvas(transform, "HudCanvas", 5);
            var root = canvas.transform;

            blindOverlay = FullScreenRaw(root, "BlindVignette", UiHelpers.CreateBlindVignette(), Color.white);
            bombEdge = FullScreenRaw(root, "BombAlert", UiHelpers.CreateEdgeGlow(), new Color(1f, 0.12f, 0.05f, 0f));

            Band(root, "TopShade", true, 250f, 0.75f);
            Band(root, "BottomShade", false, 200f, 0.7f);

            BuildClock(root);
            cardLayer = new GameObject("Cards", typeof(RectTransform)).GetComponent<RectTransform>();
            cardLayer.SetParent(root, false);
            Stretch(cardLayer);

            // Ability bar (no background: the bottom shade carries it).
            var barRect = new GameObject("AbilityBar", typeof(RectTransform)).GetComponent<RectTransform>();
            barRect.SetParent(root, false);
            barRect.anchorMin = barRect.anchorMax = new Vector2(0.5f, 0f);
            barRect.pivot = new Vector2(0.5f, 0f);
            barRect.anchoredPosition = new Vector2(0f, 34f);
            barRect.sizeDelta = new Vector2(SlotSpacing * 3f, SlotSize + 20f);
            abilityBar = barRect.gameObject;
            for (int i = 0; i < 3; i++) slots[i] = BuildAbilitySlot(barRect, i);

            // AI status pill (bottom-left) and the menu button (bottom-right).
            var pill = UiHelpers.CreatePanel(root, "StatusPill", Ink);
            pill.anchorMin = pill.anchorMax = pill.pivot = new Vector2(0f, 0f);
            pill.anchoredPosition = new Vector2(20f, 20f);
            pill.sizeDelta = new Vector2(680f, 40f);
            var aiTag = UiHelpers.CreatePanel(pill, "AiTag", Cyan);
            aiTag.anchorMin = aiTag.anchorMax = aiTag.pivot = new Vector2(0f, 0.5f);
            aiTag.anchoredPosition = new Vector2(6f, 0f);
            aiTag.sizeDelta = new Vector2(44f, 28f);
            var aiText = UiHelpers.CreateText(aiTag, "Label", "AI", 18, TextAnchor.MiddleCenter, new Color(0.02f, 0.05f, 0.1f));
            aiText.fontStyle = FontStyle.Bold;
            Stretch(aiText.rectTransform);
            statusBadge = UiHelpers.CreateText(pill, "StatusText", "", 15, TextAnchor.MiddleLeft, new Color(0.75f, 0.88f, 0.95f));
            Stretch(statusBadge.rectTransform, 0f, 0f);
            statusBadge.rectTransform.offsetMin = new Vector2(60f, 0f);
            statusBadge.rectTransform.offsetMax = new Vector2(-10f, 0f);
            statusBadge.horizontalOverflow = HorizontalWrapMode.Wrap;

            var menuBtn = UiHelpers.CreateButton(root, "MenuButton", "PAUSE  <size=15>(ESC)</size>", Vector2.zero,
                new Vector2(170f, 44f), Navy, () => match.TogglePause(), out var menuLabel);
            menuLabel.fontStyle = FontStyle.Bold;
            menuLabel.fontSize = 20;
            var mr = menuBtn.GetComponent<RectTransform>();
            mr.anchorMin = mr.anchorMax = mr.pivot = new Vector2(1f, 0f);
            mr.anchoredPosition = new Vector2(-20f, 20f);

            // Round intro / round end banners.
            introText = BigText(root, "Intro", 150, new Vector2(0f, 60f), Gold);
            bannerText = BigText(root, "Banner", 170, new Vector2(0f, 90f), Danger);
            bannerSub = BigText(root, "BannerSub", 46, new Vector2(0f, -20f), Color.white);
            introText.gameObject.SetActive(false);
            bannerText.gameObject.SetActive(false);
            bannerSub.gameObject.SetActive(false);

            BuildResultPanel(root);
        }

        void BuildClock(Transform root)
        {
            clockRoot = new GameObject("Clock", typeof(RectTransform)).GetComponent<RectTransform>();
            clockRoot.SetParent(root, false);
            clockRoot.anchorMin = clockRoot.anchorMax = clockRoot.pivot = new Vector2(0.5f, 1f);
            clockRoot.anchoredPosition = new Vector2(0f, -10f);
            clockRoot.sizeDelta = new Vector2(520f, 240f);

            roundText = Txt(clockRoot, "Round", "ROUND 1 / 3", 26, new Vector2(0f, -20f), new Vector2(500f, 34f), Gold, FontStyle.BoldAndItalic);
            UiHelpers.Punch(roundText, 2f);
            clockText = Txt(clockRoot, "Time", "45", 84, new Vector2(0f, -38f), new Vector2(500f, 96f), Color.white, FontStyle.BoldAndItalic);
            UiHelpers.Punch(clockText, 4f);

            // Fuse bar: the round timer is the bomb's fuse.
            var fuseBack = UiHelpers.CreatePanel(clockRoot, "FuseBack", new Color(0f, 0f, 0f, 0.6f));
            Place(fuseBack, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(320f, 10f));
            var fuse = UiHelpers.CreatePanel(fuseBack, "Fuse", Gold);
            Stretch(fuse, 2f, 2f);
            fuseFill = fuse.GetComponent<Image>();
            fuseFill.sprite = AbilityIcons.White;
            fuseFill.type = Image.Type.Filled;
            fuseFill.fillMethod = Image.FillMethod.Horizontal;

            bombLineIcon = UiHelpers.CreatePanel(clockRoot, "BombIcon", Color.white).GetComponent<Image>();
            bombLineIcon.sprite = bombSprite;
            bombLineIcon.preserveAspect = true;
            Place(bombLineIcon.rectTransform, new Vector2(0.5f, 1f), new Vector2(-150f, -168f), new Vector2(34f, 34f));
            bombLine = Txt(clockRoot, "BombLine", "", 22, new Vector2(16f, -168f), new Vector2(300f, 34f), Color.white, FontStyle.Bold);
            bombLine.alignment = TextAnchor.MiddleLeft;
            UiHelpers.Punch(bombLine, 2f);

            alertText = Txt(root, "BombAlert", "YOU HAVE THE BOMB  -  PASS IT!", 34, Vector2.zero, new Vector2(900f, 50f), Danger, FontStyle.BoldAndItalic);
            Place(alertText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -214f), new Vector2(900f, 50f));
            UiHelpers.Punch(alertText, 3f);
            alertText.gameObject.SetActive(false);
        }

        void BuildResultPanel(Transform root)
        {
            var res = UiHelpers.CreatePanel(root, "ResultPanel", new Color(0.02f, 0.025f, 0.05f, 0.88f));
            Stretch(res);
            resultPanel = res.gameObject;

            resultTitle = BigText(res, "ResultTitle", 150, new Vector2(0f, 250f), Gold);
            resultSub = BigText(res, "ResultSub", 40, new Vector2(0f, 140f), Color.white);
            resultStandings = Txt(res, "Standings", "", 30, new Vector2(0f, 0f), new Vector2(900f, 200f), new Color(0.85f, 0.9f, 1f), FontStyle.Bold);
            Place(resultStandings.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(900f, 200f));
            resultStandings.supportRichText = true;
            resultStandings.verticalOverflow = VerticalWrapMode.Overflow;

            ResultButton(res, "ReplayBtn", "REPLAY MATCH\n<size=17>the AI keeps learning</size>", new Vector2(-190f, -190f),
                new Color(0.95f, 0.45f, 0.12f, 0.97f), () => match.ReplayMatch());
            ResultButton(res, "BackMenuBtn", "MAIN MENU", new Vector2(190f, -190f), Navy, () => match.ReturnToMenu());
            resultPanel.SetActive(false);
        }

        void ResultButton(Transform parent, string name, string label, Vector2 pos, Color color, System.Action onClick)
        {
            UiHelpers.CreateButton(parent, name, label, pos, new Vector2(340f, 84f), color, onClick, out var text);
            text.fontStyle = FontStyle.Bold;
            text.fontSize = 28;
            text.supportRichText = true;
            UiHelpers.Punch(text, 1.5f);
        }

        AbilitySlotUi BuildAbilitySlot(RectTransform bar, int index)
        {
            var ui = new AbilitySlotUi();

            // Frame: the slot background doubles as a coloured border (grey on cooldown, gold when ready).
            var root = UiHelpers.CreatePanel(bar, "Slot_" + SlotKeys[index], FrameReady);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 1f);
            root.pivot = new Vector2(0.5f, 1f);
            root.anchoredPosition = new Vector2((index - 1) * SlotSpacing, -10f);
            root.sizeDelta = new Vector2(SlotSize, SlotSize);
            ui.Root = root;
            ui.Frame = root.GetComponent<Image>();
            var shadow = root.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(4f, -5f);

            var icon = UiHelpers.CreatePanel(root, "Icon", Color.white);
            Stretch(icon, 4f, 4f);
            ui.Icon = icon.GetComponent<Image>();
            ui.Icon.preserveAspect = true;

            // Dark radial sweep: full right after casting, unwinds clockwise as the ability recharges.
            var sweep = UiHelpers.CreatePanel(root, "CooldownSweep", new Color(0f, 0f, 0f, 0.68f));
            Stretch(sweep, 4f, 4f);
            ui.CooldownSweep = sweep.GetComponent<Image>();
            ui.CooldownSweep.sprite = AbilityIcons.White;
            ui.CooldownSweep.type = Image.Type.Filled;
            ui.CooldownSweep.fillMethod = Image.FillMethod.Radial360;
            ui.CooldownSweep.fillOrigin = (int)Image.Origin360.Top;
            ui.CooldownSweep.fillClockwise = false;
            ui.CooldownSweep.fillAmount = 0f;

            var flash = UiHelpers.CreatePanel(root, "ReadyFlash", new Color(1f, 1f, 1f, 0f));
            Stretch(flash, 4f, 4f);
            ui.ReadyFlash = flash.GetComponent<Image>();

            ui.CooldownText = UiHelpers.CreateText(root, "CooldownText", "", 40, TextAnchor.MiddleCenter, Color.white);
            Stretch(ui.CooldownText.rectTransform);
            ui.CooldownText.fontStyle = FontStyle.BoldAndItalic;
            UiHelpers.Punch(ui.CooldownText, 2.5f);

            // Key badge (bottom-left corner)
            var badge = UiHelpers.CreatePanel(root, "KeyBadge", new Color(0.05f, 0.06f, 0.10f, 0.95f));
            badge.anchorMin = badge.anchorMax = badge.pivot = Vector2.zero;
            badge.anchoredPosition = new Vector2(-8f, -8f);
            badge.sizeDelta = new Vector2(32f, 32f);
            var keyText = UiHelpers.CreateText(badge, "Key", SlotKeys[index], 21, TextAnchor.MiddleCenter, Gold);
            keyText.fontStyle = FontStyle.Bold;
            Stretch(keyText.rectTransform);

            // Ability name under the slot
            ui.NameText = UiHelpers.CreateText(root, "Name", "", 19, TextAnchor.UpperCenter, new Color(0.9f, 0.92f, 0.98f));
            ui.NameText.fontStyle = FontStyle.BoldAndItalic;
            UiHelpers.Punch(ui.NameText, 1.5f);
            var nr = ui.NameText.rectTransform;
            nr.anchorMin = nr.anchorMax = new Vector2(0.5f, 0f);
            nr.pivot = new Vector2(0.5f, 1f);
            nr.anchoredPosition = new Vector2(0f, -8f);
            nr.sizeDelta = new Vector2(SlotSpacing, 24f);

            foreach (var g in root.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            return ui;
        }

        // ------------------------------------------------------------------ fighter cards

        void RebuildCards(ArenaSim sim)
        {
            foreach (var c in cards) Destroy(c.Root.gameObject);
            cards.Clear();
            cardsForSim = sim;
            if (sim == null) return;

            int bots = sim.Characters.Length - 1;
            bool compact = bots > 1;
            var size = compact ? new Vector2(360f, 82f) : new Vector2(420f, 100f);
            int botRow = 0;
            for (int i = 0; i < sim.Characters.Length; i++)
            {
                var c = sim.Characters[i];
                bool right = !c.IsHuman;
                float y = -16f - (right ? botRow++ : 0) * (size.y + 8f);
                cards.Add(BuildCard(c, right, new Vector2(right ? -20f : 20f, y), c.IsHuman ? new Vector2(420f, 100f) : size));
            }
        }

        Card BuildCard(SimCharacter c, bool right, Vector2 pos, Vector2 size)
        {
            var card = new Card { RightSide = right };
            var team = c.IsHuman ? Orange : Cyan;
            float side = right ? -1f : 1f;           // +1: content flows left→right
            var anchor = new Vector2(right ? 1f : 0f, 1f);

            var rootRt = UiHelpers.CreatePanel(cardLayer, "Card_" + c.Index, new Color(0.04f, 0.05f, 0.09f, 0.82f));
            rootRt.anchorMin = rootRt.anchorMax = rootRt.pivot = anchor;
            rootRt.anchoredPosition = pos;
            rootRt.sizeDelta = size;
            card.Root = rootRt;
            card.Frame = rootRt.GetComponent<Image>();

            // Team accent stripe on the outer edge.
            var accent = UiHelpers.CreatePanel(rootRt, "Accent", team);
            accent.anchorMin = new Vector2(right ? 1f : 0f, 0f);
            accent.anchorMax = new Vector2(right ? 1f : 0f, 1f);
            accent.pivot = new Vector2(right ? 1f : 0f, 0.5f);
            accent.sizeDelta = new Vector2(7f, 0f);
            card.Accent = accent.GetComponent<Image>();

            // Character badge: coloured disc with the initial.
            float badgeSize = size.y - 22f;
            var badge = UiHelpers.CreatePanel(rootRt, "Badge", c.Def.Color);
            badge.anchorMin = badge.anchorMax = badge.pivot = new Vector2(right ? 1f : 0f, 0.5f);
            badge.anchoredPosition = new Vector2(side * 18f, 0f);
            badge.sizeDelta = new Vector2(badgeSize, badgeSize);
            card.Badge = badge.GetComponent<Image>();
            card.Badge.sprite = UiHelpers.Circle();
            card.Initial = UiHelpers.CreateText(badge, "Initial", c.Def.Name.Substring(0, 1), (int)(badgeSize * 0.6f),
                TextAnchor.MiddleCenter, new Color(0.03f, 0.04f, 0.08f));
            card.Initial.fontStyle = FontStyle.BoldAndItalic;
            Stretch(card.Initial.rectTransform);

            float textX = 18f + badgeSize + 14f;
            var textAnchor = right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            card.Name = UiHelpers.CreateText(rootRt, "Name", c.Def.Name.ToUpperInvariant(), size.y > 90f ? 36 : 30, textAnchor, Color.white);
            card.Name.fontStyle = FontStyle.BoldAndItalic;
            UiHelpers.Punch(card.Name, 2.5f);
            Place(card.Name.rectTransform, new Vector2(right ? 1f : 0f, 1f), new Vector2(side * textX, -6f), new Vector2(240f, 44f),
                new Vector2(right ? 1f : 0f, 1f));

            string sub = c.IsHuman ? "YOU" : BotTitle(c);
            card.Sub = UiHelpers.CreateText(rootRt, "Sub", sub, 17, textAnchor, team);
            card.Sub.fontStyle = FontStyle.Bold;
            Place(card.Sub.rectTransform, new Vector2(right ? 1f : 0f, 1f), new Vector2(side * textX, size.y > 90f ? -46f : -40f),
                new Vector2(240f, 24f), new Vector2(right ? 1f : 0f, 1f));

            // Round-win pips.
            card.PipRow = new GameObject("Pips", typeof(RectTransform)).GetComponent<RectTransform>();
            card.PipRow.SetParent(rootRt, false);
            Place(card.PipRow, new Vector2(right ? 1f : 0f, 0f), new Vector2(side * textX, 12f), new Vector2(240f, 18f),
                new Vector2(right ? 1f : 0f, 0f));

            // Bomb icon on the inner end of the card (shown on the holder).
            card.BombIcon = UiHelpers.CreatePanel(rootRt, "Bomb", Color.white).GetComponent<Image>();
            card.BombIcon.sprite = bombSprite;
            card.BombIcon.preserveAspect = true;
            Place(card.BombIcon.rectTransform, new Vector2(right ? 0f : 1f, 0.5f), new Vector2(-side * 14f, 0f),
                new Vector2(size.y - 30f, size.y - 30f), new Vector2(right ? 0f : 1f, 0.5f));

            foreach (var g in rootRt.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            return card;
        }

        /// <summary>"WHELM" in a duel; with several bots, their personality name so same-character bots stay distinct.</summary>
        string ShortName(SimCharacter c)
        {
            var sim = match.CurrentSim;
            if (sim == null || sim.Characters.Length <= 2) return c.Def.Name.ToUpperInvariant();
            string n = c.DisplayName ?? c.Def.Name;
            int paren = n.IndexOf(" (");
            return (paren > 0 ? n.Substring(0, paren) : n).ToUpperInvariant();
        }

        static string BotTitle(SimCharacter c)
        {
            // DisplayName is "Aggressive (Whelm)": show the personality as the bot's subtitle.
            string n = c.DisplayName ?? "";
            int paren = n.IndexOf(" (");
            return (paren > 0 ? n.Substring(0, paren) : "BOT").ToUpperInvariant() + " BOT";
        }

        void UpdateCards(ArenaSim sim)
        {
            if (cardsForSim != sim || cards.Count != sim.Characters.Length) RebuildCards(sim);
            int pipCount = Mathf.Max(Rules.RoundsPerMatch, match.CurrentRound);
            int best = 0;
            for (int i = 0; i < sim.Characters.Length; i++) best = Mathf.Max(best, match.Scores[i]);

            for (int i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                var c = sim.Characters[i];
                int score = match.Scores[i];

                while (card.Pips.Count < pipCount)
                {
                    var pip = UiHelpers.CreatePanel(card.PipRow, "Pip", Color.white);
                    float x = card.Pips.Count * 24f;
                    Place(pip, new Vector2(card.RightSide ? 1f : 0f, 0.5f), new Vector2(card.RightSide ? -x : x, 0f),
                        new Vector2(18f, 18f), new Vector2(card.RightSide ? 1f : 0f, 0.5f));
                    var img = pip.GetComponent<Image>();
                    img.sprite = UiHelpers.Circle();
                    img.raycastTarget = false;
                    card.Pips.Add(img);
                }
                for (int p = 0; p < card.Pips.Count; p++)
                    card.Pips[p].color = p < score ? Gold : new Color(1f, 1f, 1f, 0.16f);

                card.Name.color = score > 0 && score == best ? Gold : Color.white;

                bool holder = c.HasBomb && sim.Live;
                card.BombIcon.enabled = holder;
                float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f);
                if (holder) card.BombIcon.rectTransform.localScale = Vector3.one * (1f + 0.12f * k);
                card.Frame.color = holder
                    ? Color.Lerp(new Color(0.35f, 0.05f, 0.04f, 0.9f), new Color(0.55f, 0.08f, 0.05f, 0.9f), k)
                    : new Color(0.04f, 0.05f, 0.09f, 0.82f);
            }
        }

        // =====================================================================
        // Per frame
        // =====================================================================

        void Update()
        {
            if (match == null || !canvas.enabled) return;
            float dt = Time.unscaledDeltaTime;

#if ENABLE_INPUT_SYSTEM
            // F2: switch ability icons between the smooth and pixel-art sets.
            if (Keyboard.current != null && Keyboard.current.f2Key.wasPressedThisFrame)
                AbilityIcons.ToggleStyle();
#endif

            if (match.IsPaused)
            {
                // Freeze clock jitter and banner/alert animations while the pause menu is open,
                // while still letting F2 / Pause Menu icon style changes refresh ability icons.
                clockText.rectTransform.anchoredPosition = new Vector2(0f, -38f);
                if (match.HumanCharacter != null && shownStyle != AbilityIcons.Style)
                    UpdateAbilitySlots(match.HumanCharacter);
                return;
            }

            if (match.State == MatchState.ParallelTraining)
            {
                roundText.text = "FAST TRAINING";
                clockText.text = "x" + Time.timeScale.ToString("0");
                clockText.color = Color.white;
                bombLine.text = $"Arena 1 of {match.TrainingArenaCount}  |  {match.TrainingAgentCount} bots  (3 independent PPO policies)";
                bombLineIcon.enabled = false;
                fuseFill.transform.parent.gameObject.SetActive(false);
                cardLayer.gameObject.SetActive(false);
                abilityBar.SetActive(false);
                blindOverlay.enabled = false;
                SetBombAlert(false, 0f, dt);
                return;
            }
            cardLayer.gameObject.SetActive(true);
            fuseFill.transform.parent.gameObject.SetActive(true);

            var sim = match.CurrentSim;
            if (sim == null) return;

            UpdateClock(sim, dt);
            UpdateCards(sim);

            var human = match.HumanCharacter;
            abilityBar.SetActive(human != null);
            blindOverlay.enabled = human != null && human.IsBlind;
            SetBombAlert(human != null && human.HasBomb && sim.Live, 1f - sim.TimeFraction, dt);
            if (human != null) UpdateAbilitySlots(human);

            UpdateIntro(dt);
            UpdateBanner(dt);
        }

        void UpdateClock(ArenaSim sim, float dt)
        {
            roundText.text = match.CurrentRound >= Rules.RoundsPerMatch && match.CurrentRound > 0
                ? (match.CurrentRound > Rules.RoundsPerMatch ? "SUDDEN DEATH" : "FINAL ROUND")
                : $"ROUND {match.CurrentRound} / {Rules.RoundsPerMatch}";

            float t = Mathf.Max(0f, sim.RemainingTime);
            bool urgent = t <= 10f && sim.Live;
            clockText.text = urgent ? t.ToString("0.0") : Mathf.CeilToInt(t).ToString();
            int second = Mathf.CeilToInt(t);
            if (urgent && second != lastClockSecond) clockPop = 1f;
            lastClockSecond = second;
            clockPop = Mathf.MoveTowards(clockPop, 0f, dt * 3f);
            clockText.color = urgent ? Color.Lerp(Danger, Color.white, 0.35f * clockPop) : Color.white;
            float shake = urgent ? 2.5f + 4f * clockPop : 0f;
            clockText.rectTransform.anchoredPosition = new Vector2(0f, -38f) + Random.insideUnitCircle * shake;
            clockText.rectTransform.localScale = Vector3.one * (1f + 0.22f * clockPop * clockPop);

            float frac = sim.TimeFraction;
            fuseFill.fillAmount = frac;
            fuseFill.color = frac > 0.5f ? Color.Lerp(Orange, Gold, (frac - 0.5f) * 2f) : Color.Lerp(Danger, Orange, frac * 2f);

            var holder = sim.BombHolder;
            // When you hold it, the big alert below the clock says so instead.
            bool show = holder != null && sim.Live && !holder.IsHuman;
            bombLineIcon.enabled = show;
            bombLine.text = show ? ShortName(holder) + " HAS THE BOMB" : "";
            bombLine.supportRichText = true;
        }

        void SetBombAlert(bool on, float progress, float dt)
        {
            if (!on)
            {
                bombEdge.color = new Color(1f, 0.12f, 0.05f, Mathf.MoveTowards(bombEdge.color.a, 0f, dt * 3f));
                bombEdge.enabled = bombEdge.color.a > 0.001f;
                alertText.gameObject.SetActive(false);
                return;
            }
            // Pulse like the bomb's own flashing: from ~1 per second to ~8 per second near the end.
            float interval = Mathf.Lerp(1.0f, 0.12f, progress * progress);
            bombPulsePhase += dt / interval;
            float pulse = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(bombPulsePhase * Mathf.PI * 2f), 2f);
            // Subtle at first, ramping up steeply so the last seconds stay at full intensity.
            float alpha = Mathf.Lerp(0.07f, 0.75f, Mathf.Pow(progress, 2.5f)) * (0.35f + 0.65f * pulse);
            bombEdge.enabled = true;
            bombEdge.color = new Color(1f, 0.12f, 0.05f, alpha);
            alertText.gameObject.SetActive(introTimer < 0f);
            alertText.rectTransform.localScale = Vector3.one * (1f + 0.06f * pulse);
            alertText.color = Color.Lerp(Danger, Color.white, 0.3f * pulse);
        }

        void UpdateAbilitySlots(SimCharacter human)
        {
            if (shownDef != human.Def || shownStyle != AbilityIcons.Style)
            {
                shownDef = human.Def;
                shownStyle = AbilityIcons.Style;
                for (int i = 0; i < 3; i++)
                {
                    var ab = human.Def.Abilities[i];
                    slots[i].Icon.sprite = AbilityIcons.Get(ab.Kind);
                    slots[i].NameText.text = ab.Name;
                    slots[i].WasReady = true;
                    slots[i].PopTime = 0f;
                }
            }

            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < 3; i++)
            {
                var ui = slots[i];
                bool ready = human.AbilityReady(i);
                if (ready && !ui.WasReady) ui.PopTime = PopDuration;   // just came off cooldown
                ui.WasReady = ready;

                ui.CooldownSweep.fillAmount = ready ? 0f : 1f - human.CooldownProgress(i);
                ui.Icon.color = ready ? Color.white : IconCooldownTint;
                ui.Frame.color = ready ? FrameReady : FrameCooldown;

                if (ready)
                {
                    ui.CooldownText.text = "";
                }
                else
                {
                    float cd = human.Cooldown[i];
                    ui.CooldownText.text = cd < 1f ? cd.ToString("0.0") : Mathf.CeilToInt(cd).ToString();
                }

                ui.PopTime = Mathf.Max(0f, ui.PopTime - dt);
                float k = ui.PopTime / PopDuration;                       // 1 -> 0
                ui.Root.localScale = Vector3.one * (1f + 0.14f * Mathf.Sin(k * Mathf.PI));
                ui.ReadyFlash.color = new Color(1f, 1f, 1f, 0.65f * k);
            }
        }

        // ------------------------------------------------------------------ banners

        void StartIntro(int round)
        {
            introTimer = 0f;
            introText.gameObject.SetActive(true);
            introText.text = round > Rules.RoundsPerMatch ? "SUDDEN DEATH" : round == Rules.RoundsPerMatch ? "FINAL ROUND" : "ROUND " + round;
            introText.color = Gold;
            introText.fontSize = 150;
            Play(tickClip, 0.8f);
        }

        void UpdateIntro(float dt)
        {
            if (introTimer < 0f) return;
            float before = introTimer;
            introTimer += dt;
            var rt = introText.rectTransform;

            if (introTimer < IntroRoundTime)
            {
                // "ROUND n" slides in from the left and settles.
                float k = Mathf.Clamp01(introTimer / 0.2f);
                float ease = 1f - (1f - k) * (1f - k);
                rt.anchoredPosition = new Vector2(Mathf.Lerp(-600f, 0f, ease), 60f);
                rt.localScale = Vector3.one;
                SetAlpha(introText, Mathf.Clamp01(introTimer / 0.12f));
                return;
            }
            if (before < IntroRoundTime)
            {
                introText.text = "FIGHT!";
                introText.color = new Color(1f, 0.35f, 0.15f);
                introText.fontSize = 190;
                Play(fightClip, 0.55f);
            }
            float f = introTimer - IntroRoundTime;
            if (f < IntroFightTime)
            {
                float k = Mathf.Clamp01(f / 0.16f);
                rt.localScale = Vector3.one * Mathf.Lerp(2.8f, 1f, 1f - (1f - k) * (1f - k));
                float shake = Mathf.Max(0f, 0.3f - f) * 40f;
                rt.anchoredPosition = new Vector2(0f, 60f) + Random.insideUnitCircle * shake;
                SetAlpha(introText, f > IntroFightTime - 0.2f ? (IntroFightTime - f) / 0.2f : 1f);
                return;
            }
            introTimer = -1f;
            introText.gameObject.SetActive(false);
        }

        void UpdateBanner(float dt)
        {
            if (bannerTimer < 0f) return;
            bannerTimer += dt;
            float k = Mathf.Clamp01(bannerTimer / 0.15f);
            bannerText.rectTransform.localScale = Vector3.one * Mathf.Lerp(3f, 1f, 1f - (1f - k) * (1f - k));
            float shake = Mathf.Max(0f, 0.4f - bannerTimer) * 50f;
            bannerText.rectTransform.anchoredPosition = new Vector2(0f, 90f) + Random.insideUnitCircle * shake;
            float sub = Mathf.Clamp01((bannerTimer - 0.25f) / 0.2f);
            SetAlpha(bannerSub, sub);
            bannerSub.rectTransform.anchoredPosition = new Vector2(0f, Mathf.Lerp(-50f, -20f, sub));
        }

        void HideBanners()
        {
            bannerTimer = -1f;
            bannerText.gameObject.SetActive(false);
            bannerSub.gameObject.SetActive(false);
        }

        void Play(AudioClip clip, float volume)
        {
            if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, volume);
        }

        // =====================================================================
        // Match events
        // =====================================================================

        void OnStateChanged(MatchState state)
        {
            bool visible = state == MatchState.Playing || state == MatchState.RoundEnd ||
                           state == MatchState.MatchEnd || state == MatchState.ParallelTraining;
            canvas.enabled = visible;
            if (state == MatchState.Playing || state == MatchState.ParallelTraining)
            {
                HideBanners();
                resultPanel.SetActive(false);
            }
            if (state == MatchState.Playing) StartIntro(match.CurrentRound);
            if (!visible)
            {
                introTimer = -1f;
                introText.gameObject.SetActive(false);
                HideBanners();
            }
        }

        void OnStatusChanged(string msg)
        {
            if (statusBadge != null) statusBadge.text = msg;
        }

        void OnRoundEnded(int loserIndex)
        {
            var sim = match.CurrentSim;
            var loser = sim != null && loserIndex >= 0 && loserIndex < sim.Characters.Length ? sim.Characters[loserIndex] : null;
            introTimer = -1f;
            introText.gameObject.SetActive(false);

            bannerText.text = "BOOM!";
            bannerText.gameObject.SetActive(true);
            bannerSub.gameObject.SetActive(true);
            bannerSub.text = loser == null ? "Nobody exploded"
                : loser.IsHuman ? "<color=#FF4A30>YOU</color> EXPLODED!  <size=28>everyone else scores</size>"
                : ShortName(loser) + " EXPLODED!  <size=28>" + (sim.Characters.Length > 2 ? "everyone else scores" : "you score") + "</size>";
            bannerSub.supportRichText = true;
            SetAlpha(bannerSub, 0f);
            bannerTimer = 0f;
        }

        void OnMatchWon(SimCharacter winner)
        {
            HideBanners();
            var sim = match.CurrentSim;
            if (winner == null) { resultTitle.text = "DRAW!"; resultTitle.color = Gold; resultSub.text = ""; }
            else if (winner.IsHuman) { resultTitle.text = "VICTORY!"; resultTitle.color = Gold; resultSub.text = "You win the match as " + winner.Def.Name; }
            else { resultTitle.text = "DEFEAT"; resultTitle.color = Danger; resultSub.text = winner.DisplayName + " wins the match"; }

            // Final standings, best first.
            var order = new List<int>();
            for (int i = 0; i < sim.Characters.Length; i++) order.Add(i);
            order.Sort((a, b) => match.Scores[b].CompareTo(match.Scores[a]));
            var sb = new System.Text.StringBuilder();
            foreach (int i in order)
            {
                var c = sim.Characters[i];
                string name = c.IsHuman ? "<color=#FF9E38>YOU (" + c.Def.Name + ")</color>" : c.DisplayName;
                sb.Append(name).Append("   <color=#FFCC33>").Append(new string('I', match.Scores[i])).Append("</color>  ")
                  .Append(match.Scores[i]).Append('\n');
            }
            resultStandings.text = sb.ToString();
            resultPanel.SetActive(true);
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        static Text Txt(Transform parent, string name, string text, int size, Vector2 pos, Vector2 box, Color color, FontStyle style)
        {
            var t = UiHelpers.CreateText(parent, name, text, size, TextAnchor.MiddleCenter, color);
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.raycastTarget = false;
            Place(t.rectTransform, new Vector2(0.5f, 1f), pos, box);
            return t;
        }

        static Text BigText(Transform parent, string name, int size, Vector2 pos, Color color)
        {
            var t = UiHelpers.CreateText(parent, name, "", size, TextAnchor.MiddleCenter, color);
            t.fontStyle = FontStyle.BoldAndItalic;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.supportRichText = true;
            t.raycastTarget = false;
            Place(t.rectTransform, new Vector2(0.5f, 0.5f), pos, new Vector2(1600f, size * 1.4f));
            UiHelpers.Punch(t, Mathf.Clamp(size / 30f, 2f, 6f));
            return t;
        }

        static RawImage FullScreenRaw(Transform parent, string name, Texture tex, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<RawImage>();
            img.texture = tex;
            img.color = color;
            img.raycastTarget = false;
            Stretch(img.rectTransform);
            img.enabled = false;
            return img;
        }

        static void Band(Transform parent, string name, bool top, float height, float alpha)
        {
            var band = UiHelpers.CreatePanel(parent, name, new Color(0.01f, 0.015f, 0.035f, alpha));
            float y = top ? 1f : 0f;
            band.anchorMin = new Vector2(0f, y);
            band.anchorMax = new Vector2(1f, y);
            band.pivot = new Vector2(0.5f, y);
            band.sizeDelta = new Vector2(0f, height);
            var img = band.GetComponent<Image>();
            img.sprite = UiHelpers.VerticalGradient(top);
            img.raycastTarget = false;
        }

        static void SetAlpha(Graphic g, float a)
        {
            var c = g.color;
            c.a = a;
            g.color = c;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot ?? new Vector2(0.5f, anchor.y);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        static void Stretch(RectTransform r, float padX = 0f, float padY = 0f)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(padX, padY);
            r.offsetMax = new Vector2(-padX, -padY);
        }
    }
}
