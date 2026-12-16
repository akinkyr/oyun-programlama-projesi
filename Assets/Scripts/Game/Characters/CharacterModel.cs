using System;
using UnityEngine;
using BombTag.Sim;

namespace BombTag.Game
{
    /// <summary>
    /// Root component of an animated character model prefab (Resources/Characters/&lt;Id&gt;.prefab).
    /// ArenaView instantiates the prefab under the character's root and talks only to this component:
    /// it owns the Ghost (see-through) look and forwards sim state to the <see cref="CharacterAnimator"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterAnimator))]
    public sealed class CharacterModel : MonoBehaviour
    {
        const float GhostAlpha = 0.32f;

        Renderer[] renderers;
        Material[][] opaqueMats;
        Material[][] ghostMats;
        CharacterAnimator characterAnimator;

        public void Bind(ArenaSim sim, SimCharacter character, Func<bool> isTagFrozen)
        {
            BuildGhostMaterials();
            characterAnimator = GetComponent<CharacterAnimator>();
            characterAnimator.Bind(sim, character, isTagFrozen);
        }

        public void OnAbilityCast(AbilityKind kind) => characterAnimator?.OnAbilityCast(kind);

        public void ResetState() => characterAnimator?.ResetState();

        /// <summary>Swaps every renderer between its normal and see-through materials.</summary>
        public void SetGhost(bool ghost)
        {
            if (renderers == null) return;
            for (int r = 0; r < renderers.Length; r++)
                renderers[r].sharedMaterials = ghost ? ghostMats[r] : opaqueMats[r];
        }

        void BuildGhostMaterials()
        {
            renderers = GetComponentsInChildren<Renderer>(true);
            opaqueMats = new Material[renderers.Length][];
            ghostMats = new Material[renderers.Length][];
            for (int r = 0; r < renderers.Length; r++)
            {
                var opaque = renderers[r].sharedMaterials;
                var ghost = new Material[opaque.Length];
                for (int m = 0; m < opaque.Length; m++)
                {
                    if (opaque[m] == null) continue;
                    ghost[m] = new Material(opaque[m]);
                    VisualUtils.ConfigureTransparent(ghost[m]);
                    Color col = ghost[m].HasProperty("_BaseColor") ? ghost[m].GetColor("_BaseColor")
                        : ghost[m].HasProperty("_Color") ? ghost[m].GetColor("_Color") : Color.white;
                    col.a = GhostAlpha;
                    VisualUtils.SetColor(ghost[m], col);
                }
                opaqueMats[r] = opaque;
                ghostMats[r] = ghost;
            }
        }

        void OnDestroy()
        {
            // The ghost materials are runtime copies; free them with the model.
            if (ghostMats == null) return;
            foreach (var set in ghostMats)
                foreach (var m in set)
                    if (m != null) Destroy(m);
        }
    }
}
