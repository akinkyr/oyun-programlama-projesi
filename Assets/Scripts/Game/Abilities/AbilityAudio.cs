using System;
using System.Collections.Generic;
using UnityEngine;
using BombTag.Sim;

namespace BombTag.Game
{
    /// <summary>The sounds of one ability. Leave a clip empty for no sound.</summary>
    [Serializable]
    public sealed class AbilitySound
    {
        public AbilityKind Kind;
        [Tooltip("Played when the ability is cast.")]
        public AudioClip Cast;
        [Tooltip("Played where a projectile lands (Haunt blind burst, Wall rising).")]
        public AudioClip Impact;
        [Range(0f, 1f)] public float Volume = 0.8f;
    }

    /// <summary>
    /// Plays ability sound effects. All sounds are plain <see cref="AudioClip"/>s: assign others in the Inspector,
    /// call <see cref="SetClips"/>, or replace the WAVs in <c>Resources/AbilitySounds/</c>
    /// (named <c>&lt;AbilityKind&gt;_cast</c> / <c>&lt;AbilityKind&gt;_impact</c>, plus Wall_expire and Ability_denied).
    /// </summary>
    public sealed class AbilityAudio : MonoBehaviour
    {
        const string Folder = "AbilitySounds/";
        const int Voices = 12;

        [SerializeField] List<AbilitySound> sounds = new List<AbilitySound>();
        [Tooltip("Played when a Whelm wall crumbles after its duration.")]
        [SerializeField] AudioClip wallExpireClip;
        [Tooltip("Played when the player presses an ability that is still on cooldown.")]
        [SerializeField] AudioClip deniedClip;
        [SerializeField, Range(0f, 1f)] float masterVolume = 0.8f;
        [Tooltip("Small random pitch variation so repeated casts don't sound identical.")]
        [SerializeField, Range(0f, 0.2f)] float pitchJitter = 0.04f;

        AudioSource[] voices;
        int nextVoice;

        void Awake()
        {
            foreach (AbilityKind kind in Enum.GetValues(typeof(AbilityKind)))
            {
                if (kind == AbilityKind.None) continue;
                var s = Find(kind);
                if (s == null) sounds.Add(s = new AbilitySound { Kind = kind });
                if (s.Cast == null) s.Cast = Resources.Load<AudioClip>(Folder + kind + "_cast");
                if (s.Impact == null) s.Impact = Resources.Load<AudioClip>(Folder + kind + "_impact");
            }
            if (wallExpireClip == null) wallExpireClip = Resources.Load<AudioClip>(Folder + "Wall_expire");
            if (deniedClip == null) deniedClip = Resources.Load<AudioClip>(Folder + "Ability_denied");

            // Sources live on this GameObject (not children): ArenaView destroys its children on re-bind.
            voices = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                voices[i] = src;
            }
        }

        AbilitySound Find(AbilityKind kind)
        {
            for (int i = 0; i < sounds.Count; i++)
                if (sounds[i].Kind == kind) return sounds[i];
            return null;
        }

        /// <summary>Replace an ability's sounds at runtime. Pass null to keep the current clip.</summary>
        public void SetClips(AbilityKind kind, AudioClip cast, AudioClip impact)
        {
            var s = Find(kind);
            if (s == null) sounds.Add(s = new AbilitySound { Kind = kind });
            if (cast != null) s.Cast = cast;
            if (impact != null) s.Impact = impact;
        }

        /// <param name="pan">-1 (left) .. 1 (right).</param>
        /// <param name="volumeScale">0..1, e.g. quieter for other characters.</param>
        public void PlayCast(AbilityKind kind, float pan, float volumeScale)
        {
            var s = Find(kind);
            if (s != null) Play(s.Cast, s.Volume * volumeScale, pan, true);
        }

        public void PlayImpact(AbilityKind kind, float pan, float volumeScale)
        {
            var s = Find(kind);
            if (s != null) Play(s.Impact, s.Volume * volumeScale, pan, true);
        }

        public void PlayWallExpire(float pan, float volumeScale) => Play(wallExpireClip, 0.7f * volumeScale, pan, true);

        public void PlayDenied() => Play(deniedClip, 0.6f, 0f, false);

        /// <summary>Cut every ability sound (e.g. when the bomb explodes).</summary>
        public void StopAll()
        {
            if (voices == null) return;
            foreach (var v in voices) v.Stop();
        }

        void Play(AudioClip clip, float volume, float pan, bool jitter)
        {
            if (clip == null || voices == null || volume <= 0f) return;

            // Prefer an idle voice; otherwise steal the next one in round-robin order.
            AudioSource src = null;
            for (int i = 0; i < voices.Length && src == null; i++)
            {
                var v = voices[(nextVoice + i) % voices.Length];
                if (!v.isPlaying) src = v;
            }
            if (src == null) src = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;

            src.Stop();
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume * masterVolume);
            src.panStereo = Mathf.Clamp(pan, -1f, 1f);
            src.pitch = jitter ? 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter) : 1f;
            src.Play();
        }
    }
}
