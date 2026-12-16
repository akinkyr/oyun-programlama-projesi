using System.Collections.Generic;
using UnityEngine;
using BombTag.Game;
using BombTag.Sim;

namespace BombTag.UI
{
    /// <summary>
    /// One fighter on the character-select stage: the in-game model (Resources/Characters/&lt;Id&gt;) driven by its
    /// menu controller (Resources/Menu/&lt;Id&gt;_Menu, built by Tools ▸ Bomb Tag ▸ Rebuild Menu Animators).
    ///  - Confirmed switches the stance (Ghast: crouching Ninja Idle, Whelm: Fight Idle) and back.
    ///  - While confirmed and resting in NinjaIdle, idle variants play once each, in shuffled order, after random waits.
    ///  - Swapping characters slides the new model in with a dust puff.
    /// </summary>
    public sealed class MenuFighter : MonoBehaviour
    {
        static readonly int ConfirmedId = Animator.StringToHash("Confirmed");
        static readonly int VariantId = Animator.StringToHash("Variant");
        static readonly int VariantIndexId = Animator.StringToHash("VariantIndex");
        static readonly int NinjaIdleState = Animator.StringToHash("NinjaIdle");

        [Tooltip("Random wait (seconds) between idle variants while confirmed.")]
        public Vector2 variantDelay = new Vector2(2.5f, 6f);
        [Tooltip("Slide-in distance and time when the fighter changes.")]
        public float introDistance = 1.2f;
        public float introTime = 0.35f;

        GameObject model;
        Animator animator;
        int variantCount;
        readonly List<int> variantBag = new List<int>();
        float variantTimer;
        bool confirmed;
        float introT = 1f;
        Vector3 introFrom;

        public CharacterDef Current { get; private set; }

        /// <summary>Replaces the shown fighter. <paramref name="fromSide"/>: -1 slides in from screen-left, +1 from the right, 0 = no intro.</summary>
        public void Show(CharacterDef def, float fromSide)
        {
            if (model != null) Destroy(model);
            Current = def;
            confirmed = false;
            variantBag.Clear();

            var prefab = Resources.Load<GameObject>("Characters/" + def.Id);
            if (prefab == null) { Debug.LogWarning("[MenuFighter] Missing Resources/Characters/" + def.Id); return; }
            model = Instantiate(prefab, transform, false);
            model.name = def.Id;
            // The gameplay driver only acts once bound to a sim; disable it so it never touches this Animator.
            foreach (var b in model.GetComponentsInChildren<CharacterAnimator>(true)) b.enabled = false;

            animator = model.GetComponentInChildren<Animator>(true);
            var ctrl = Resources.Load<RuntimeAnimatorController>("Menu/" + def.Id + "_Menu");
            if (animator != null && ctrl != null)
            {
                animator.runtimeAnimatorController = ctrl;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                variantCount = 0;
                foreach (var p in animator.parameters)
                    if (p.name == "VariantCount") variantCount = p.defaultInt;
            }
            else if (ctrl == null)
            {
                Debug.LogWarning("[MenuFighter] Missing Resources/Menu/" + def.Id + "_Menu. Run Tools > Bomb Tag > Rebuild Menu Animators.");
            }

            // fromSide is in screen terms (world X); the slot is rotated to face its opponent.
            introFrom = transform.InverseTransformDirection(new Vector3(fromSide * introDistance, 0f, 0f));
            introT = fromSide == 0f ? 1f : 0f;
            model.transform.localPosition = introFrom;
            if (introT < 1f) VfxLibrary.Spawn("Lurch_End", transform.position, transform.rotation, transform.parent);
            ScheduleVariant();
        }

        public void SetConfirmed(bool on)
        {
            confirmed = on;
            if (animator == null) return;
            animator.SetBool(ConfirmedId, on);
            animator.ResetTrigger(VariantId);
            ScheduleVariant();
        }

        void ScheduleVariant() => variantTimer = Random.Range(variantDelay.x, variantDelay.y);

        void Update()
        {
            if (model == null) return;

            if (introT < 1f)
            {
                introT = Mathf.Min(1f, introT + Time.unscaledDeltaTime / introTime);
                float k = 1f - Mathf.Pow(1f - introT, 3f);
                model.transform.localPosition = Vector3.Lerp(introFrom, Vector3.zero, k);
            }

            if (!confirmed || variantCount == 0 || animator == null || !animator.isInitialized) return;
            var state = animator.GetCurrentAnimatorStateInfo(0);
            if (animator.IsInTransition(0) || state.shortNameHash != NinjaIdleState) return;

            variantTimer -= Time.unscaledDeltaTime;
            if (variantTimer > 0f) return;
            if (variantBag.Count == 0)
            {
                for (int i = 1; i <= variantCount; i++) variantBag.Add(i);
                for (int i = variantBag.Count - 1; i > 0; i--)
                {
                    int j = Random.Range(0, i + 1);
                    (variantBag[i], variantBag[j]) = (variantBag[j], variantBag[i]);
                }
            }
            animator.SetInteger(VariantIndexId, variantBag[0]);
            animator.SetTrigger(VariantId);
            variantBag.RemoveAt(0);
            ScheduleVariant();
        }
    }
}
