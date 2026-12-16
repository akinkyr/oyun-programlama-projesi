using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using BombTag.Sim;

namespace BombTag.Game
{
    /// <summary>
    /// Presentation layer for one <see cref="ArenaSim"/>. Renders the arena (via <see cref="ArenaDressing"/>),
    /// characters and bomb indicator; skill VFX (projectiles, walls, impacts, status effects) are
    /// delegated to <see cref="SkillVfxView"/>.
    /// </summary>
    public sealed class ArenaView : MonoBehaviour
    {
        sealed class CharVisual
        {
            public Transform Root;
            public Renderer BodyRenderer;
            public Material OpaqueMat;
            public Material GhostMat;
            public BombVisual Bomb;
            public Canvas Nameplate;
            public Text NameText;
            public Color BaseColor;
            public bool ShowingGhost;

            // Animated model. Null when the character is still drawn as a capsule.
            public CharacterModel Model;
            /// <summary>Set when this character was stunned by receiving the bomb (not by a dash recovery).</summary>
            public bool TagFrozen;
        }

        const string ModelResourcePrefix = "Characters/";   // + CharacterDef.Id
        /// <summary>Loaded model prefab per character id (null = none, character stays a capsule).</summary>
        static readonly Dictionary<string, GameObject> modelPrefabs = new Dictionary<string, GameObject>();

        ArenaSim sim;
        CharVisual[] charVisuals;
        Transform dynamicRoot;
        BombAudio bombAudio;
        AbilityAudio abilityAudio;
        VoicePlayer voices;
        bool lastSecondSaid;
        SkillVfxView skillVfx;
        static readonly Color NameplateYou = new Color(1f, 0.62f, 0.22f);
        static readonly Color NameplateBot = new Color(0.45f, 0.9f, 1f);
        static readonly Color NameplateBomb = new Color(1f, 0.25f, 0.18f);

        /// <summary>Volume of other characters' ability sounds relative to the player's own.</summary>
        const float OtherCharacterVolume = 0.55f;
        /// <summary>Signature-ability voice lines only kick in during the last this-many seconds of a round.</summary>
        const float AbilityVoiceWindow = 25f;
        /// <summary>"Last second" line: said when this much time is left.</summary>
        const float LastSecondVoiceTime = 0.5f;

        /// <summary>Play bomb bips / BOOM and ability sounds. Off by default (e.g. the fast training view stays silent).</summary>
        public bool AudioEnabled;

        public void Bind(ArenaSim arena)
        {
            Unbind();
            sim = arena;
            if (sim == null) return;

            sim.AbilityImpact += OnAbilityImpact;
            sim.Tagged += OnTagged;
            sim.AbilityCast += OnAbilityCast;
            sim.RoundEnded += OnRoundEnded;

            if (bombAudio == null) bombAudio = gameObject.AddComponent<BombAudio>();
            if (abilityAudio == null) abilityAudio = gameObject.AddComponent<AbilityAudio>();
            if (voices == null) voices = gameObject.AddComponent<VoicePlayer>();
            lastSecondSaid = false;

            BuildStaticGeometry();
            dynamicRoot = new GameObject("Dynamic").transform;
            dynamicRoot.SetParent(transform, false);
            BuildCharacterVisuals();

            if (skillVfx == null)
            {
                skillVfx = gameObject.AddComponent<SkillVfxView>();
                skillVfx.WallExpired += OnWallExpired;
            }
            var roots = new Transform[charVisuals.Length];
            for (int i = 0; i < roots.Length; i++) roots[i] = charVisuals[i].Root;
            skillVfx.CameraShakeEnabled = AudioEnabled;   // real matches only, like the audio
            skillVfx.Bind(sim, dynamicRoot, roots);
            SyncNow();
        }

        public void Unbind()
        {
            if (sim != null)
            {
                sim.AbilityImpact -= OnAbilityImpact;
                sim.Tagged -= OnTagged;
                sim.AbilityCast -= OnAbilityCast;
                sim.RoundEnded -= OnRoundEnded;
                sim = null;
            }
            if (bombAudio != null) bombAudio.StopAll();
            if (abilityAudio != null) abilityAudio.StopAll();
            if (voices != null) voices.StopAll();
            if (skillVfx != null) skillVfx.Unbind();
            if (charVisuals != null)
            {
                for (int i = 0; i < charVisuals.Length; i++)
                {
                    var v = charVisuals[i];
                    if (v == null) continue;
                    if (v.Bomb != null) v.Bomb.Flashed -= OnBombFlashed;
                    if (v.OpaqueMat != null) Destroy(v.OpaqueMat);
                    if (v.GhostMat != null) Destroy(v.GhostMat);
                }
                charVisuals = null;
            }
            dynamicRoot = null;
            for (int i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);
        }

        public void ResetForNewRound()
        {
            lastSecondSaid = false;
            if (bombAudio != null) bombAudio.StopAll();
            if (abilityAudio != null) abilityAudio.StopAll();
            if (voices != null) voices.StopAll();
            if (charVisuals != null && sim != null)
            {
                for (int i = 0; i < charVisuals.Length && i < sim.Characters.Length; i++)
                {
                    var v = charVisuals[i];
                    if (v == null) continue;
                    v.TagFrozen = false;
                    v.Model?.ResetState();
                    if (sim.Characters[i].HasBomb && v.Bomb != null)
                        v.Bomb.ResetFuse();
                }
                SyncNow();
            }
        }

        void OnDestroy()
        {
            if (skillVfx != null) skillVfx.WallExpired -= OnWallExpired;
            Unbind();
        }

        void BuildStaticGeometry()
        {
            // Same boxes as the sim (collisions are untouched); ArenaDressing only decides how they look.
            ArenaDressing.Build(transform, sim.StaticBoxes, Rules.ArenaHalfSize);
        }

        void BuildCharacterVisuals()
        {
            charVisuals = new CharVisual[sim.Characters.Length];
            for (int i = 0; i < sim.Characters.Length; i++)
            {
                var c = sim.Characters[i];
                var root = new GameObject("Char_" + i).transform;
                root.SetParent(dynamicRoot, false);

                var body = VisualUtils.CreatePrimitive(
                    PrimitiveType.Capsule, "Body",
                    new Vector3(0f, 0.9f, 0f), new Vector3(0.8f, 0.9f, 0.8f),
                    c.Def.Color, root, unlit: false, transparent: false, castShadows: true);
                var bodyRenderer = body.GetComponent<Renderer>();
                var opaqueMat = bodyRenderer.sharedMaterial;
                var ghostMat = VisualUtils.CreateMaterial(
                    new Color(c.Def.Color.r, c.Def.Color.g, c.Def.Color.b, 0.32f),
                    unlit: false, transparent: true);

                var visor = VisualUtils.CreatePrimitive(
                    PrimitiveType.Cube, "Visor",
                    new Vector3(0f, 1.35f, 0.36f), new Vector3(0.44f, 0.18f, 0.2f),
                    Color.white, root, unlit: true);

                var bomb = BombVisual.Create(root, new Vector3(0f, 2.35f, 0f));
                bomb.Flashed += OnBombFlashed;


                var (npCanvas, npText) = CreateNameplate(root, c.DisplayName ?? c.Def.Name);

                charVisuals[i] = new CharVisual
                {
                    Root = root,
                    BodyRenderer = bodyRenderer,
                    OpaqueMat = opaqueMat,
                    GhostMat = ghostMat,
                    Bomb = bomb,
                    Nameplate = npCanvas,
                    NameText = npText,
                    BaseColor = c.Def.Color
                };

                AttachCharacterModel(charVisuals[i], c, root, bodyRenderer, visor.GetComponent<Renderer>());
            }
        }

        /// <summary>
        /// Puts the character's animated model (Resources/Characters/&lt;Id&gt;.prefab) under the character root.
        /// The capsule GameObject stays; only its mesh (and the visor) are hidden. Collision is the sim's
        /// circle, which is unaffected. Without a model the character stays a capsule.
        /// </summary>
        void AttachCharacterModel(CharVisual v, SimCharacter c, Transform root, Renderer body, Renderer visor)
        {
            string id = c.Def.Id;
            if (!modelPrefabs.TryGetValue(id, out var prefab))
            {
                prefab = Resources.Load<GameObject>(ModelResourcePrefix + id);
                modelPrefabs[id] = prefab;
                if (prefab == null)
                    Debug.LogWarning("[ArenaView] Resources/" + ModelResourcePrefix + id + " not found; " + id + " stays a capsule.");
            }
            if (prefab == null) return;

            var go = Instantiate(prefab, root, false);
            var model = go.GetComponent<CharacterModel>();
            if (model == null)
            {
                Debug.LogWarning("[ArenaView] " + prefab.name + " has no CharacterModel component.");
                Destroy(go);
                return;
            }
            model.name = "Model";
            body.enabled = false;
            if (visor != null) visor.enabled = false;

            v.Model = model;
            model.Bind(sim, c, () => v.TagFrozen);
        }

        void OnAbilityCast(int casterIndex, int slot, bool ok)
        {
            if (charVisuals == null || casterIndex < 0 || casterIndex >= charVisuals.Length) return;
            var c = sim.Characters[casterIndex];
            if (slot < 0 || slot >= c.Def.Abilities.Length) return;
            var kind = c.Def.Abilities[slot].Kind;

            if (AudioEnabled && abilityAudio != null)
            {
                if (!ok)
                {
                    if (c.IsHuman) abilityAudio.PlayDenied();
                }
                else if (CanHear(c))
                {
                    abilityAudio.PlayCast(kind, PanFor(c.Position), c.IsHuman ? 1f : OtherCharacterVolume);
                    // Signature line (Ghast's Lurch, Whelm's Vortex) on top of the cast sound, late in the round.
                    if ((kind == AbilityKind.Lurch || kind == AbilityKind.Quake) && sim.RemainingTime <= AbilityVoiceWindow)
                        Say(c, VoiceCategory.Ability);
                }
            }

            if (!ok) return;
            charVisuals[casterIndex].Model?.OnAbilityCast(kind);
        }

        SimCharacter FindViewer()
        {
            for (int i = 0; i < sim.Characters.Length; i++)
                if (sim.Characters[i].IsHuman) return sim.Characters[i];
            return null;
        }

        /// <summary>Characters hidden from the player stay silent too (e.g. a Ghost sneaking up).</summary>
        bool CanHear(SimCharacter c)
        {
            var viewer = FindViewer();
            return viewer == null || c.IsHuman || viewer.CanSee(c);
        }

        /// <summary>Stereo pan from where the sound happens relative to the player (or the arena centre).</summary>
        float PanFor(Vector2 point)
        {
            var viewer = FindViewer();
            float dx = point.x - (viewer != null ? viewer.Position.x : 0f);
            return Mathf.Clamp(dx / Rules.ArenaHalfSize, -1f, 1f) * 0.6f;
        }

        void OnBombFlashed(float progress)
        {
            if (AudioEnabled && bombAudio != null) bombAudio.PlayBip(progress);
        }

        void OnRoundEnded(int loserIndex)
        {
            if (!AudioEnabled) return;
            if (abilityAudio != null) abilityAudio.StopAll();   // let the BOOM have the stage
            if (bombAudio != null) bombAudio.PlayBoom();
            // The one who exploded screams, even if hidden (the BOOM reveals everyone anyway).
            if (loserIndex >= 0 && loserIndex < sim.Characters.Length)
                Say(sim.Characters[loserIndex], VoiceCategory.Death, ignoreHearing: true);
        }

        void OnTagged(int fromIndex, int toIndex)
        {
            if (charVisuals == null || toIndex < 0 || toIndex >= charVisuals.Length) return;
            // The receiver is rooted unless it was mid-dash (unstoppable).
            if (sim.Characters[toIndex].IsRooted) charVisuals[toIndex].TagFrozen = true;

            // The passer taunts: 50% chance at the start of the round, rising to 100% as the fuse runs out.
            if (AudioEnabled && sim.Live && fromIndex >= 0 && fromIndex < sim.Characters.Length)
            {
                float chance = Mathf.Lerp(0.5f, 1f, 1f - sim.TimeFraction);
                if (Random.value < chance) Say(sim.Characters[fromIndex], VoiceCategory.BombPass);
            }
        }

        /// <summary>A fighter says a random line of the category, panned and (for bots) quieter like their ability sounds.</summary>
        bool Say(SimCharacter c, VoiceCategory category, bool ignoreHearing = false)
        {
            if (!AudioEnabled || voices == null || c == null) return false;
            if (!ignoreHearing && !CanHear(c)) return false;
            return voices.Say(c.Index, c.Def.Id, category, PanFor(c.Position), c.IsHuman ? 1f : OtherCharacterVolume);
        }

        /// <summary>At 0.5 s left, one random fighter without the bomb says their last-second line (once per round).</summary>
        void UpdateLastSecondVoice()
        {
            if (!sim.Live || sim.RemainingTime > LastSecondVoiceTime)
            {
                if (sim.Live) lastSecondSaid = false;   // new round started
                return;
            }
            if (lastSecondSaid) return;
            lastSecondSaid = true;

            int count = 0, pick = -1;
            for (int i = 0; i < sim.Characters.Length; i++)
            {
                if (sim.Characters[i].HasBomb) continue;
                count++;
                if (Random.Range(0, count) == 0) pick = i;   // reservoir pick: uniform among non-holders
            }
            if (pick >= 0) Say(sim.Characters[pick], VoiceCategory.LastSecond, ignoreHearing: true);
        }

        static (Canvas, Text) CreateNameplate(Transform parent, string label)
        {
            var go = new GameObject("Nameplate");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 2.95f, 0f);
            go.transform.localScale = Vector3.one * 0.01f;

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(280f, 60f);

            var text = go.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 28;
            text.fontStyle = FontStyle.BoldAndItalic;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.text = label;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            // Thick dark outline, same look as the menu / HUD text.
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0.02f, 0.02f, 0.05f, 0.95f);
            outline.effectDistance = new Vector2(2.5f, -2.5f);
            return (canvas, text);
        }

        void Update()
        {
            if (sim == null) return;
            SyncNow();
            if (AudioEnabled) UpdateLastSecondVoice();
            skillVfx.Tick(Time.deltaTime);
        }

        void SyncNow()
        {
            var cam = Camera.main;
            SimCharacter viewer = null;
            for (int i = 0; i < sim.Characters.Length; i++)
                if (sim.Characters[i].IsHuman) { viewer = sim.Characters[i]; break; }

            for (int i = 0; i < sim.Characters.Length; i++)
            {
                var c = sim.Characters[i];
                var v = charVisuals[i];
                v.Root.localPosition = new Vector3(c.Position.x, 0f, c.Position.y);
                if (c.Facing.sqrMagnitude > 0.001f)
                    v.Root.localRotation = Quaternion.LookRotation(new Vector3(c.Facing.x, 0f, c.Facing.y), Vector3.up);

                if (v.TagFrozen && !c.IsRooted) v.TagFrozen = false;

                // The bomb only exists while the round is live (after the BOOM it's gone). It keeps
                // ticking (and bipping) even when its holder is hidden from the human player.
                bool showBomb = c.HasBomb && sim.Live;
                if (v.Bomb.gameObject.activeSelf != showBomb)
                {
                    v.Bomb.gameObject.SetActive(showBomb);
                    if (showBomb) v.Bomb.ResetFuse(); // new holder: flash + bip right away
                }
                if (showBomb) v.Bomb.Tick(1f - sim.TimeFraction, Time.deltaTime);

                bool hideFromHuman = viewer != null && !c.IsHuman && !viewer.CanSee(c);
                v.Root.gameObject.SetActive(!hideFromHuman);

                if (!hideFromHuman)
                {
                    Color col = c.Def.Color;
                    if (c.HasBomb) col = Color.Lerp(col, new Color(1f, 0.22f, 0.12f), 0.42f);
                    if (c.IsGhost != v.ShowingGhost)
                    {
                        v.ShowingGhost = c.IsGhost;
                        v.BodyRenderer.sharedMaterial = c.IsGhost ? v.GhostMat : v.OpaqueMat;
                        v.Model?.SetGhost(c.IsGhost);
                    }
                    col.a = c.IsGhost ? 0.32f : 1f;
                    VisualUtils.SetColor(v.BodyRenderer.sharedMaterial, col);

                    if (v.NameText != null)
                    {
                        // Team-coloured tags: you = orange "YOU", bots = cyan name, bomb holder = pulsing red.
                        v.NameText.text = c.IsHuman ? "YOU" : (c.DisplayName ?? c.Def.Name).ToUpperInvariant();
                        Color tag = c.IsHuman ? NameplateYou : NameplateBot;
                        float pulse = 1f;
                        if (c.HasBomb && sim.Live)
                        {
                            float k = 0.5f + 0.5f * Mathf.Sin(Time.time * 10f);
                            tag = Color.Lerp(NameplateBomb, Color.white, 0.25f * k);
                            pulse = 1.08f + 0.06f * k;
                        }
                        v.NameText.color = tag;
                        v.Nameplate.transform.localScale = Vector3.one * (0.01f * pulse);
                    }
                    if (cam != null && v.Nameplate != null)
                        v.Nameplate.transform.rotation = Quaternion.LookRotation(
                            v.Nameplate.transform.position - cam.transform.position);
                }
            }

        }

        void OnWallExpired(TempWall wall)
        {
            if (!AudioEnabled || abilityAudio == null) return;
            var owner = wall.Owner >= 0 && wall.Owner < sim.Characters.Length ? sim.Characters[wall.Owner] : null;
            abilityAudio.PlayWallExpire(PanFor(wall.Box.Center), owner != null && owner.IsHuman ? 1f : OtherCharacterVolume);
        }

        void OnAbilityImpact(int casterIndex, AbilityKind kind, int affected, Vector2 point)
        {
            if (dynamicRoot == null) return;
            // Visuals are handled by SkillVfxView. Slow / Vortex report their impact at cast time; their cast sound already covers it.
            if (AudioEnabled && abilityAudio != null && (kind == AbilityKind.Haunt || kind == AbilityKind.Wall))
            {
                bool own = casterIndex >= 0 && casterIndex < sim.Characters.Length && sim.Characters[casterIndex].IsHuman;
                abilityAudio.PlayImpact(kind, PanFor(point), own ? 1f : OtherCharacterVolume);
            }
        }
    }
}
