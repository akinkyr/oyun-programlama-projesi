using System;
using System.Collections.Generic;
using UnityEngine;
using BombTag.Sim;

namespace BombTag.Game
{
    /// <summary>
    /// Drives a character model's Animator from simulation state (presentation only, never touches the sim):
    ///  - Idle when still; "Run" blend tree (forward / backward / strafes) by move direction relative to facing
    ///  - InjuredRun while impaired (slowed, pulled by an enemy Vortex, and optionally blinded)
    ///  - Dive for the Lurch dash plus its recovery root (only if the controller has a Dive state)
    ///  - Upper-body casts (layer 1) when an ability listed in <see cref="casts"/> is used
    ///  - Frozen on the current frame while stunned after receiving the bomb
    /// Per-character settings are serialized on the model prefab (Resources/Characters/&lt;Id&gt;.prefab), so they
    /// can be tuned in the Inspector. Animation speeds and blend times live in the controller itself.
    /// </summary>
    public sealed class CharacterAnimator : MonoBehaviour
    {
        [Serializable]
        public struct CastBinding
        {
            [Tooltip("Ability that triggers this cast animation.")]
            public AbilityKind ability;
            [Tooltip("Which state on the UpperBody layer to play: 1 = Cast1, 2 = Cast2, 3 = Cast3 (the CastIndex parameter).")]
            public int castIndex;
            [Tooltip("How long the cast plays, in seconds. 0 = the clip's own length (normal speed). Bigger = slower.")]
            public float duration;
        }

        [Tooltip("Also play InjuredRun while blinded (in addition to slowed / pulled).")]
        [SerializeField] bool impairedWhenBlind;

        [Tooltip("Abilities that play an upper-body cast animation.")]
        [SerializeField] CastBinding[] casts = Array.Empty<CastBinding>();

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int RunDirId = Animator.StringToHash("RunDir");
        static readonly int RunRateId = Animator.StringToHash("RunRate");
        static readonly int MoveXId = Animator.StringToHash("MoveX");
        static readonly int MoveYId = Animator.StringToHash("MoveY");
        static readonly int InjuredId = Animator.StringToHash("Injured");
        static readonly int DivingId = Animator.StringToHash("Diving");
        static readonly int DiveSpeedId = Animator.StringToHash("DiveSpeed");
        static readonly int CastIndexId = Animator.StringToHash("CastIndex");
        static readonly int CastSpeedId = Animator.StringToHash("CastSpeed");

        const int CastLayer = 1;
        const float CastLayerFadeTime = 0.1f;

        ArenaSim sim;
        SimCharacter character;
        Func<bool> isTagFrozen;
        Animator animator;

        float smoothedSpeed;
        Vector2 localMove = Vector2.up;
        bool speedWasZero = true;

        float diveClipLength = 1f;
        bool wasDashing;
        bool diving;

        readonly Dictionary<int, float> castClipLength = new Dictionary<int, float>();
        int castIndex;
        float castRemaining;
        float castLayerWeight;
        float castSpeed = 1f;

        bool paramsChecked;
        readonly HashSet<int> existingParams = new HashSet<int>();

        /// <param name="tagFrozen">True while the character is stunned by receiving the bomb.</param>
        public void Bind(ArenaSim arena, SimCharacter c, Func<bool> tagFrozen)
        {
            sim = arena;
            character = c;
            isTagFrozen = tagFrozen;
            animator = GetComponentInChildren<Animator>(true);
            if (animator == null || animator.runtimeAnimatorController == null)
            {
                Debug.LogWarning("[CharacterAnimator] The " + c.Def.Id + " model has no Animator with a controller.");
                animator = null;
                return;
            }

            // Clip lengths, used to fit the dive to the dash and each cast to its duration.
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
            {
                if (clip == null) continue;
                if (clip.name == "Dive") diveClipLength = clip.length;
                else if (clip.name.StartsWith("Cast") && int.TryParse(clip.name.Substring(4), out int index))
                    castClipLength[index] = clip.length;
            }
        }

        /// <summary>Called when this character successfully casts an ability.</summary>
        public void OnAbilityCast(AbilityKind kind)
        {
            foreach (var cast in casts)
            {
                if (cast.ability != kind) continue;
                float clipLength = castClipLength.TryGetValue(cast.castIndex, out var len) ? len : 1f;
                float duration = cast.duration > 0f ? cast.duration : clipLength;
                castIndex = cast.castIndex;
                castRemaining = duration;
                castSpeed = Mathf.Clamp(clipLength / duration, 0.1f, 10f);
                return;
            }
        }

        public void ResetState()
        {
            smoothedSpeed = 0f;
            speedWasZero = true;
            wasDashing = false;
            diving = false;
            castIndex = 0;
            castRemaining = 0f;
            castLayerWeight = 0f;
            if (animator != null && animator.isActiveAndEnabled && animator.isInitialized)
            {
                animator.speed = 1f;
                if (paramsChecked)
                {
                    SetFloat(SpeedId, 0f);
                    SetBool(DivingId, false);
                    SetBool(InjuredId, false);
                    SetInt(CastIndexId, 0);
                }
                if (animator.layerCount > CastLayer)
                    animator.SetLayerWeight(CastLayer, 0f);
            }
        }

        /// <summary>
        /// Remembers which parameters the controller has, so a missing one gives a single warning
        /// instead of an error every frame.
        /// </summary>
        void CheckParameters()
        {
            paramsChecked = true;
            existingParams.Clear();
            foreach (var p in animator.parameters) existingParams.Add(p.nameHash);

            string missing = "";
            foreach (var name in new[] { "Speed", "RunDir", "RunRate", "MoveX", "MoveY", "Injured", "Diving", "DiveSpeed", "CastIndex", "CastSpeed" })
                if (!existingParams.Contains(Animator.StringToHash(name))) missing += (missing.Length > 0 ? ", " : "") + name;
            if (missing.Length > 0)
                Debug.LogWarning("[CharacterAnimator] " + animator.runtimeAnimatorController.name +
                                 " is missing parameter(s): " + missing + ". Those animations won't play.");
        }

        void SetFloat(int id, float v) { if (existingParams.Contains(id)) animator.SetFloat(id, v); }
        void SetBool(int id, bool v) { if (existingParams.Contains(id)) animator.SetBool(id, v); }
        void SetInt(int id, int v) { if (existingParams.Contains(id)) animator.SetInteger(id, v); }

        void Update()
        {
            if (animator == null || character == null) return;
            // Skip until the Animator is actually running (e.g. while the character is hidden).
            if (!animator.isActiveAndEnabled || !animator.isInitialized) return;
            if (!paramsChecked) CheckParameters();

            // Bomb-transfer stun: hold the current frame.
            bool frozen = isTagFrozen != null && isTagFrozen();
            animator.speed = frozen ? 0f : 1f;
            if (frozen) return;

            UpdateLocomotion();

            bool impaired = character.IsSlowed
                            || (sim != null && sim.IsInsideEnemyPullAura(character))
                            || (impairedWhenBlind && character.IsBlind);
            SetBool(InjuredId, impaired);

            UpdateDive();
            UpdateCast();
        }

        void UpdateLocomotion()
        {
            // Movement from the sim's own velocity (excludes Vortex pull displacement).
            Vector2 vel = character.Velocity;
            float speed = character.IsDashing ? 0f : vel.magnitude;
            // Smooth only when speeding up; stopping drops to 0 immediately so Run -> Idle is instant.
            smoothedSpeed = speed < 0.05f
                ? 0f
                : Mathf.Lerp(smoothedSpeed, speed, 1f - Mathf.Exp(-15f * Time.deltaTime));
            SetFloat(SpeedId, smoothedSpeed);

            if (speed > 0.05f)
            {
                // Move direction relative to facing: y = forward, x = right.
                Vector2 d = vel / speed;
                Vector2 f = character.Facing.sqrMagnitude > 0.0001f ? character.Facing.normalized : Vector2.up;
                var target = new Vector2(d.x * f.y - d.y * f.x, Vector2.Dot(d, f));
                // Snap when starting from a stop; otherwise ease so quick mouse flicks don't pop.
                localMove = smoothedSpeed < 0.1f || speedWasZero
                    ? target
                    : Vector2.Lerp(localMove, target, 1f - Mathf.Exp(-12f * Time.deltaTime));
                if (localMove.sqrMagnitude > 0.0001f) localMove.Normalize();
                SetFloat(MoveXId, localMove.x);
                SetFloat(MoveYId, localMove.y);

                float rate = Mathf.Clamp(speed / Mathf.Max(0.01f, character.Def.MoveSpeed), 0.6f, 1.5f);
                SetFloat(RunRateId, rate);
                // InjuredRun has no strafe clips: play it reversed when moving more than 90 degrees from facing.
                SetFloat(RunDirId, (target.y < 0f ? -1f : 1f) * rate);
            }
            speedWasZero = speed <= 0.05f;
        }

        void UpdateDive()
        {
            // Diving = the Lurch dash plus the recovery root right after it.
            bool dashing = character.IsDashing;
            if (dashing && !wasDashing)
            {
                float window = 0.9f;
                foreach (var a in character.Def.Abilities)
                    if (a.Kind == AbilityKind.Lurch) { window = a.Duration + a.Magnitude; break; }
                // Stretch the clip so it spans the whole dash + recovery window.
                SetFloat(DiveSpeedId, Mathf.Clamp(diveClipLength / window, 0.5f, 4f));
                diving = true;
            }
            else if (diving && !dashing && !character.IsRooted)
            {
                diving = false;
            }
            wasDashing = dashing;
            SetBool(DivingId, diving);
        }

        void UpdateCast()
        {
            if (castRemaining > 0f)
            {
                castRemaining -= Time.deltaTime;
                if (castRemaining <= 0f) castIndex = 0;
            }
            SetFloat(CastSpeedId, castSpeed);
            SetInt(CastIndexId, castIndex);

            // Fade the upper-body layer in while casting and out afterwards.
            if (animator.layerCount > CastLayer)
            {
                float target = castIndex != 0 ? 1f : 0f;
                castLayerWeight = Mathf.MoveTowards(castLayerWeight, target, Time.deltaTime / CastLayerFadeTime);
                animator.SetLayerWeight(CastLayer, castLayerWeight);
            }
        }
    }
}
